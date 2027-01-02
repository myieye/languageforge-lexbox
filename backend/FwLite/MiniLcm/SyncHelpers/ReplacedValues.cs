using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.Normalization;

namespace MiniLcm.SyncHelpers;

/// <summary>
/// Whether an edit would replace what somebody else wrote since it began. An edit only adds to a list and removes from it, so
/// changes to the same list never meet. Parts that are gone by now aren't compared, because an edit doesn't bring them back.
/// A part that the edit takes away has to be as it was, with nothing more in it.
/// </summary>
public static class ReplacedValues
{
    /// <param name="seen">What the edit may replace: <paramref name="before"/>, or a newer state that whoever saves knows of</param>
    /// <param name="singleTexts">See <see cref="SingleTexts"/></param>
    /// <exception cref="ChangedMeanwhileException"/>
    public static void ThrowIfAny(Entry before, Entry after, Entry seen, Entry? current, HashSet<Guid>? singleTexts = null)
    {
        if (current is null) return;
        var (old, edited, known, now) = (ValuesOf(before, singleTexts), ValuesOf(after, singleTexts), ValuesOf(seen, singleTexts), ValuesOf(current, singleTexts));
        var parts = PartsOf(current).ToHashSet();
        foreach (var key in old.Keys.Union(edited.Keys))
        {
            if (!parts.Contains(key.Part)) continue;
            var (from, to, value) = (old.GetValueOrDefault(key), edited.GetValueOrDefault(key), now.GetValueOrDefault(key));
            if (IsChanged(from, to) && value.Text != known.GetValueOrDefault(key).Text && value.Text != to.Text) throw new ChangedMeanwhileException(current);
        }

        var takenAway = PartsOf(before).Except(PartsOf(after)).ToHashSet();
        if (takenAway.Count == 0) return;
        var knownParts = PartsOf(seen).Concat(PartsOf(after)).ToHashSet();
        if (PartsIn(current, takenAway).Any(part => !knownParts.Contains(part))
            || now.Any(value => takenAway.Contains(value.Key.Part) && known.GetValueOrDefault(value.Key).Text != value.Value.Text))
            throw new ChangedMeanwhileException(current);
    }

    /// <summary>The custom fields with only one text. A new one replaces it in whatever language it is, so there it doesn't count which one that is.</summary>
    public static async Task<HashSet<Guid>> SingleTexts(IAsyncEnumerable<CustomFieldDefinition> fields) =>
        await fields.Where(f => f.Type == CustomFieldType.SingleText).Select(f => f.Id).ToHashSetAsync();

    /// <summary>
    /// With the senses and examples that are in another entry by now, for <see cref="ThrowIfAny"/>: an edit of those is saved there
    /// </summary>
    public static async Task<Entry?> WithWhatMoved(Entry before, Entry? current, Func<Guid, Task<Sense?>> getSense, Func<Guid, Task<ExampleSentence?>> getExample)
    {
        if (current is null) return null;
        foreach (var sense in before.Senses.ExceptBy(current.Senses.Select(s => s.Id), s => s.Id))
        {
            if (await getSense(sense.Id) is { } moved) current.Senses.Add(moved);
        }
        foreach (var example in Examples(before).ExceptBy(Examples(current).Select(e => e.Id), e => e.Id).ToArray())
        {
            if (await getExample(example.Id) is { } moved) current.Senses.Add(new() { Id = moved.SenseId, ExampleSentences = [moved] });
        }
        return current;

        static IEnumerable<ExampleSentence> Examples(Entry entry) => entry.Senses.SelectMany(s => s.ExampleSentences);
    }

    /// <summary>Whether a deletion would take away more than was seen</summary>
    /// <exception cref="ChangedMeanwhileException"/>
    public static void ThrowIfNotStill(Entry seen, Entry? current)
    {
        if (current is null) return;
        var old = ValuesOf(seen);
        if (PartsOf(current).Except(PartsOf(seen)).Any() || ValuesOf(current).Any(now => old.GetValueOrDefault(now.Key).Text != now.Value.Text))
            throw new ChangedMeanwhileException(current);
    }

    /// <summary>An edit of the formatting replaces the text too. HasChanged tells what is saved.</summary>
    private static bool IsChanged(Value from, Value to) =>
        from.Text != to.Text || MultiStringDiff.HasChanged(from.Rich, to.Rich, out _);

    private static IEnumerable<Guid> PartsOf(Entry entry) => [entry.Id, .. entry.Senses.SelectMany(PartsOf)];
    private static IEnumerable<Guid> PartsOf(Sense sense) => [sense.Id, .. sense.Pictures.Select(p => p.Id), .. sense.ExampleSentences.SelectMany(PartsOf)];
    private static IEnumerable<Guid> PartsOf(ExampleSentence example) => [example.Id, .. example.Translations.Select(t => t.Id)];

    private static IEnumerable<Guid> PartsIn(Entry entry, HashSet<Guid> containers) => entry.Senses.SelectMany(sense =>
        containers.Contains(sense.Id) ? PartsOf(sense) : sense.ExampleSentences.Where(e => containers.Contains(e.Id)).SelectMany(PartsOf));

    private record struct Key(Guid Part, string Field, string? Ws = null);
    private record struct Value(string? Text, RichString? Rich);

    /// <summary>
    /// What somebody else changed is compared without its formatting, because the editor doesn't always send that as it is stored
    /// </summary>
    private static Dictionary<Key, Value> ValuesOf(Entry entry, HashSet<Guid>? singleTexts = null)
    {
        var values = new Dictionary<Key, Value>();
        Add(entry.Id, nameof(entry.LexemeForm), entry.LexemeForm);
        Add(entry.Id, nameof(entry.CitationForm), entry.CitationForm);
        AddRich(entry.Id, nameof(entry.LiteralMeaning), entry.LiteralMeaning);
        AddRich(entry.Id, nameof(entry.Note), entry.Note);
        AddCustom(entry.Id, entry);
        AddText(new(entry.Id, nameof(entry.MorphType)), entry.MorphType.ToString());
        foreach (var link in entry.Components.Concat(entry.ComplexForms))
            AddText(new(entry.Id, $"{link.ComplexFormEntryId} {link.ComponentEntryId} {link.ComponentSenseId}"), "linked");
        foreach (var variant in entry.VariantOf.Concat(entry.Variants)) AddText(new(entry.Id, variant.Ends().ToString()), "linked");
        foreach (var variant in entry.VariantOf.Concat(entry.Variants)) AddRich(entry.Id, $"{variant.Ends()} comment", variant.Comment);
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
                AddRichText(new(example.Id, nameof(example.Reference)), example.Reference);
                AddCustom(example.Id, example);
                foreach (var translation in example.Translations) AddRich(translation.Id, nameof(translation.Text), translation.Text);
            }
        }
        return values;

        void AddText(Key key, string? text)
        {
            if (!string.IsNullOrEmpty(text) && !StringNormalizer.IsOnlySpace(text)) values[key] = new(StringNormalizer.Normalize(text), null);
        }

        void AddRichText(Key key, RichString? text)
        {
            if (text is { IsEmpty: false }) values[key] = new(StringNormalizer.Normalize(text.GetPlainText()), text);
        }

        void Add(Guid part, string field, MultiString texts)
        {
            foreach (var (ws, text) in texts.Values) AddText(new(part, field, ws.Code), text);
        }

        void AddRich(Guid part, string field, RichMultiString texts)
        {
            foreach (var (ws, text) in texts) AddRichText(new(part, field, ws.Code), text);
        }

        void AddCustom(Guid part, IHasCustomFields fields)
        {
            foreach (var (id, texts) in fields.CustomFields?.Texts ?? [])
            {
                // One of only space is left out of what the app saves, so it isn't somebody else's change
                var shown = texts.Where(t => !StringNormalizer.IsOnlySpace(t.Value.GetPlainText()));
                if (singleTexts?.Contains(id) is true) AddRichText(new(part, id.ToString()), shown.FirstOrDefault().Value);
                else foreach (var (ws, text) in shown) AddRichText(new(part, id.ToString(), ws.Code), text);
            }
        }
    }
}
