using LcmCrdt.Merging;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>Entries and senses that were merged, and where each is in the end</summary>
public record MergedEntries(IReadOnlyDictionary<Guid, Guid> Entries, IReadOnlyDictionary<Guid, Guid> Senses)
{
    public bool IsEmpty => Entries.Count == 0 && Senses.Count == 0;

    /// <summary>
    /// What somebody merged in FieldWorks. It only shows in what is left: an entry is gone, and those of its senses that aren't are all in one other entry.
    /// Of a merged sense that is gone, the examples and pictures are in one other sense.
    /// Moving everything away and then deleting the entry looks the same. That is harmless: FieldWorks's links and texts are compared afterwards in any case,
    /// and what only the CRDT has (comments, and what was added since) is kept with the senses instead of being deleted.
    /// </summary>
    public static MergedEntries Find(Entry[] before, Entry[] after)
    {
        var entryOf = after.SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id))).ToDictionary(s => s.Id, s => s.EntryId);
        var entryIds = after.Select(e => e.Id).ToHashSet();
        var goneSenses = before.SelectMany(e => e.Senses).Where(s => !entryOf.ContainsKey(s.Id)).ToArray();
        Dictionary<Guid, Guid> entries = [], senses = [];
        if (goneSenses.Length > 0)
        {
            var senseOf = after.SelectMany(e => e.Senses)
                .SelectMany(s => PartsOf(s).Select(id => (Id: id, SenseId: s.Id)))
                .DistinctBy(p => p.Id)
                .ToDictionary(p => p.Id, p => p.SenseId);
            foreach (var sense in goneSenses)
            {
                if (TheOnly(PartsOf(sense).Where(senseOf.ContainsKey).Select(id => senseOf[id])) is { } intoId) senses[sense.Id] = intoId;
            }
        }
        foreach (var entry in before.Where(e => !entryIds.Contains(e.Id)))
        {
            var ids = entry.Senses.Select(s => senses.GetValueOrDefault(s.Id, s.Id)).Where(entryOf.ContainsKey);
            if (TheOnly(ids.Select(id => entryOf[id])) is { } intoId) entries[entry.Id] = intoId;
        }
        return new(entries, senses);

        static IEnumerable<Guid> PartsOf(Sense sense) => sense.ExampleSentences.Select(e => e.Id).Concat(sense.Pictures.Select(p => p.Id));
        static Guid? TheOnly(IEnumerable<Guid> ids) => ids.Distinct().Take(2).ToArray() is [var id] ? id : null;
    }

    /// <summary>
    /// The entries as if these merges had been made in them. Only what they contain and link to: texts stay as they were.
    /// </summary>
    /// <param name="joinVariants">
    /// Whether a repeated variant link gets the types and comments of all, as in the CRDT. FieldWorks leaves both links, and only the first one is read
    /// </param>
    public Entry[] ApplyTo(Entry[] entries, bool joinVariants = false)
    {
        if (IsEmpty) return entries;
        var byId = entries.ToDictionary(e => e.Id);
        var senseIds = entries.SelectMany(e => e.Senses).Select(s => s.Id).ToHashSet();
        var mergedEntries = Entries.Where(m => byId.ContainsKey(m.Key) && byId.ContainsKey(m.Value)).ToDictionary();
        var mergedSenses = Senses.Where(m => senseIds.Contains(m.Key) && senseIds.Contains(m.Value)).ToDictionary();
        var sourcesOf = entries.Where(e => mergedEntries.ContainsKey(e.Id)).ToLookup(e => mergedEntries[e.Id]);
        var mergedInto = entries.SelectMany(e => e.Senses).Where(s => mergedSenses.ContainsKey(s.Id)).ToLookup(s => mergedSenses[s.Id]);

        var result = entries.Where(e => !mergedEntries.ContainsKey(e.Id)).Select(entry => sourcesOf.Contains(entry.Id) ? WithAll(entry, sourcesOf[entry.Id]) : entry)
            .Select(e => e.Senses.Any(s => mergedSenses.ContainsKey(s.Id) || mergedInto.Contains(s.Id))
                ? e with { Senses = [.. e.Senses.Where(s => !mergedSenses.ContainsKey(s.Id)).Select(s => mergedInto.Contains(s.Id) ? WithParts(s, mergedInto[s.Id]) : s)] }
                : e)
            .ToArray();
        var entryOf = result.SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id))).ToDictionary(s => s.Id, s => s.EntryId);
        return [.. result.Select(e => WithLinks(e, entryOf, mergedEntries, mergedSenses, joinVariants))];
    }

    private static Entry WithAll(Entry entry, IEnumerable<Entry> sources) => entry with
    {
        Senses = [.. entry.Senses, .. sources.SelectMany(s => s.Senses)],
        PublishIn = [.. entry.PublishIn.Concat(sources.SelectMany(s => s.PublishIn)).DistinctBy(p => p.Id)],
        ComplexFormTypes = [.. entry.ComplexFormTypes.Concat(sources.SelectMany(s => s.ComplexFormTypes)).DistinctBy(t => t.Id)],
        Components = [.. entry.Components, .. sources.SelectMany(s => s.Components)],
        ComplexForms = [.. entry.ComplexForms, .. sources.SelectMany(s => s.ComplexForms)],
        VariantOf = [.. entry.VariantOf, .. sources.SelectMany(s => s.VariantOf)],
        Variants = [.. entry.Variants, .. sources.SelectMany(s => s.Variants)],
    };

    private static Sense WithParts(Sense sense, IEnumerable<Sense> sources)
    {
        var copy = sense.Copy();
        foreach (var source in sources.Select(s => s.Copy()))
        {
            copy.ExampleSentences.AddRange(source.ExampleSentences);
            copy.Pictures.AddRange(source.Pictures);
            copy.SemanticDomains = [.. copy.SemanticDomains.UnionBy(source.SemanticDomains, d => d.Id)];
        }
        return copy;
    }

    private static Entry WithLinks(Entry entry, Dictionary<Guid, Guid> entryOf, Dictionary<Guid, Guid> mergedEntries, Dictionary<Guid, Guid> mergedSenses, bool joinVariants)
    {
        var components = entry.Components.Concat(entry.ComplexForms);
        var variants = entry.VariantOf.Concat(entry.Variants);
        if (!components.Any(c => IsMerged(c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId))
            && !variants.Any(v => IsMerged(v.VariantEntryId, v.MainEntryId, v.MainSenseId))) return entry;
        return entry with
        {
            Components = Repointed(entry.Components),
            ComplexForms = Repointed(entry.ComplexForms),
            VariantOf = RepointedVariants(entry.VariantOf),
            Variants = RepointedVariants(entry.Variants),
        };

        bool IsMerged(Guid entryId, Guid otherId, Guid? senseId) =>
            mergedEntries.ContainsKey(entryId) || mergedEntries.ContainsKey(otherId) || (senseId is { } id && mergedSenses.ContainsKey(id));

        List<ComplexFormComponent> Repointed(List<ComplexFormComponent> links) =>
        [
            .. links.Select(link =>
            {
                var copy = link.Copy();
                copy.ComplexFormEntryId = Follow(link.ComplexFormEntryId, mergedEntries);
                (copy.ComponentEntryId, copy.ComponentSenseId) = Target(link.ComponentEntryId, link.ComponentSenseId);
                return copy;
            }).Where(c => c.ComplexFormEntryId != c.ComponentEntryId).DistinctBy(c => (c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId))
        ];

        // The one that stays first, so that they are joined in the same order everywhere
        List<Variant> RepointedVariants(List<Variant> links) =>
        [
            .. links.OrderBy(v => joinVariants && IsMerged(v.VariantEntryId, v.MainEntryId, v.MainSenseId)).Select(link =>
            {
                var (entryId, senseId) = Target(link.MainEntryId, link.MainSenseId);
                return link with { VariantEntryId = Follow(link.VariantEntryId, mergedEntries), MainEntryId = entryId, MainSenseId = senseId };
            }).Where(v => v.VariantEntryId != v.MainEntryId).GroupBy(v => v.Ends()).Select(same => joinVariants ? same.Aggregate(Joined) : same.First())
        ];

        static Variant Joined(Variant link, Variant other) => link with
        {
            Types = [.. link.Types.UnionBy(other.Types, t => t.Id)],
            Comment = EntryMerge.Join(link.Comment, other.Comment)
        };

        (Guid EntryId, Guid? SenseId) Target(Guid entryId, Guid? senseId)
        {
            if (senseId is null) return (Follow(entryId, mergedEntries), null);
            var id = Follow(senseId.Value, mergedSenses);
            return (entryOf.TryGetValue(id, out var owner) ? owner : Follow(entryId, mergedEntries), id);
        }

        static Guid Follow(Guid id, Dictionary<Guid, Guid> merged) => merged.GetValueOrDefault(id, id);
    }
}
