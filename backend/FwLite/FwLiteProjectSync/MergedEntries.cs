using LcmCrdt.Merging;
using LcmCrdt.MiniLcmImp;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>Entries and senses that were merged, and where each is in the end</summary>
public record MergedEntries(IReadOnlyDictionary<Guid, Guid> Entries, IReadOnlyDictionary<Guid, Guid> Senses)
{
    public bool IsEmpty => Entries.Count == 0 && Senses.Count == 0;

    /// <summary>
    /// What somebody merged in FieldWorks, which keeps no record of it. Moving senses away and deleting the entry looks much the same,
    /// and then the other entry must not get the texts and links that the CRDT added to the deleted one. So this only takes it for a merge if everything
    /// that a merge keeps is there: all senses, the headword as a form of the other entry, and the texts. An overlooked merge syncs as moves and a delete.
    /// </summary>
    /// <param name="formsOf">the headword and allomorphs of an entry in FieldWorks</param>
    /// <param name="hasCustomTextsOf">whether the first one has the custom texts of the second one</param>
    public static MergedEntries Find(Entry[] before, Entry[] after, Func<Guid, MultiString[]> formsOf, Func<IHasCustomFields, IHasCustomFields, bool> hasCustomTextsOf)
    {
        var sensesAfter = after.SelectMany(e => e.Senses.Select(s => (Entry: e, Sense: s))).ToDictionary(s => s.Sense.Id);
        var entriesAfter = after.ToDictionary(e => e.Id);
        Dictionary<Guid, Guid> entries = [], senses = [];
        var goneSenses = before.SelectMany(e => e.Senses).Where(s => !sensesAfter.ContainsKey(s.Id)).ToArray();
        if (goneSenses.Length > 0)
        {
            var senseOf = after.SelectMany(e => e.Senses)
                .SelectMany(s => PartsOf(s).Select(id => (Id: id, SenseId: s.Id)))
                .DistinctBy(p => p.Id)
                .ToDictionary(p => p.Id, p => p.SenseId);
            foreach (var sense in goneSenses)
            {
                if (TheOnly(PartsOf(sense).Select(id => senseOf.GetValueOrDefault(id))) is { } intoId && HasTextsOf(sensesAfter[intoId].Sense, sense, hasCustomTextsOf))
                    senses[sense.Id] = intoId;
            }
        }
        foreach (var entry in before.Where(e => !entriesAfter.ContainsKey(e.Id)))
        {
            var kept = entry.Senses.Select(s => senses.GetValueOrDefault(s.Id, s.Id)).Where(sensesAfter.ContainsKey);
            if (TheOnly(kept.Select(id => sensesAfter[id].Entry.Id)) is not { } intoId) continue;
            var into = entriesAfter[intoId];
            var hasAllSenses = entry.Senses.All(s => sensesAfter.ContainsKey(s.Id) || senses.ContainsKey(s.Id) || into.Senses.Any(other => HasTextsOf(other, s, hasCustomTextsOf)));
            if (hasAllSenses && HasFormOf(formsOf(intoId), entry)
                && MergedTexts.HasAll(into.Note, entry.Note) && MergedTexts.HasAll(into.LiteralMeaning, entry.LiteralMeaning) && hasCustomTextsOf(into, entry))
                entries[entry.Id] = intoId;
        }
        return new(entries, senses);

        static Guid? TheOnly(IEnumerable<Guid> ids) => ids.Distinct().Take(2).ToArray() is [var id] && id != Guid.Empty ? id : null;
    }

    // Without any text there is nothing to tell by
    private static bool HasTextsOf(Sense into, Sense sense, Func<IHasCustomFields, IHasCustomFields, bool> hasCustomTextsOf) =>
        (sense.Gloss.Values.Values.Any(text => !string.IsNullOrEmpty(text)) || sense.Definition.Values.Any(text => !text.IsEmpty))
        && MergedTexts.HasAll(into.Gloss, sense.Gloss) && MergedTexts.HasAll(into.Definition, sense.Definition) && hasCustomTextsOf(into, sense);

    // It becomes an allomorph, or fills up the headword when the two don't differ in the first writing system
    private static bool HasFormOf(MultiString[] forms, Entry entry) =>
        entry.LexemeForm.Values.Values.Any(text => !string.IsNullOrEmpty(text)) && forms.Any(form => MergedTexts.HasAll(form, entry.LexemeForm));

    /// <summary>
    /// Whether FieldWorks has a merge that was made and undone in the CRDT, because the sync that brought it stopped before it wrote the snapshot.
    /// If FieldWorks's entry still has all texts, it may as well be a merge of its own, so it stays one: nothing is lost with it.
    /// </summary>
    /// <param name="merged">the merged entry at the last sync, which FieldWorks doesn't have any more</param>
    /// <param name="into">the entry that it was merged into, in FieldWorks</param>
    /// <param name="before">the same one at the last sync, if it was there</param>
    /// <param name="goneSenses">those at the last sync that the merge combined, and FieldWorks doesn't have</param>
    public bool IsUndone(Entry merged, Entry into, Entry? before, UndoneMerge merge, Sense[] goneSenses, MultiString[] formsOfInto,
        Func<IHasCustomFields, IHasCustomFields, bool> hasCustomTextsOf, IReadOnlySet<Guid> singleTextFields)
    {
        // Not if it was only deleted since
        var parts = merged.Senses.SelectMany(s => PartsOf(s).Prepend(s.Id)).ToHashSet();
        if (!into.Senses.SelectMany(s => PartsOf(s).Prepend(s.Id)).Any(parts.Contains) || !HasFormOf(formsOfInto, merged)) return false;
        return !Entries.ContainsKey(merged.Id)
            || goneSenses.Any(s => !Senses.ContainsKey(s.Id) && !into.Senses.Any(other => HasTextsOf(other, s, hasCustomTextsOf)))
            || (before is not null && (MergedTexts.HasReplaced(before, merge.Into, into, singleTextFields)
                || before.Senses.Any(s => merge.Into.Senses.FirstOrDefault(o => o.Id == s.Id) is { } left && into.Senses.FirstOrDefault(o => o.Id == s.Id) is { } now && MergedTexts.HasReplaced(s, left, now, singleTextFields))));
    }

    private static IEnumerable<Guid> PartsOf(Sense sense) => sense.ExampleSentences.Select(e => e.Id).Concat(sense.Pictures.Select(p => p.Id));

    public MergedEntries With(IEnumerable<KeyValuePair<Guid, Guid>> entries, IEnumerable<KeyValuePair<Guid, Guid>> senses) =>
        new(entries.Concat(Entries).DistinctBy(m => m.Key).ToDictionary(), senses.Concat(Senses).DistinctBy(m => m.Key).ToDictionary());

    public MergedEntries Without(IReadOnlySet<Guid> entries, IReadOnlySet<Guid> senses) =>
        new(Entries.Where(m => !entries.Contains(m.Key)).ToDictionary(), Senses.Where(m => !senses.Contains(m.Key)).ToDictionary());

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
