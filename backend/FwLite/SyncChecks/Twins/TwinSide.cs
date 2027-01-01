using System.Text.Encodings.Web;
using System.Text.Json;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SystemTextJsonPatch.Operations;
using static SyncChecks.Twins.TwinObjects;

namespace SyncChecks.Twins;

/// <summary>Does the steps in one of the two projects, as the app would: what it changes is what this side showed before.</summary>
/// <remarks>
/// A step is a line such as <c>set gloss en of s1 to ab</c>. What is in an entry is saved with the whole entry, like the entry editor does.
/// <c>, alone</c> uses the call for only that, and <c>, as patch</c> sends a patch. Steps joined with <c>&amp;</c> are saved together.
/// The README has all of them.
/// </remarks>
public class TwinSide(IMiniLcmApi api)
{
    private const string Alone = "alone";
    private const string AsPatch = "as patch";

    public ProjectSnapshot Shown { get; private set; } = ProjectSnapshot.Empty;

    public async Task Read(bool withLists)
    {
        if (withLists) Shown = await api.TakeProjectSnapshot();
        else
        {
            var entries = new List<Entry>();
            await foreach (var entry in api.GetAllEntries()) entries.Add(entry);
            Shown = Shown with { Entries = [.. entries] };
        }
    }

    public bool Has(string name)
    {
        var id = Id(name);
        return name[0] switch
        {
            'e' => Shown.Entries.Any(e => e.Id == id),
            's' => Senses.Any(s => s.Id == id),
            'x' => Senses.Any(s => s.ExampleSentences.Any(x => x.Id == id)),
            'p' => Shown.PartsOfSpeech.Any(p => p.Id == id),
            'd' => Shown.SemanticDomains.Any(d => d.Id == id),
            't' => Shown.ComplexFormTypes.Any(t => t.Id == id),
            'v' => Shown.VariantTypes.Any(t => t.Id == id),
            'b' => Shown.Publications.Any(b => b.Id == id),
            _ => throw new ArgumentException(name),
        };
    }

    public Task<string> Ask(string step) => TwinReads.Read(api, TwinStep.Parse(step));

    private IEnumerable<Sense> Senses => Shown.Entries.SelectMany(e => e.Senses);
    public Entry EntryWith(Guid id) => Shown.Entries.Single(e => e.Id == id || e.Senses.Any(s => s.Id == id || s.ExampleSentences.Any(x => x.Id == id)));
    public Sense SenseWith(Guid id) => Senses.Single(s => s.Id == id || s.ExampleSentences.Any(x => x.Id == id));

    /// <summary>Whether this side shows what the step put in a text. Both sides could lose an edit in the same way.</summary>
    public bool ShowsText(TwinStep step)
    {
        if (step is not ["set", not "morph" and not "pos", var ws, "of", var target, "to", var name]) return true;
        var entry = EntryWith(Id(target));
        object shown = target[0] switch { 'e' => entry, 's' => SenseWith(Id(target)), _ => entry.Senses.SelectMany(s => s.ExampleSentences).Single(x => x.Id == Id(target)) };
        var text = Comparable((shown, step[1]) switch
        {
            (Entry e, "lexeme") => e.LexemeForm.Values.TryGetValue(ws, out var value) ? value : null,
            (Entry e, "citation") => e.CitationForm.Values.TryGetValue(ws, out var value) ? value : null,
            (Entry e, "literal") => Rich(e.LiteralMeaning),
            (Entry e, "note") => Rich(e.Note),
            (Sense s, "gloss") => s.Gloss.Values.TryGetValue(ws, out var value) ? value : null,
            (Sense s, "definition") => Rich(s.Definition),
            (ExampleSentence x, "sentence") => Rich(x.Sentence),
            (ExampleSentence x, "translation") => Rich(x.Translations.FirstOrDefault()?.Text),
            (ExampleSentence x, "reference") => x.Reference,
            _ => throw new ArgumentException($"{step}"),
        });
        var isPlain = step[1] is "lexeme" or "citation" or "gloss";
        return text == (name is TwinTexts.None or "empty" ? null : Comparable(isPlain ? TwinTexts.Text(name) : TwinTexts.RichText(name, ws)));

        RichString? Rich(RichMultiString? texts) => texts is not null && texts.TryGetValue(ws, out var value) ? value : null;

        static string? Comparable(object? value) => value is null ? null : JsonSerializer.Serialize(value, PlainJson).Normalize();
    }

    private static readonly JsonSerializerOptions PlainJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public async Task Do(string step)
    {
        var parts = step.Split(" & ").Select(TwinStep.Parse).ToArray();
        var first = parts[0];
        if (parts.Length == 1 && await DoAlone(first)) return;
        var before = EntryWith(Id(EntryPart(first)));
        var after = before.Copy();
        foreach (var part in parts) Change(after, part);
        if (first.Has(AsPatch)) await SendPatches(before, after);
        else await api.UpdateEntry(before, after, null, onlyIfStill: before);
    }

    /// <summary>The name of something that is already in the entry that a step changes</summary>
    public static string EntryPart(TwinStep step) => step switch
    {
        ["add", _, "to", var owner, ..] => owner,
        ["move", _, "to", var owner, ..] => owner,
        ["set", .., "of", var target, "to", _] => target,
        ["delete", var target] => target,
        ["put" or "take", _, "on" or "off", var target, ..] => target,
        ["link" or "unlink", _, "to" or "from", var whole, ..] => whole,
        ["variant" or "unvariant", var variant, ..] => variant,
        _ => throw new ArgumentException($"Not about one entry: {step}"),
    };

    private async Task<bool> DoAlone(TwinStep step)
    {
        switch (step)
        {
            case ["add", ['e', ..] name]:
                await api.CreateEntry(NewEntry(name, step), step.Has("as given") ? CreateEntryOptions.AsIs : CreateEntryOptions.WithMainPublication);
                return true;
            case ["delete", ['e', ..] name]:
                await api.DeleteEntry(Id(name), onlyIfStill: null);
                return true;
            case ["delete", ['p', ..] name]:
                await api.DeletePartOfSpeech(Id(name));
                return true;
            case ["delete", ['d', ..] name]:
                await api.DeleteSemanticDomain(Id(name));
                return true;
            case ["delete", ['t', ..] name]:
                await api.DeleteComplexFormType(Id(name));
                return true;
            case ["delete", ['v', ..] name]:
                await api.DeleteVariantType(Id(name));
                return true;
            case ["delete", ['b', ..] name]:
                await api.DeletePublication(Id(name));
                return true;
            case ["add", ['p', ..] name]:
                await api.CreatePartOfSpeech(new PartOfSpeech { Id = Id(name), Name = NameOf(step) });
                return true;
            case ["add", ['d', ..] name]:
                await api.CreateSemanticDomain(new SemanticDomain { Id = Id(name), Name = NameOf(step), Code = name[1..], Abbreviation = { ["en"] = name[1..] } });
                return true;
            case ["add", ['t', ..] name]:
                await api.CreateComplexFormType(new ComplexFormType { Id = Id(name), Name = NameOf(step) });
                return true;
            case ["add", ['v', ..] name]:
                await api.CreateVariantType(new VariantType { Id = Id(name), Name = NameOf(step) });
                return true;
            case ["add", ['b', ..] name]:
                await api.CreatePublication(new Publication { Id = Id(name), Name = NameOf(step) });
                return true;
            case ["rename", var name, var ws, "to", var text]:
                await Rename(name, ws, text);
                return true;
            case ["move", ['s', ..] name, "to", var owner, ..] when step.Has(Alone) || EntryWith(Id(name)).Id != Id(owner):
            {
                var senses = EntryWith(Id(owner)).Senses.Where(s => s.Id != Id(name)).Select(s => s.Id).ToArray();
                await api.MoveSense(Id(owner), Id(name), Place(senses, step.Before), EntryWith(Id(name)).Id == Id(owner) ? MoveKind.Reorder : MoveKind.Reparent);
                return true;
            }
            case ["move", ['x', ..] name, "to", var owner, ..] when step.Has(Alone) || SenseWith(Id(name)).Id != Id(owner):
            {
                var examples = SenseWith(Id(owner)).ExampleSentences.Where(x => x.Id != Id(name)).Select(x => x.Id).ToArray();
                await api.MoveExampleSentence(EntryWith(Id(owner)).Id, Id(owner), Id(name), Place(examples, step.Before), SenseWith(Id(name)).Id == Id(owner) ? MoveKind.Reorder : MoveKind.Reparent);
                return true;
            }
            case ["merge", var source, "into", var target]:
                await Merge(EntryWith(Id(source)), EntryWith(Id(target)));
                return true;
        }
        if (!step.Has(Alone)) return false;
        switch (step)
        {
            case ["add", ['s', ..] name, "to", var owner, ..]:
                await api.CreateSense(Id(owner), NewSense(name, step), step.Before is null ? null : Place([.. EntryWith(Id(owner)).Senses.Select(s => s.Id)], step.Before));
                return true;
            case ["add", ['x', ..] name, "to", var owner, ..]:
                await api.CreateExampleSentence(EntryWith(Id(owner)).Id, Id(owner), NewExample(name, step), step.Before is null ? null : Place([.. SenseWith(Id(owner)).ExampleSentences.Select(x => x.Id)], step.Before));
                return true;
            case ["delete", ['s', ..] name]:
                await api.DeleteSense(EntryWith(Id(name)).Id, Id(name));
                return true;
            case ["delete", ['x', ..] name]:
                await api.DeleteExampleSentence(EntryWith(Id(name)).Id, SenseWith(Id(name)).Id, Id(name));
                return true;
            case ["set", "pos", "of", var sense, "to", var pos]:
                await api.SetSensePartOfSpeech(Id(sense), pos == TwinTexts.None ? null : Id(pos));
                return true;
            case ["set", .., "of", ['s', ..] sense, "to", _]:
            {
                var entry = EntryWith(Id(sense));
                var after = entry.Copy();
                Change(after, step);
                await api.UpdateSense(entry.Id, entry.Senses.Single(s => s.Id == Id(sense)), after.Senses.Single(s => s.Id == Id(sense)));
                return true;
            }
            case ["set", .., "of", ['x', ..] example, "to", _]:
            {
                var (entry, owner) = (EntryWith(Id(example)), SenseWith(Id(example)));
                var after = entry.Copy();
                Change(after, step);
                await api.UpdateExampleSentence(entry.Id, owner.Id, owner.ExampleSentences.Single(x => x.Id == Id(example)),
                    after.Senses.Single(s => s.Id == owner.Id).ExampleSentences.Single(x => x.Id == Id(example)));
                return true;
            }
            case ["put", ['d', ..] domain, "on", var sense]:
                await api.AddSemanticDomainToSense(Id(sense), Domain(domain));
                return true;
            case ["take", ['d', ..] domain, "off", var sense]:
                await api.RemoveSemanticDomainFromSense(Id(sense), Id(domain));
                return true;
            case ["put", ['t', ..] type, "on", var entry]:
                await api.AddComplexFormType(Id(entry), Id(type));
                return true;
            case ["take", ['t', ..] type, "off", var entry]:
                await api.RemoveComplexFormType(Id(entry), Id(type));
                return true;
            case ["put", ['b', ..] publication, "on", var entry]:
                await api.AddPublication(Id(entry), Id(publication));
                return true;
            case ["take", ['b', ..] publication, "off", var entry]:
                await api.RemovePublication(Id(entry), Id(publication));
                return true;
            case ["link", var part, "to", var whole, ..]:
            {
                var components = EntryWith(Id(whole)).Components;
                await api.CreateComplexFormComponent(Link(part, whole), step.Before is null ? null : Place(components, components.FindIndex(c => IsLinkTo(c, step.Before))));
                return true;
            }
            case ["unlink", var part, "from", var whole]:
                if (EntryWith(Id(whole)).Components.Find(c => IsLinkTo(c, part)) is { } link) await api.DeleteComplexFormComponent(link);
                return true;
            case ["variant", var variant, "of", var main, ..]:
                await api.CreateVariant(VariantLink(variant, main, step));
                return true;
            case ["unvariant", var variant, "of", var main]:
                if (EntryWith(Id(variant)).VariantOf.Find(v => IsLinkTo(v, main)) is { } old) await api.DeleteVariant(old);
                return true;
        }
        throw new ArgumentException($"Can't be done alone: {step}");
    }

    private void Change(Entry entry, TwinStep step)
    {
        switch (step)
        {
            case ["add", ['s', ..] name, "to", _, ..]:
                Insert(entry.Senses, NewSense(name, step, entry.Id), step.Before, s => s.Id);
                break;
            case ["add", ['x', ..] name, "to", var owner, ..]:
                Insert(SenseIn(owner).ExampleSentences, NewExample(name, step), step.Before, x => x.Id);
                break;
            case ["delete", ['s', ..] name]:
                entry.Senses.RemoveAll(s => s.Id == Id(name));
                break;
            case ["delete", ['x', ..] name]:
                foreach (var sense in entry.Senses) sense.ExampleSentences.RemoveAll(x => x.Id == Id(name));
                break;
            case ["move", ['s', ..] name, "to", _, ..]:
            {
                var sense = SenseIn(name);
                entry.Senses.Remove(sense);
                Insert(entry.Senses, sense, step.Before, s => s.Id);
                break;
            }
            case ["move", ['x', ..] name, "to", var owner, ..]:
            {
                var examples = SenseIn(owner).ExampleSentences;
                if (examples.Find(x => x.Id == Id(name)) is not { } example) break;
                examples.Remove(example);
                Insert(examples, example, step.Before, x => x.Id);
                break;
            }
            case ["set", "morph", "of", _, "to", var type]:
                entry.MorphType = Enum.Parse<MorphTypeKind>(type);
                break;
            case ["set", "pos", "of", var sense, "to", var pos]:
                SetPartOfSpeech(SenseIn(sense), pos);
                break;
            case ["set", var field, var ws, "of", var target, "to", var text]:
                SetText(target[0] switch { 'e' => entry, 's' => SenseIn(target), _ => (object)ExampleIn(target) }, field, ws, text);
                break;
            case ["put", ['d', ..] domain, "on", var sense]:
                if (SenseIn(sense).SemanticDomains.All(d => d.Id != Id(domain))) SenseIn(sense).SemanticDomains.Add(Domain(domain));
                break;
            case ["take", ['d', ..] domain, "off", var sense]:
                SenseIn(sense).SemanticDomains = [.. SenseIn(sense).SemanticDomains.Where(d => d.Id != Id(domain))];
                break;
            case ["put", ['t', ..] type, "on", _]:
                if (entry.ComplexFormTypes.All(t => t.Id != Id(type))) entry.ComplexFormTypes.Add(Shown.ComplexFormTypes.Single(t => t.Id == Id(type)));
                break;
            case ["take", ['t', ..] type, "off", _]:
                entry.ComplexFormTypes.RemoveAll(t => t.Id == Id(type));
                break;
            case ["put", ['b', ..] publication, "on", _]:
                if (entry.PublishIn.All(p => p.Id != Id(publication))) entry.PublishIn.Add(Shown.Publications.Single(p => p.Id == Id(publication)));
                break;
            case ["take", ['b', ..] publication, "off", _]:
                entry.PublishIn.RemoveAll(p => p.Id == Id(publication));
                break;
            case ["link", var part, "to", var whole, ..]:
            {
                var at = step.Before is null ? -1 : entry.Components.FindIndex(c => IsLinkTo(c, step.Before));
                entry.Components.Insert(at < 0 ? entry.Components.Count : at, Link(part, whole));
                break;
            }
            case ["unlink", var part, "from", _]:
                entry.Components.RemoveAll(c => IsLinkTo(c, part));
                break;
            case ["variant", var variant, "of", var main, ..]:
                entry.VariantOf.Add(VariantLink(variant, main, step));
                break;
            case ["unvariant", _, "of", var main]:
                entry.VariantOf.RemoveAll(v => IsLinkTo(v, main));
                break;
            default:
                throw new ArgumentException($"Can't be saved with an entry: {step}");
        }

        Sense SenseIn(string name) => entry.Senses.First(s => s.Id == Id(name) || s.ExampleSentences.Any(x => x.Id == Id(name)));
        ExampleSentence ExampleIn(string name) => entry.Senses.SelectMany(s => s.ExampleSentences).First(x => x.Id == Id(name));
    }

    private async Task SendPatches(Entry before, Entry after)
    {
        if (EntrySync.EntryDiffToUpdate(before, after) is { } entryUpdate) await api.UpdateEntry(before.Id, entryUpdate);
        foreach (var (old, sense) in before.Senses.Join(after.Senses, s => s.Id, s => s.Id, (x, y) => (x, y)))
        {
            if (SenseSync.SenseDiffToUpdate(old, sense) is { } senseUpdate) await api.UpdateSense(before.Id, sense.Id, senseUpdate);
            foreach (var (oldExample, example) in old.ExampleSentences.Join(sense.ExampleSentences, x => x.Id, x => x.Id, (x, y) => (x, y)))
            {
                if (ExampleSentenceSync.DiffToUpdate(oldExample, example) is { } exampleUpdate) await api.UpdateExampleSentence(before.Id, sense.Id, example.Id, exampleUpdate);
            }
        }
    }

    /// <summary>What the merge screen suggests: the target's text wins, and everything else is kept.</summary>
    private async Task Merge(Entry source, Entry target)
    {
        var result = target.Copy();
        foreach (var (ws, text) in source.LexemeForm.Values) result.LexemeForm.Values.TryAdd(ws, text);
        foreach (var (ws, text) in source.CitationForm.Values) result.CitationForm.Values.TryAdd(ws, text);
        foreach (var (ws, text) in source.Note) if (!result.Note.ContainsKey(ws)) result.Note[ws] = text;
        foreach (var (ws, text) in source.LiteralMeaning) if (!result.LiteralMeaning.ContainsKey(ws)) result.LiteralMeaning[ws] = text;
        result.Senses.AddRange(source.Copy().Senses);
        result.PublishIn.AddRange(source.PublishIn.Where(p => result.PublishIn.All(own => own.Id != p.Id)));
        result.ComplexFormTypes.AddRange(source.ComplexFormTypes.Where(t => result.ComplexFormTypes.All(own => own.Id != t.Id)));
        await api.MergeEntries(source, target, result);
    }

    private async Task Rename(string name, string ws, string text)
    {
        switch (name[0])
        {
            case 'p':
                await Update(Shown.PartsOfSpeech.Single(x => x.Id == Id(name)), x => x.Copy(), x => x.Name, (x, y) => api.UpdatePartOfSpeech(x, y));
                break;
            case 'd':
                await Update(Domain(name), x => x.Copy(), x => x.Name, (x, y) => api.UpdateSemanticDomain(x, y));
                break;
            case 't':
                await Update(Shown.ComplexFormTypes.Single(x => x.Id == Id(name)), x => x.Copy(), x => x.Name, (x, y) => api.UpdateComplexFormType(x, y));
                break;
            case 'v':
                await Update(Shown.VariantTypes.Single(x => x.Id == Id(name)), x => x.Copy(), x => x.Name, (x, y) => api.UpdateVariantType(x, y));
                break;
            case 'b':
                await Update(Shown.Publications.Single(x => x.Id == Id(name)), x => x.Copy(), x => x.Name, (x, y) => api.UpdatePublication(x, y));
                break;
        }

        async Task Update<T>(T before, Func<T, T> copy, Func<T, MultiString> names, Func<T, T, Task> update)
        {
            var after = copy(before);
            SetText(names(after), ws, text);
            await update(before, after);
        }
    }

    private static void SetText(object target, string field, string ws, string text)
    {
        switch (target, field)
        {
            case (Entry entry, "lexeme"): SetText(entry.LexemeForm, ws, text); break;
            case (Entry entry, "citation"): SetText(entry.CitationForm, ws, text); break;
            case (Entry entry, "literal"): SetText(entry.LiteralMeaning, ws, text); break;
            case (Entry entry, "note"): SetText(entry.Note, ws, text); break;
            case (Sense sense, "gloss"): SetText(sense.Gloss, ws, text); break;
            case (Sense sense, "definition"): SetText(sense.Definition, ws, text); break;
            case (ExampleSentence example, "sentence"): SetText(example.Sentence, ws, text); break;
            case (ExampleSentence example, "translation"):
                if (example.Translations.Count == 0) example.Translations.Add(new Translation { Id = Translation(example.Id) });
                SetText(example.Translations[0].Text, ws, text);
                break;
            case (ExampleSentence example, "reference"):
                example.Reference = text == TwinTexts.None ? null : TwinTexts.RichText(text, ws);
                break;
            default: throw new ArgumentException($"{field} of {target.GetType().Name}");
        }
    }

    // The same on both sides, as the app sends one
    private static Guid Translation(Guid example) => Id($"l{example.ToString()[24..].TrimStart('0')}");

    private static void SetText(MultiString texts, string ws, string text)
    {
        if (text == TwinTexts.None) texts.Remove(ws);
        else texts[ws] = TwinTexts.Text(text);
    }

    private static void SetText(RichMultiString texts, string ws, string text)
    {
        if (text == TwinTexts.None) texts.Remove(ws);
        else texts[ws] = TwinTexts.RichText(text, ws);
    }

    private void SetPartOfSpeech(Sense sense, string pos)
    {
        sense.PartOfSpeech = pos == TwinTexts.None ? null : Shown.PartsOfSpeech.Single(p => p.Id == Id(pos));
        sense.PartOfSpeechId = sense.PartOfSpeech?.Id;
    }

    private Entry NewEntry(string name, TwinStep step)
    {
        var entry = new Entry { Id = Id(name) };
        foreach (var extra in step.Extras)
        {
            switch (extra.Split(' '))
            {
                case ["morph", var type]: entry.MorphType = Enum.Parse<MorphTypeKind>(type); break;
                case ["sense", var sense]: entry.Senses.Add(new Sense { Id = Id(sense), EntryId = entry.Id, Gloss = { ["en"] = sense } }); break;
                case ["type", var type]: entry.ComplexFormTypes.Add(Shown.ComplexFormTypes.Single(t => t.Id == Id(type))); break;
                case ["component", var part]: entry.Components.Add(Link(part, name)); break;
                case ["in", var whole]: entry.ComplexForms.Add(Link(name, whole)); break;
                case ["variant", "of", var main]: entry.VariantOf.Add(VariantLink(name, main, null)); break;
                case [var field, var ws, var text]: SetText(entry, field, ws, text); break;
            }
        }
        return entry;
    }

    private Sense NewSense(string name, TwinStep step, Guid entryId = default)
    {
        var sense = new Sense { Id = Id(name), EntryId = entryId };
        foreach (var extra in step.Extras)
        {
            switch (extra.Split(' '))
            {
                case ["pos", var pos]: SetPartOfSpeech(sense, pos); break;
                case ["domain", var domain]: sense.SemanticDomains.Add(Domain(domain)); break;
                case ["example", var example]: sense.ExampleSentences.Add(new ExampleSentence { Id = Id(example), Sentence = { ["seh"] = new RichString(example, "seh") } }); break;
                case [var field, var ws, var text]: SetText(sense, field, ws, text); break;
            }
        }
        return sense;
    }

    private static ExampleSentence NewExample(string name, TwinStep step)
    {
        var example = new ExampleSentence { Id = Id(name) };
        foreach (var extra in step.Extras)
        {
            if (extra.Split(' ') is [var field, var ws, var text]) SetText(example, field, ws, text);
        }
        return example;
    }

    private static MultiString NameOf(TwinStep step)
    {
        var name = new MultiString();
        foreach (var extra in step.Extras)
        {
            if (extra.Split(' ') is ["name", var ws, var text]) SetText(name, ws, text);
        }
        return name;
    }

    private SemanticDomain Domain(string name) => Shown.SemanticDomains.Single(d => d.Id == Id(name));

    private ComplexFormComponent Link(string part, string whole) => new()
    {
        ComplexFormEntryId = Id(whole),
        ComponentEntryId = part[0] == 's' ? EntryWith(Id(part)).Id : Id(part),
        ComponentSenseId = part[0] == 's' ? Id(part) : null,
    };

    private Variant VariantLink(string variant, string main, TwinStep? step)
    {
        var link = new Variant
        {
            VariantEntryId = Id(variant),
            MainEntryId = main[0] == 's' ? EntryWith(Id(main)).Id : Id(main),
            MainSenseId = main[0] == 's' ? Id(main) : null,
        };
        foreach (var extra in step?.Extras ?? [])
        {
            if (extra.Split(' ') is ["type", var type]) link.Types.Add(new VariantTypeRef { Id = Id(type) });
        }
        return link;
    }

    private static bool IsLinkTo(ComplexFormComponent link, string part) =>
        part[0] == 's' ? link.ComponentSenseId == Id(part) : link.ComponentSenseId is null && link.ComponentEntryId == Id(part);

    private static bool IsLinkTo(Variant link, string main) =>
        main[0] == 's' ? link.MainSenseId == Id(main) : link.MainSenseId is null && link.MainEntryId == Id(main);

    private static void Insert<T>(List<T> list, T item, string? before, Func<T, Guid> idOf)
    {
        var at = before is null ? -1 : list.FindIndex(x => idOf(x) == Id(before));
        list.Insert(at < 0 ? list.Count : at, item);
    }

    private static BetweenPosition Place(Guid[] others, string? before)
    {
        var at = before is null ? -1 : Array.IndexOf(others, Id(before));
        if (at < 0) at = others.Length;
        return new BetweenPosition(at == 0 ? null : others[at - 1], at == others.Length ? null : others[at]);
    }

    private static BetweenPosition<ComplexFormComponent> Place(List<ComplexFormComponent> others, int at)
    {
        if (at < 0) at = others.Count;
        return new(at == 0 ? null : others[at - 1], at == others.Count ? null : others[at]);
    }
}
