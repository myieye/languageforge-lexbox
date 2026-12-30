using MiniLcm.Exceptions;
using MiniLcm.Models;

namespace MiniLcm.SyncHelpers;

/// <summary>
/// Whether an edit would replace what somebody else wrote since it began. An edit only adds to a list and removes from it, so
/// changes to the same list never meet. Parts that are gone by now aren't compared, because an edit doesn't bring them back.
/// </summary>
public static class ReplacedValues
{
    /// <exception cref="ChangedMeanwhileException"/>
    public static void ThrowIfAny(Entry before, Entry after, Entry? current)
    {
        if (current is null) return;
        var (old, edited, now) = (ValuesOf(before), ValuesOf(after), ValuesOf(current));
        var parts = PartsOf(current).ToHashSet();
        foreach (var key in old.Keys.Union(edited.Keys))
        {
            if (!parts.Contains(key.Part)) continue;
            var (from, to, value) = (old.GetValueOrDefault(key), edited.GetValueOrDefault(key), now.GetValueOrDefault(key));
            if (from != to && value != from && value != to) throw new ChangedMeanwhileException(current.Id);
        }
    }

    /// <summary>Whether a deletion would take away more than was seen</summary>
    /// <exception cref="ChangedMeanwhileException"/>
    public static void ThrowIfNotStill(Entry seen, Entry? current)
    {
        if (current is null) return;
        var old = ValuesOf(seen);
        if (PartsOf(current).Except(PartsOf(seen)).Any() || ValuesOf(current).Any(now => old.GetValueOrDefault(now.Key) != now.Value))
            throw new ChangedMeanwhileException(current.Id);
    }

    private static IEnumerable<Guid> PartsOf(Entry entry) =>
    [
        entry.Id,
        .. entry.Senses.SelectMany(s => (Guid[])
        [
            s.Id,
            .. s.Pictures.Select(p => p.Id),
            .. s.ExampleSentences.SelectMany(e => (Guid[])[e.Id, .. e.Translations.Select(t => t.Id)]),
        ]),
    ];

    private record struct Key(Guid Part, string Field, string? Ws = null);

    /// <summary>Texts without their formatting, because the editor doesn't always send that as it is stored</summary>
    private static Dictionary<Key, string> ValuesOf(Entry entry)
    {
        var values = new Dictionary<Key, string>();
        Add(entry.Id, nameof(entry.LexemeForm), entry.LexemeForm);
        Add(entry.Id, nameof(entry.CitationForm), entry.CitationForm);
        AddRich(entry.Id, nameof(entry.LiteralMeaning), entry.LiteralMeaning);
        AddRich(entry.Id, nameof(entry.Note), entry.Note);
        AddCustom(entry.Id, entry);
        AddText(new(entry.Id, nameof(entry.MorphType)), entry.MorphType.ToString());
        foreach (var link in entry.Components.Concat(entry.ComplexForms))
            AddText(new(entry.Id, $"{link.ComplexFormEntryId} {link.ComponentEntryId} {link.ComponentSenseId}"), "linked");
        foreach (var variant in entry.VariantOf.Concat(entry.Variants)) AddText(new(entry.Id, variant.Ends().ToString()), "linked");
        foreach (var sense in entry.Senses)
        {
            foreach (var domain in sense.SemanticDomains) AddText(new(sense.Id, domain.Id.ToString()), "in it");
            Add(sense.Id, nameof(sense.Gloss), sense.Gloss);
            AddRich(sense.Id, nameof(sense.Definition), sense.Definition);
            AddCustom(sense.Id, sense);
            AddText(new(sense.Id, nameof(sense.PartOfSpeechId)), sense.PartOfSpeechId?.ToString());
            foreach (var picture in sense.Pictures) AddRich(picture.Id, nameof(picture.Caption), picture.Caption);
            foreach (var example in sense.ExampleSentences)
            {
                AddRich(example.Id, nameof(example.Sentence), example.Sentence);
                AddText(new(example.Id, nameof(example.Reference)), example.Reference?.GetPlainText());
                AddCustom(example.Id, example);
                foreach (var translation in example.Translations) AddRich(translation.Id, nameof(translation.Text), translation.Text);
            }
        }
        return values;

        void AddText(Key key, string? text)
        {
            if (!string.IsNullOrEmpty(text)) values[key] = text;
        }

        void Add(Guid part, string field, MultiString texts)
        {
            foreach (var (ws, text) in texts.Values) AddText(new(part, field, ws.Code), text);
        }

        void AddRich(Guid part, string field, RichMultiString texts)
        {
            foreach (var (ws, text) in texts) AddText(new(part, field, ws.Code), text.GetPlainText());
        }

        void AddCustom(Guid part, IHasCustomFields fields)
        {
            foreach (var (id, texts) in fields.CustomFields?.Texts ?? []) AddRich(part, id.ToString(), texts);
        }
    }
}
