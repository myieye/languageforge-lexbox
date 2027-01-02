using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SyncChecks.Checks;
using SyncChecks.RawFwData;
using SyncChecks.Twins;

namespace SyncChecks.RandomFlex;

/// <summary>A text that somebody typed since the last sync, as the FieldWorks file should have it afterwards.</summary>
public record Typed(Guid Id, string Property, string? Ws, string Text);

/// <summary>Edits of an FwLite user between two syncs, made through what the app uses. All begin with <c>lite</c>.</summary>
public class FwLiteSteps(FlexObjects objects, IMiniLcmApi api)
{
    public List<Typed> Texts { get; } = [];
    /// <summary>The entries that were edited, and those next to them</summary>
    public HashSet<string> Entries { get; } = [];
    public HashSet<string> Senses { get; } = [];
    /// <summary>What FieldWorks merged something into meanwhile</summary>
    public HashSet<Guid> MergedInFlex { get; } = [];
    /// <summary>The senses that are in another entry since</summary>
    public HashSet<Guid> Moved { get; } = [];
    /// <summary>What FwLite deleted takes along what was in it and links to it</summary>
    public HashSet<Guid> Deleted { get; } = [];

    public async Task<DoneEdit> Do(string step)
    {
        switch (step.Split(' ')[1..])
        {
            case ["text", var path, var ws, var text]:
                return await Text(path, ws, text);
            case ["pos", var name, var partOfSpeech]:
                var sense = await Sense(name);
                await api.SetSensePartOfSpeech(sense.Id, partOfSpeech == "none" ? null : objects.Id(partOfSpeech));
                return Done("LexSense.(part of speech)", "changed", sense.EntryId);
            case ["word", var name, var text]:
                var entry = new Entry { Id = objects.NewId(name), LexemeForm = { [(await api.GetWritingSystems()).Vernacular[0].WsId] = TwinTexts.Text(text) } };
                await api.CreateEntry(entry);
                return Done("LexEntry", "created", entry.Id);
            case ["sense", var name, "to", var owner, var gloss]:
                var to = await Entry(owner);
                await api.CreateSense(to.Id, new Sense { Id = objects.NewId(name), EntryId = to.Id, Gloss = { ["en"] = TwinTexts.Text(gloss) } });
                return Done("LexSense", "created", to.Id);
            case ["move", var name, "to", var owner]:
                var (moved, target) = (await Sense(name), await Entry(owner));
                if (moved.EntryId == target.Id) throw new StepNotPossible("is there");
                await api.MoveSense(target.Id, moved.Id, new BetweenPosition(target.Senses.LastOrDefault()?.Id, null), MoveKind.Reparent);
                Moved.Add(moved.Id);
                Done("LexSense", "moved to another owner", moved.EntryId);
                return Done("LexSense", "moved to another owner", target.Id);
            case ["delete", var name] when await api.GetEntry(objects.Id(name)) is { } gone:
                await api.DeleteEntry(gone.Id, onlyIfStill: null);
                Deleted.Add(gone.Id);
                // Also what FwLite had just moved into it
                Deleted.UnionWith(gone.Senses.Select(s => s.Id));
                return Done("LexEntry", "deleted", gone.Id);
            case ["delete", var name]:
                var goneSense = await Sense(name);
                await api.DeleteSense(goneSense.EntryId, goneSense.Id);
                Deleted.Add(goneSense.Id);
                return Done("LexSense", "deleted", goneSense.EntryId);
            default: throw new ArgumentException($"No such step: {step}");
        }
    }

    private async Task<Entry> Entry(string name) => await api.GetEntry(objects.Id(name)) ?? throw new StepNotPossible($"FwLite has no {name}");
    private async Task<Sense> Sense(string name)
    {
        var sense = await api.GetSense(objects.Id(name)) ?? throw new StepNotPossible($"FwLite has no {name}");
        Senses.Add(sense.Id.ToString());
        return sense;
    }

    private DoneEdit Done(string subject, string how, Guid entry)
    {
        Entries.Add(entry.ToString());
        return new($"FwLite {subject}", how, entry);
    }

    private async Task<DoneEdit> Text(string path, string ws, string name)
    {
        var (owner, field) = path.Split('.') switch { var parts => (parts[0], parts[1]) };
        var text = name == TwinTexts.None ? "" : TwinTexts.Text(name);
        if (field is "Gloss" or "Definition")
        {
            var before = await Sense(owner);
            var after = before.Copy();
            if (field == "Gloss") Set(after.Gloss.Values, text);
            else Set(after.Definition, new RichString(text, ws));
            await api.UpdateSense(before.EntryId, before, after);
            Texts.Add(new(before.Id, field, ws, text));
            return Done($"LexSense.{field}", "changed", before.EntryId);
        }
        else
        {
            var before = await Entry(owner);
            var after = before.Copy();
            if (field == "CitationForm") Set(after.CitationForm.Values, text);
            else if (field == "LiteralMeaning") Set(after.LiteralMeaning, new RichString(text, ws));
            else if (field == "Comment") Set(after.Note, new RichString(text, ws));
            else throw new ArgumentException($"No such text in FwLite: {field}");
            await api.UpdateEntry(before, after, null, onlyIfStill: null);
            Texts.Add(new(before.Id, field, ws, text));
            return Done($"LexEntry.{field}", "changed", before.Id);
        }

        void Set<T>(IDictionary<WritingSystemId, T> all, T value)
        {
            if (text == "") all.Remove(ws);
            else all[ws] = value;
        }
    }

    /// <summary>A text may only be gone if the other side typed something in the same place, or what it was in is gone.</summary>
    public static IEnumerable<Finding> FindLost(IEnumerable<Typed> inFlex, IEnumerable<Typed> inFwLite, IReadOnlySet<(Guid, string, string?)> unsure, IReadOnlySet<Guid> mergedInto, RawProject after)
    {
        var typed = Last(inFlex, "FieldWorks").Concat(Last(inFwLite, "FwLite")).GroupBy(t => (t.Typed.Id, t.Typed.Property, t.Typed.Ws));
        foreach (var place in typed)
        {
            if (unsure.Contains(place.Key)) continue;
            if (!after.Objects.TryGetValue(place.Key.Id.ToString(), out var obj)) continue;
            // LibLCM writes a custom text in one language with its writing system too
            var part = obj.Parts.FirstOrDefault(p => p.Key.Property == place.Key.Property && (place.Key.Ws is null || p.Key.WritingSystem == place.Key.Ws));
            var now = Normalize(part.Value?.Value);
            if (place.Any(t => Normalize(t.Typed.Text) == now)) continue;
            // Beside a text that the merge put there
            if (mergedInto.Contains(place.Key.Id) && place.Any(t => now.Contains(Normalize(t.Typed.Text)))) continue;
            yield return new(FindingKind.LostEdit, $"{obj.Class}.{new PropertyPart(place.Key.Property).ReportedName}, typed in {string.Join(" and ", place.Select(t => t.Side))}");
        }

        static IEnumerable<(Typed Typed, string Side)> Last(IEnumerable<Typed> typed, string side) =>
            typed.GroupBy(t => (t.Id, t.Property, t.Ws)).Select(same => (same.Last(), side));
        // FwLite trims what is typed
        static string Normalize(string? text) => (text ?? "").Trim().Normalize(System.Text.NormalizationForm.FormD);
    }
}
