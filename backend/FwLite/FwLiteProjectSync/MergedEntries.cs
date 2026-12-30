using LcmCrdt.Merging;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>Entries and senses that were merged, and where each is in the end</summary>
public record MergedEntries(IReadOnlyDictionary<Guid, Guid> Entries, IReadOnlyDictionary<Guid, Guid> Senses)
{
    public bool IsEmpty => Entries.Count == 0 && Senses.Count == 0;

    /// <summary>
    /// What somebody merged in FieldWorks, which keeps no record of it. Moving senses away and deleting the entry looks much the same,
    /// and then the other entry must not get the texts and links that the CRDT added to the deleted one. So this only takes it for a merge if everything
    /// that a merge keeps is there: all senses, the headword as a form of the other entry, and the texts. Unless the headword is an allomorph there now,
    /// beside another headword: only a merge does that, so it is one also when somebody moved, edited or deleted some of the rest before the sync.
    /// An overlooked merge syncs as moves and a delete, which deletes what only the CRDT knows of the entry: comments, and what was added since the last sync.
    /// Two senses only count as combined if the texts are there too: an example that was moved before its sense was deleted looks the same otherwise.
    /// One without examples and pictures is only looked for in its own entry, or the one that it was merged into. There a text must be exactly
    /// what FieldWorks makes of the two: people also copy a text before they delete a sense, or write one that has its words.
    /// </summary>
    /// <param name="formsOf">the headword and allomorphs of an entry in FieldWorks</param>
    /// <param name="hasCustomTextsOf">whether the first one has the custom texts of the second one</param>
    public static MergedEntries Find(Entry[] before, Entry[] after, Func<Guid, MultiString[]> formsOf, Func<IHasCustomFields, IHasCustomFields, bool> hasCustomTextsOf)
    {
        var sensesAfter = after.SelectMany(e => e.Senses.Select(s => (Entry: e, Sense: s))).ToDictionary(s => s.Sense.Id);
        var entriesAfter = after.ToDictionary(e => e.Id);
        var sensesBefore = before.SelectMany(e => e.Senses).ToDictionary(s => s.Id);
        Dictionary<Guid, Guid> entries = [], senses = [];
        var goneSenses = before.SelectMany(e => e.Senses).Where(s => !sensesAfter.ContainsKey(s.Id)).ToArray();
        Dictionary<Guid, Guid> senseOf = [];
        if (goneSenses.Length > 0)
        {
            senseOf = after.SelectMany(e => e.Senses)
                .SelectMany(s => PartsOf(s).Select(id => (Id: id, SenseId: s.Id)))
                .DistinctBy(p => p.Id)
                .ToDictionary(p => p.Id, p => p.SenseId);
            foreach (var sense in goneSenses)
            {
                if (TheOnly(PartsOf(sense).Select(id => senseOf.GetValueOrDefault(id))) is { } intoId && HasTextsOf(sensesAfter[intoId].Sense, sense))
                    senses[sense.Id] = intoId;
            }
        }
        foreach (var entry in before.Where(e => entriesAfter.ContainsKey(e.Id))) FindByTexts(entry, entriesAfter[entry.Id]);
        foreach (var entry in before.Where(e => !entriesAfter.ContainsKey(e.Id)))
        {
            var kept = entry.Senses.Select(s => senses.GetValueOrDefault(s.Id, s.Id)).Where(sensesAfter.ContainsKey);
            if (TheOnly(kept.Select(id => sensesAfter[id].Entry.Id)) is { } intoId)
            {
                var into = entriesAfter[intoId];
                var hasAllSenses = entry.Senses.All(s => sensesAfter.ContainsKey(s.Id) || senses.ContainsKey(s.Id) || into.Senses.Any(other => HasTextsOf(other, s)));
                if (hasAllSenses && HasFormOf(entry, intoId)
                    && MergedTexts.HasAll(into.Note, entry.Note) && MergedTexts.HasAll(into.LiteralMeaning, entry.LiteralMeaning) && hasCustomTextsOf(into, entry))
                {
                    entries[entry.Id] = intoId;
                    continue;
                }
            }
            // Where its senses are, or what they became part of, or what was in them
            var holders = entry.Senses.Select(s => senses.GetValueOrDefault(s.Id, s.Id))
                .Concat(entry.Senses.Where(s => !sensesAfter.ContainsKey(s.Id)).SelectMany(PartsOf).Select(id => senseOf.GetValueOrDefault(id)))
                .Where(sensesAfter.ContainsKey).Select(id => sensesAfter[id].Entry.Id);
            if (TheOnly(holders.Where(id => HasAllomorphOf(entry, id))) is { } holderId) entries[entry.Id] = holderId;
        }
        foreach (var entry in before.Where(e => entries.ContainsKey(e.Id))) FindByTexts(entry, entriesAfter[entries[entry.Id]]);
        return new(entries, senses);

        // A sense without examples and pictures leaves only one sign: another one has got all it had, with a text joined as only a merge does
        void FindByTexts(Entry entry, Entry into)
        {
            var gone = entry.Senses.Where(s => !sensesAfter.ContainsKey(s.Id)).ToArray();
            foreach (var sense in gone.Where(s => !PartsOf(s).Any()))
            {
                if (TheOnly(into.Senses.Where(s => sensesBefore.TryGetValue(s.Id, out var old) && HasBecomePartOf(s, old, sense, gone)).Select(s => s.Id)) is { } intoId)
                    senses[sense.Id] = intoId;
            }
        }

        static bool HasBecomePartOf(Sense into, Sense intoBefore, Sense sense, Sense[] gone) =>
            HasTextsOf(into, sense) && sense.SemanticDomains.All(d => into.SemanticDomains.Any(o => o.Id == d.Id))
            && (MergedTexts.IsAnyJoined(into.Gloss, intoBefore.Gloss, sense.Gloss, [.. gone.Select(s => s.Gloss)])
                || MergedTexts.IsAnyJoined(into.Definition, intoBefore.Definition, sense.Definition, [.. gone.Select(s => s.Definition)]));

        static IEnumerable<Guid> PartsOf(Sense sense) => sense.ExampleSentences.Select(e => e.Id).Concat(sense.Pictures.Select(p => p.Id));
        static Guid? TheOnly(IEnumerable<Guid> ids) => ids.Distinct().Take(2).ToArray() is [var id] && id != Guid.Empty ? id : null;
        // Without any text there is nothing to tell by
        bool HasTextsOf(Sense into, Sense sense) =>
            (sense.Gloss.Values.Values.Any(text => !string.IsNullOrEmpty(text)) || sense.Definition.Values.Any(text => !text.IsEmpty))
            && MergedTexts.HasAll(into.Gloss, sense.Gloss) && MergedTexts.HasAll(into.Definition, sense.Definition) && hasCustomTextsOf(into, sense);
        // It becomes an allomorph, or fills up the headword when the two don't differ in the first writing system
        bool HasFormOf(Entry entry, Guid intoId) => formsOf(intoId).Any(form => MergedTexts.IsFormWith(form, entry.LexemeForm));
        // Homographs have no such sign: the headword of the one that stays is the same already
        bool HasAllomorphOf(Entry entry, Guid intoId) =>
            !MergedTexts.IsFormWith(entriesAfter[intoId].LexemeForm, entry.LexemeForm) && HasFormOf(entry, intoId);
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
            Types = VariantTypeRef.Join(link.Types, other.Types),
            Comment = JoinedTexts.Join(link.Comment, other.Comment)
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
