using MiniLcm.Models;
using static SyncChecks.Twins.TwinObjects;

namespace SyncChecks.Twins;

public partial class TwinSide
{
    // FieldWorks's own
    private static readonly Guid UnspecifiedComplexForm = new("fec038ed-6a8c-4fa5-bc96-a4f515a98c50");
    private static readonly Guid UnspecifiedVariant = new("3942addb-99fd-43e9-ab7d-99025ceb0d4e");

    /// <summary>Links of a word to its own sense, and all components in their order, for when the sense moves on</summary>
    private Dictionary<Guid, (Entry Links, List<Guid> Order)> _hidden = [];
    private Dictionary<Guid, (Entry Links, List<Guid> Order)> _hiddenBefore = [];

    /// <summary>After <see cref="Expect"/>, if the step was refused</summary>
    public void NothingChanged() => _hidden = _hiddenBefore;

    /// <summary>
    /// The entries as they have to be after a step: what it says is done, and nothing else has changed. Both sides could be wrong in the same way.
    /// Only as much as <see cref="TwinFacts"/> looks at.
    /// </summary>
    public IReadOnlyList<Entry> Expect(string step)
    {
        _hiddenBefore = _hidden.ToDictionary();
        var entries = Shown.Entries.Select(e => e.Copy()).ToList();
        var parts = step.Split(" & ").Select(TwinStep.Parse).ToArray();
        var withParts = entries.Where(e => e.Components.Count > 0).Select(e => e.Id).ToHashSet();
        var withoutType = entries.SelectMany(e => e.VariantOf).Where(v => v.Types.Count == 0).Select(v => (v.VariantEntryId, v.MainSenseId ?? v.MainEntryId)).ToHashSet();
        switch (parts[0])
        {
            case ["add", ['e', ..] name]:
            {
                var entry = NewEntry(name, parts[0]);
                if (!parts[0].Has("as given")) entry.PublishIn.AddRange(Shown.Publications.Where(p => p.IsMain));
                entries.Add(entry);
                foreach (var link in entry.ComplexForms) With(link.ComplexFormEntryId).Components.Add(link);
                break;
            }
            case ["add" or "rename", ['p' or 'd' or 't' or 'v' or 'b' or 'w', ..], ..]:
                break;
            case ["delete", ['e', ..] name]:
                entries.RemoveAll(e => e.Id == Id(name));
                foreach (var entry in entries)
                {
                    entry.Components.RemoveAll(c => c.ComponentEntryId == Id(name));
                    entry.VariantOf.RemoveAll(v => v.MainEntryId == Id(name));
                }
                break;
            case ["delete", ['p' or 'd' or 't' or 'v' or 'b', ..] name]:
                foreach (var entry in entries)
                {
                    entry.ComplexFormTypes.RemoveAll(t => t.Id == Id(name));
                    entry.PublishIn.RemoveAll(p => p.Id == Id(name));
                    foreach (var link in entry.VariantOf) link.Types.RemoveAll(t => t.Id == Id(name));
                    foreach (var sense in entry.Senses)
                    {
                        sense.SemanticDomains = [.. sense.SemanticDomains.Where(d => d.Id != Id(name))];
                        if (sense.PartOfSpeechId == Id(name)) sense.PartOfSpeechId = null;
                    }
                }
                break;
            case ["move", ['s', ..] name, "to", var owner, ..] when EntryWith(Id(name)).Id != Id(owner):
            {
                var from = entries.Single(e => e.Senses.Any(s => s.Id == Id(name)));
                var sense = from.Senses.Single(s => s.Id == Id(name));
                from.Senses.Remove(sense);
                Insert(With(Id(owner)).Senses, sense, parts[0].Before, s => s.Id);
                break;
            }
            case ["move", ['x', ..] name, "to", var owner, ..] when SenseWith(Id(name)).Id != Id(owner):
            {
                var senses = entries.SelectMany(e => e.Senses).ToArray();
                var from = senses.Single(s => s.ExampleSentences.Any(x => x.Id == Id(name)));
                var example = from.ExampleSentences.Single(x => x.Id == Id(name));
                from.ExampleSentences.Remove(example);
                Insert(senses.Single(s => s.Id == Id(owner)).ExampleSentences, example, parts[0].Before, x => x.Id);
                break;
            }
            case ["merge", var gone, "into", var stays]:
            {
                var (source, target) = (With(Id(gone)), With(Id(stays)));
                entries.Remove(source);
                entries[entries.IndexOf(target)] = MergeResult(source, target, CombinedSenses(parts[0]));
                target = With(target.Id);
                // What was linked to the word that is gone is linked to the one that stays, once, and not to itself
                // One that is repeated stays where it was, with what the other one says too
                target.Components.AddRange(source.Components.Where(c => target.Components.All(own => TargetOf(own) != TargetOf(c))));
                foreach (var link in source.VariantOf) AddVariantOf(target, link);
                var became = CombinedSenses(parts[0]).Append(new(source.Id, target.Id)).ToArray();
                foreach (var entry in entries)
                {
                    foreach (var (from, to) in became)
                    {
                        if (entry.Components.Find(c => TargetOf(c) == from) is { } component)
                        {
                            if (entry.Components.Any(c => TargetOf(c) == to)) entry.Components.Remove(component);
                            else if (component.ComponentSenseId is null) component.ComponentEntryId = to;
                            else component.ComponentSenseId = to;
                        }
                        if (entry.VariantOf.Find(v => v.Ends().TargetId == from) is not { } link) continue;
                        entry.VariantOf.Remove(link);
                        if (link.MainSenseId is null) link.MainEntryId = to;
                        else link.MainSenseId = to;
                        AddVariantOf(entry, link);
                    }
                    foreach (var link in entry.Components.Where(c => c.ComponentEntryId == source.Id)) link.ComponentEntryId = target.Id;
                    foreach (var link in entry.VariantOf.Where(v => v.MainEntryId == source.Id)) link.MainEntryId = target.Id;
                }
                target.Components.RemoveAll(c => c.ComponentEntryId == target.Id);
                target.VariantOf.RemoveAll(v => v.MainEntryId == target.Id);
                break;
            }
            case ["ws" or "allomorph" or "reversal" or "reopen", ..]:
                break;
            case ["move", ['c', ..] name, "to", var owner, ..]:
            {
                var senses = entries.SelectMany(e => e.Senses).ToArray();
                var from = senses.Single(s => s.Pictures.Any(c => c.Id == Id(name)));
                var picture = from.Pictures.Single(c => c.Id == Id(name));
                from.Pictures.Remove(picture);
                Insert(senses.Single(s => s.Id == Id(owner)).Pictures, picture, parts[0].Before, c => c.Id);
                break;
            }
            default:
            {
                var entry = With(EntryWith(Id(EntryPart(parts[0]))).Id);
                foreach (var part in parts) Change(entry, part);
                break;
            }
        }
        // A word can't be made of its own sense, so that link goes when the sense comes
        foreach (var entry in entries.Where(_ => parts[0] is ["move" or "merge", ..]))
        {
            if (parts[0] is ["move", ..])
            {
                // It is only not shown as long as the sense is there
                if (_hidden.Remove(entry.Id, out var hidden))
                {
                    foreach (var link in hidden.Links.Components.Where(c => entry.Components.All(own => own.ComponentSenseId != c.ComponentSenseId)))
                    {
                        var ahead = hidden.Order.TakeWhile(id => id != link.ComponentSenseId).ToHashSet();
                        entry.Components.Insert(entry.Components.FindLastIndex(c => ahead.Contains(TargetOf(c))) + 1, link);
                    }
                    entry.VariantOf.AddRange(hidden.Links.VariantOf.Where(v => entry.VariantOf.All(own => own.MainSenseId != v.MainSenseId)));
                }
                Entry toHide = new()
                {
                    Id = entry.Id,
                    Components = [.. entry.Components.Where(c => entry.Senses.Any(s => s.Id == c.ComponentSenseId))],
                    VariantOf = [.. entry.VariantOf.Where(v => entry.Senses.Any(s => s.Id == v.MainSenseId))],
                };
                if (toHide.Components.Count + toHide.VariantOf.Count > 0) _hidden[entry.Id] = (toHide, [.. entry.Components.Select(TargetOf)]);
            }
            entry.Components.RemoveAll(c => entry.Senses.Any(s => s.Id == c.ComponentSenseId));
            entry.VariantOf.RemoveAll(v => entry.Senses.Any(s => s.Id == v.MainSenseId));
        }
        // What is linked to a deleted sense isn't any more
        if (parts.Any(p => p is ["delete", ['s', ..] or ['e', ..]]))
        {
            var left = entries.SelectMany(e => e.Senses).Select(s => s.Id).ToHashSet();
            foreach (var entry in entries.Concat(_hidden.Values.Select(h => h.Links)))
            {
                entry.Components.RemoveAll(c => c.ComponentSenseId is { } sense && !left.Contains(sense));
                entry.VariantOf.RemoveAll(v => v.MainSenseId is { } sense && !left.Contains(sense));
            }
        }
        // As FLEx: a word becomes an unspecified complex form with its first component if it has no type, and a root becomes a stem. A real type takes the place of "unspecified".
        foreach (var entry in entries.Where(_ => !parts[0].Has("as given") && (parts.Length > 1 || parts[0] is not ["merge" or "move", ..])))
        {
            if (entry.Components.Count > 0 && (!withParts.Contains(entry.Id) || !Shown.Entries.Single(e => e.Id == entry.Id).Components.Any(old => entry.Components.Any(c => (c.ComponentEntryId, c.ComponentSenseId) == (old.ComponentEntryId, old.ComponentSenseId)))))
            {
                entry.MorphType = entry.MorphType switch { MorphTypeKind.Root => MorphTypeKind.Stem, MorphTypeKind.BoundRoot => MorphTypeKind.BoundStem, var other => other };
                if (entry.ComplexFormTypes.Count == 0) entry.ComplexFormTypes.Add(new() { Id = UnspecifiedComplexForm, Name = [] });
            }
            if (parts[0] is not ["delete", ..] && entry.Components.Count > 0 && entry.ComplexFormTypes.Count == 0 && Shown.Entries.Any(e => e.Id == entry.Id && e.ComplexFormTypes.Count > 0)) entry.ComplexFormTypes.Add(new() { Id = UnspecifiedComplexForm, Name = [] });
            if (entry.ComplexFormTypes.Count > 1 && Shown.Entries.Any(e => e.Id == entry.Id && e.ComplexFormTypes is [var only] && only.Id == UnspecifiedComplexForm)) entry.ComplexFormTypes.RemoveAll(t => t.Id == UnspecifiedComplexForm);
        }
        // A variant without a type is an unspecified one, but not because its type was deleted from the list
        foreach (var link in entries.Where(_ => !parts[0].Has("as given") && parts[0] is not ["merge" or "delete", ..]).SelectMany(e => e.VariantOf).Where(v => v.Types.Count == 0 && !withoutType.Contains((v.VariantEntryId, v.MainSenseId ?? v.MainEntryId)))) link.Types.Add(new() { Id = UnspecifiedVariant });
        // And the first real type takes the place of "unspecified" here too
        var unspecified = Shown.Entries.SelectMany(e => e.VariantOf).Where(v => v.Types is [var only] && only.Id == UnspecifiedVariant).Select(v => v.Ends()).ToHashSet();
        foreach (var link in entries.Where(_ => parts[0] is not ["merge", ..]).SelectMany(e => e.VariantOf).Where(v => v.Types.Count > 1 && unspecified.Contains(v.Ends()))) link.Types.RemoveAll(t => t.Id == UnspecifiedVariant);
        foreach (var entry in entries) LeaveOutWhatHasNoText(entry);
        return entries;

        Entry With(Guid id) => entries.Single(e => e.Id == id);
        static Guid TargetOf(ComplexFormComponent link) => link.ComponentSenseId ?? link.ComponentEntryId;
    }

    private static void AddVariantOf(Entry entry, Variant link)
    {
        if (entry.VariantOf.Find(own => own.Ends().TargetId == link.Ends().TargetId) is not { } own)
        {
            entry.VariantOf.Add(link);
            return;
        }
        // "Unspecified" alone stands for no type
        if (link.Types.Any(t => t.Id != UnspecifiedVariant))
        {
            if (own.Types is [var only] && only.Id == UnspecifiedVariant) own.Types = [];
            own.Types.AddRange(link.Types.Where(t => own.Types.All(o => o.Id != t.Id)).ToArray());
        }
        else if (own.Types.Count == 0) own.Types = link.Types;
        foreach (var (ws, text) in link.Comment) Join(own.Comment, ws, text);
    }

    /// <summary>FieldWorks doesn't keep these, so FwLite doesn't store them. A formatted text of only a space is kept, but not in a custom field.</summary>
    private static void LeaveOutWhatHasNoText(Entry entry)
    {
        foreach (var texts in entry.Senses.Select(s => s.Gloss).Append(entry.LexemeForm).Append(entry.CitationForm))
            foreach (var (ws, _) in texts.Values.Where(t => t.Value.Trim(' ') == "").ToArray()) texts.Remove(ws);
        foreach (var text in entry.Senses.SelectMany(s => s.ExampleSentences.SelectMany(x => x.Translations.Select(t => t.Text).Append(x.Sentence)).Append(s.Definition).Concat(s.Pictures.Select(c => c.Caption)))
            .Concat(entry.VariantOf.Select(v => v.Comment)).Append(entry.Note).Append(entry.LiteralMeaning).SelectMany(t => t.Values)
            .Concat(entry.Senses.SelectMany(s => s.ExampleSentences).Select(x => x.Reference).OfType<RichString>()))
            text.Spans.RemoveAll(s => s.Text == "");
        foreach (var texts in entry.Senses.SelectMany(s => s.ExampleSentences.Cast<IHasCustomFields>().Append(s)).Append(entry).SelectMany(o => o.CustomFields?.Texts.Values ?? Enumerable.Empty<RichMultiString>()))
            foreach (var (ws, _) in texts.Where(t => t.Value.GetPlainText().Trim(' ') == "").ToArray()) texts.Remove(ws);
    }
}
