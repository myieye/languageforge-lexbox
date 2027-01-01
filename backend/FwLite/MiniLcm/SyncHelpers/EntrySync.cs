using MiniLcm.Exceptions;
using MiniLcm.Models;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

namespace MiniLcm.SyncHelpers;

public static class EntrySync
{
    /// <param name="treeIsArrangedLater">
    /// For FieldWorks' changes: only the order of senses with the same parent is synced,
    /// and the caller puts them in the order of the tree with <see cref="ReorderSenses"/>
    /// </param>
    public static async Task<int> SyncFull(Entry[] beforeEntries,
        Entry[] afterEntries,
        IMiniLcmApi api,
        bool treeIsArrangedLater = false)
    {
        var (changes, addedEntries) = await SyncWithoutComplexFormsAndComponents(beforeEntries, afterEntries, api, treeIsArrangedLater);
        var afterIds = afterEntries.Select(after => after.Id).ToHashSet();
        var updatedBeforeEntries = beforeEntries.Where(before => afterIds.Contains(before.Id));
        changes += await SyncComplexFormsAndComponents([.. updatedBeforeEntries, .. addedEntries], afterEntries, api);
        return changes;
    }

    public static async Task<(int Changes, ICollection<Entry> Added)> SyncWithoutComplexFormsAndComponents(Entry[] beforeEntries,
        Entry[] afterEntries,
        IMiniLcmApi api,
        bool treeIsArrangedLater = false)
    {
        var context = SyncContext.For(beforeEntries, afterEntries, treeIsArrangedLater);
        var (changes, added) = await DiffCollection.DiffAndGetAdded(beforeEntries, afterEntries, new EntriesDiffApi(api, context));
        changes += await context.FlushDeletes();
        return (changes, added);
    }

    /// <summary>
    /// Syncs only the complex forms, components and variants of the before and after entries.
    /// <exception cref="InvalidOperationException">When the before and after entries do not match.</exception>
    /// </summary>
    public static async Task<int> SyncComplexFormsAndComponents(Entry[] beforeEntries,
        Entry[] afterEntries,
        IMiniLcmApi api)
    {
        (beforeEntries, afterEntries) = WithLinksToCompare(beforeEntries, afterEntries);

        // Every removed link goes before any is added: until then a new link can seem to close a loop, and would be dropped for good
        var (changes, remainingEntries) = await RemoveComplexFormsAndComponents(beforeEntries, afterEntries, api);
        return changes + await DiffCollection.Diff(remainingEntries, afterEntries,
            new ObjectWithIdCollectionReplaceDiffApi<Entry>(
                (before, after) => SyncComplexFormsAndComponents(before, after, api)));
    }

    private static (Entry[] Before, Entry[] After) WithLinksToCompare(Entry[] beforeEntries, Entry[] afterEntries)
    {
        // A link is on both entries. When both are here, the side of the complex form or variant is enough.
        // The other side would even remove the link when its sense has moved, from the entry that had the sense
        var entryIds = afterEntries.Select(e => e.Id).ToHashSet();
        // A link follows its sense to another entry, in both apis. So it is still the same link, and nothing has to be synced
        var senseOwners = afterEntries.SelectMany(e => e.Senses.Select(s => (s.Id, EntryId: e.Id))).ToDictionary(s => s.Id, s => s.EntryId);
        return (
            [.. beforeEntries.Select(e => WithLinksOnTheirSensesEntry(WithoutLinksToOwnSenses(WithoutRepeatedLinks(e)), senseOwners))],
            [.. afterEntries.Select(e => WithLinksOnTheirSensesEntry(WithoutRepeatedLinks(e), senseOwners))]);

        // Neither side shows a link from an entry to its own sense, but both keep it: a sense that moved there wasn't unlinked
        Entry WithoutLinksToOwnSenses(Entry entry) =>
            entry.VariantOf.Any(IsVariantOfOwnSense) || entry.Components.Any(IsOwnSense)
                ? entry with
                {
                    VariantOf = [.. entry.VariantOf.Where(v => !IsVariantOfOwnSense(v))],
                    Components = [.. entry.Components.Where(c => !IsOwnSense(c))],
                }
                : entry;

        bool IsVariantOfOwnSense(Variant v) => v.MainSenseId is { } senseId && senseOwners.GetValueOrDefault(senseId) == v.VariantEntryId;
        bool IsOwnSense(ComplexFormComponent c) => c.ComponentSenseId is { } senseId && senseOwners.GetValueOrDefault(senseId) == c.ComplexFormEntryId;

        Entry WithoutRepeatedLinks(Entry entry) =>
            entry.Variants.Any(v => entryIds.Contains(v.VariantEntryId)) || entry.ComplexForms.Any(c => entryIds.Contains(c.ComplexFormEntryId))
                ? entry with
                {
                    Variants = [.. entry.Variants.Where(v => !entryIds.Contains(v.VariantEntryId))],
                    ComplexForms = [.. entry.ComplexForms.Where(c => !entryIds.Contains(c.ComplexFormEntryId))],
                }
                : entry;
    }

    private static Entry WithLinksOnTheirSensesEntry(Entry entry, Dictionary<Guid, Guid> senseOwners)
    {
        if (!entry.Components.Concat(entry.ComplexForms).Any(HasMoved)) return entry;
        return entry with
        {
            Components = OnTheirSensesEntry(entry.Components),
            ComplexForms = OnTheirSensesEntry(entry.ComplexForms),
        };

        // An older sync can have saved a second link to the sense, with its old entry. Its place is out of date
        List<ComplexFormComponent> OnTheirSensesEntry(List<ComplexFormComponent> links)
        {
            var alreadyThere = links.Where(l => !HasMoved(l)).Select(ComponentKey).ToHashSet();
            return [.. links.Select(l => HasMoved(l) ? Moved(l) : l)
                .Where((l, i) => !HasMoved(links[i]) || !alreadyThere.Contains(ComponentKey(l)))
                .DistinctBy(ComponentKey)];
        }

        bool HasMoved(ComplexFormComponent c) =>
            c.ComponentSenseId is { } senseId && senseOwners.TryGetValue(senseId, out var owner) && owner != c.ComponentEntryId;

        ComplexFormComponent Moved(ComplexFormComponent c)
        {
            var moved = c.Copy();
            moved.ComponentEntryId = senseOwners[c.ComponentSenseId!.Value];
            return moved;
        }
    }

    private static async Task<(int Changes, Entry[] Remaining)> RemoveComplexFormsAndComponents(Entry[] beforeEntries, Entry[] afterEntries, IMiniLcmApi api)
    {
        var changes = 0;
        var afterLinks = afterEntries.SelectMany(e => e.Components.Concat(e.ComplexForms)).Select(ComponentKey).ToHashSet();
        var afterVariants = afterEntries.SelectMany(e => e.VariantOf.Concat(e.Variants)).Select(v => v.Ends()).ToHashSet();
        var remaining = beforeEntries.ToArray();
        for (var i = 0; i < remaining.Length; i++)
        {
            var before = remaining[i];
            if (before.Components.Concat(before.ComplexForms).All(c => afterLinks.Contains(ComponentKey(c)))
                && before.VariantOf.Concat(before.Variants).All(v => afterVariants.Contains(v.Ends()))) continue;
            remaining[i] = before with
            {
                Components = [.. before.Components.Where(c => afterLinks.Contains(ComponentKey(c)))],
                ComplexForms = [.. before.ComplexForms.Where(c => afterLinks.Contains(ComponentKey(c)))],
                VariantOf = [.. before.VariantOf.Where(v => afterVariants.Contains(v.Ends()))],
                Variants = [.. before.Variants.Where(v => afterVariants.Contains(v.Ends()))],
            };
            changes += await SyncComplexFormsAndComponents(before, remaining[i], api);
        }
        return (changes, remaining);
    }

    // we can't use the ID as there's none defined by Fw so it won't work as a sync key
    private static (Guid, Guid, Guid?) ComponentKey(ComplexFormComponent component) =>
        (component.ComplexFormEntryId, component.ComponentEntryId, component.ComponentSenseId);

    /// <summary>
    /// The viewer's updateEntry path.
    /// </summary>
    public static async Task<int> SyncFull(Entry beforeEntry, Entry afterEntry, IMiniLcmApi api)
    {
        (beforeEntry, afterEntry) = (WithOwnIdInLinks(beforeEntry), WithOwnIdInLinks(afterEntry));
        var (linksBefore, linksAfter) = WithLinksToCompare([beforeEntry], [afterEntry]);
        // Before the rest: only without components can it be a root, or have no complex form type
        var (changes, remaining) = await RemoveComplexFormsAndComponents(linksBefore, linksAfter, api);
        var context = SyncContext.For(beforeEntry, afterEntry);
        changes += await SyncWithoutComplexFormsAndComponents(beforeEntry, afterEntry, api, context);
        changes += await context.FlushDeletes();
        changes += await SyncComplexFormsAndComponents(remaining, [afterEntry], api);
        return changes;
    }

    /// <summary>Clients may leave out the entry's own id in its links, but it is part of the key they are compared by</summary>
    private static Entry WithOwnIdInLinks(Entry entry)
    {
        return entry with
        {
            Components = [.. entry.Components.Select(c => c.ComplexFormEntryId == default ? Component(c, x => x.ComplexFormEntryId = entry.Id) : c)],
            ComplexForms = [.. entry.ComplexForms.Select(c => c.ComponentEntryId == default ? Component(c, x => x.ComponentEntryId = entry.Id) : c)],
            VariantOf = [.. entry.VariantOf.Select(v => v.VariantEntryId == default ? v with { VariantEntryId = entry.Id } : v)],
            Variants = [.. entry.Variants.Select(v => v.MainEntryId == default ? v with { MainEntryId = entry.Id } : v)],
        };

        static ComplexFormComponent Component(ComplexFormComponent component, Action<ComplexFormComponent> setId)
        {
            var copy = component.Copy();
            setId(copy);
            return copy;
        }
    }

    private static async Task<int> SyncWithoutComplexFormsAndComponents(Entry beforeEntry, Entry afterEntry, IMiniLcmApi api, SyncContext context)
    {
        try
        {
            var updateObjectInput = EntryDiffToUpdate(beforeEntry, afterEntry);
            if (updateObjectInput is not null) await api.SubmitUpdateEntry(afterEntry.Id, updateObjectInput);
            var changes = await SensesSync(afterEntry.Id, beforeEntry.Senses, afterEntry.Senses, api, context);
            changes += await Sync(afterEntry.Id, beforeEntry.ComplexFormTypes, afterEntry.ComplexFormTypes, api);
            changes += await SyncPublications(afterEntry.Id, beforeEntry.PublishIn, afterEntry.PublishIn, api);
            changes += await CustomFieldValuesSync.Sync(afterEntry.Id, afterEntry.Id, beforeEntry, afterEntry, api);
            return changes + (updateObjectInput is null ? 0 : 1);
        }
        catch (Exception e)
        {
            throw new SyncObjectException($"Failed to sync entry {afterEntry.Id}", e);
        }
    }

    public static async Task<int> SyncComplexFormsAndComponents(Entry beforeEntry, Entry afterEntry, IMiniLcmApi api)
    {
        try
        {
            var changes = 0;
            changes += await SyncComplexFormComponents(beforeEntry.Components, afterEntry.Components, api);
            changes += await SyncComplexForms(beforeEntry.ComplexForms, afterEntry.ComplexForms, api);
            changes += await DiffCollection.Diff(beforeEntry.VariantOf, afterEntry.VariantOf, new VariantsDiffApi(api));
            changes += await DiffCollection.Diff(beforeEntry.Variants, afterEntry.Variants, new VariantsDiffApi(api));
            return changes;
        }
        catch (Exception e)
        {
            throw new SyncObjectException($"Failed to sync complex forms, components and variants of entry {afterEntry.Id}", e);
        }
    }

    private static async Task<int> SyncPublications(Guid entryId,
        IList<Publication> beforePublications,
        IList<Publication> afterPublications,
        IMiniLcmApi api)
    {
        return await DiffCollection.Diff(
            beforePublications,
            afterPublications,
            new PublicationsDiffApi(api, entryId));
    }

    private static async Task<int> Sync(Guid entryId,
        IList<ComplexFormType> beforeComplexFormTypes,
        IList<ComplexFormType> afterComplexFormTypes,
        IMiniLcmApi api)
    {
        return await DiffCollection.Diff(
            beforeComplexFormTypes,
            afterComplexFormTypes,
            new ComplexFormTypesDiffApi(api, entryId));
    }

    private static async Task<int> SyncComplexFormComponents(IList<ComplexFormComponent> beforeComponents, IList<ComplexFormComponent> afterComponents, IMiniLcmApi api)
    {
        return await DiffCollection.DiffOrderable(
            beforeComponents,
            afterComponents,
            new ComplexFormComponentsDiffApi(api)
        );
    }

    private static async Task<int> SyncComplexForms(IList<ComplexFormComponent> beforeComponents, IList<ComplexFormComponent> afterComponents, IMiniLcmApi api)
    {
        return await DiffCollection.Diff(
            beforeComponents,
            afterComponents,
            new ComplexFormsDiffApi(api)
        );
    }

    private static async Task<int> SensesSync(Guid entryId,
        IList<Sense> beforeSenses,
        IList<Sense> afterSenses,
        IMiniLcmApi api,
        SyncContext context)
    {
        var places = context.TreeIsArrangedLater
            ? await SenseTree.FindPlaces(beforeSenses, afterSenses, context.KnowsParentsBefore, async id => (await api.GetSense(id))?.EntryId == entryId)
            : null;
        return await DiffCollection.DiffOrderable(beforeSenses, afterSenses, new SensesDiffApi(api, entryId, context), places);
    }

    /// <summary>Changes nothing but the order of the entry's senses.</summary>
    /// <param name="subsenses">
    /// They are moved rather than another sense, although that can be more changes: a sense that is moved here stays where it is
    /// when an older move or merge arrives from an offline device, and the ones around it wouldn't.
    /// </param>
    public static async Task<int> ReorderSenses(Entry entry, IList<Sense> ordered, IReadOnlySet<Guid> subsenses, IMiniLcmApi api)
    {
        if (entry.Senses.Select(s => s.Id).SequenceEqual(ordered.Select(s => s.Id))) return 0;
        var stays = FindSensesThatStay(entry.Senses, ordered, subsenses);
        var start = 0;
        for (var i = 0; i <= ordered.Count; i++)
        {
            if (i < ordered.Count && !stays.Contains(ordered[i].Id)) continue;
            await PlaceBetweenNeighbours(start, i - 1);
            start = i + 1;
        }
        return ordered.Count - stays.Count;

        // The middle one first: one after the other, each would halve the space that is left, and after about 50 there is none
        async Task PlaceBetweenNeighbours(int first, int last)
        {
            if (first > last) return;
            var middle = (first + last) / 2;
            await api.SubmitMoveSense(entry.Id, ordered[middle].Id, new BetweenPosition(ordered.ElementAtOrDefault(first - 1)?.Id, ordered.ElementAtOrDefault(last + 1)?.Id));
            await PlaceBetweenNeighbours(first, middle - 1);
            await PlaceBetweenNeighbours(middle + 1, last);
        }
    }

    /// <summary>
    /// As many top level senses as possible that are in the right order already, and then as many subsenses.
    /// Only one of those that share a position, which two devices can give them: nothing can be put between them.
    /// </summary>
    private static HashSet<Guid> FindSensesThatStay(IList<Sense> before, IList<Sense> ordered, IReadOnlySet<Guid> subsenses)
    {
        var positions = before.ToDictionary(s => s.Id, s => s.Order);
        var stays = DiffCollection.LongestChain(ordered.Count,
            i => subsenses.Contains(ordered[i].Id) ? 1 : ordered.Count + 1,
            (i, j) => positions[ordered[i].Id] < positions[ordered[j].Id]);
        return [.. stays.Select(i => ordered[i].Id)];
    }

    public static UpdateObjectInput<Entry>? EntryDiffToUpdate(Entry beforeEntry, Entry afterEntry)
    {
        JsonPatchDocument<Entry> patchDocument = new();
        patchDocument.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<Entry>(nameof(Entry.LexemeForm), beforeEntry.LexemeForm, afterEntry.LexemeForm));
        patchDocument.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<Entry>(nameof(Entry.CitationForm), beforeEntry.CitationForm, afterEntry.CitationForm));
        patchDocument.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<Entry>(nameof(Entry.Note), beforeEntry.Note, afterEntry.Note));
        patchDocument.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<Entry>(nameof(Entry.LiteralMeaning), beforeEntry.LiteralMeaning, afterEntry.LiteralMeaning));
        if (beforeEntry.MorphType != afterEntry.MorphType)
            patchDocument.Operations.Add(new Operation<Entry>("replace", $"/{nameof(Entry.MorphType)}", null, afterEntry.MorphType));
        if (beforeEntry.HomographNumber != afterEntry.HomographNumber)
            patchDocument.Operations.Add(new Operation<Entry>("replace", $"/{nameof(Entry.HomographNumber)}", null, afterEntry.HomographNumber));
        if (patchDocument.Operations.Count == 0) return null;
        return new UpdateObjectInput<Entry>(patchDocument);
    }

    internal class EntriesDiffApi(IMiniLcmApi api, SyncContext context) : ObjectWithIdCollectionDiffApi<Entry>
    {
        public override async Task<(int, Entry)> AddAndGet(Entry afterEntry)
        {
            // a moved-in descendant still lives under its old parent, so it can't ride along in the create;
            // create the entry without it, then let the entry sync move it in.
            var payload = context.HasMovedInDescendants(afterEntry) ? context.WithoutMovedInDescendants(afterEntry) : afterEntry;
            var created = await api.CreateEntry(payload, CreateEntryOptions.ForSync);
            var changes = 1;
            if (payload != afterEntry) changes += await SyncWithoutComplexFormsAndComponents(payload, afterEntry, api, context);
            // When an earlier sync stopped half way, the entry exists there and can have new links. They would be taken for removed,
            // so only links that both have count as synced. Those of variants have values that can differ
            var variantOf = from existing in created.VariantOf
                            join after in afterEntry.VariantOf on existing.Ends() equals after.Ends()
                            select VariantSync.WithOnlyWhatBothHave(existing, after);
            return (changes, created with { Senses = afterEntry.Senses, Components = [], ComplexForms = [], VariantOf = [.. variantOf], Variants = [] });
        }

        public override Task<int> Remove(Entry entry)
        {
            // defer, so senses can be moved out before being cascade-deleted
            return context.HandleDelete(async () =>
            {
                await api.DeleteEntry(entry.Id, onlyIfStill: null);
                return 1;
            });
        }

        public override Task<int> Replace(Entry before, Entry after)
        {
            return SyncWithoutComplexFormsAndComponents(before, after, api, context);
        }
    }

    private class ComplexFormTypesDiffApi(IMiniLcmApi api, Guid entryId) : ObjectWithIdCollectionDiffApi<ComplexFormType>
    {
        public override async Task<int> Add(ComplexFormType afterComplexFormType)
        {
            await api.AddComplexFormType(entryId, afterComplexFormType.Id);
            return 1;
        }

        public override async Task<int> Remove(ComplexFormType beforeComplexFormType)
        {
            await api.RemoveComplexFormType(entryId, beforeComplexFormType.Id);
            return 1;
        }

        public override Task<int> Replace(ComplexFormType before, ComplexFormType after)
        {
            return Task.FromResult(0);
        }
    }

    private class PublicationsDiffApi(IMiniLcmApi api, Guid entryId) : ObjectWithIdCollectionDiffApi<Publication>
    {
        public override async Task<int> Add(Publication afterPub)
        {
            await api.AddPublication(entryId, afterPub.Id);
            return 1;
        }

        public override async Task<int> Remove(Publication beforePub)
        {
            await api.RemovePublication(entryId, beforePub.Id);
            return 1;
        }

        public override Task<int> Replace(Publication beforePub, Publication afterPub)
        {
            return Task.FromResult(0);
        }
    }

    private class ComplexFormsDiffApi(IMiniLcmApi api) : CollectionDiffApi<ComplexFormComponent, (Guid, Guid, Guid?)>
    {
        public override (Guid, Guid, Guid?) GetId(ComplexFormComponent component)
        {
            return ComponentKey(component);
        }

        public override async Task<int> Add(ComplexFormComponent after)
        {
            await api.SubmitCreateComplexFormComponent(after);
            return 1;
        }

        public override async Task<int> Remove(ComplexFormComponent before)
        {
            await api.DeleteComplexFormComponent(before);
            return 1;
        }

        public override Task<int> Replace(ComplexFormComponent beforeComponent, ComplexFormComponent afterComponent)
        {
            if (beforeComponent.ComplexFormEntryId == afterComponent.ComplexFormEntryId &&
                beforeComponent.ComponentEntryId == afterComponent.ComponentEntryId &&
                beforeComponent.ComponentSenseId == afterComponent.ComponentSenseId)
            {
                return Task.FromResult(0);
            }
            throw new InvalidOperationException($"changing complex form components is not supported, they should just be deleted and recreated");
        }
    }

    private class ComplexFormComponentsDiffApi(IMiniLcmApi api) : IOrderableCollectionDiffApi<ComplexFormComponent, (Guid, Guid, Guid?)>
    {
        public (Guid, Guid, Guid?) GetId(ComplexFormComponent component)
        {
            return ComponentKey(component);
        }

        public async Task<int> Add(ComplexFormComponent after, BetweenPosition<ComplexFormComponent> between)
        {
            await api.SubmitCreateComplexFormComponent(after, between);
            return 1;
        }

        public async Task<int> Move(ComplexFormComponent component, BetweenPosition<ComplexFormComponent> between)
        {
            await api.SubmitMoveComplexFormComponent(component, between);
            return 1;
        }

        public async Task<int> Remove(ComplexFormComponent before)
        {
            await api.DeleteComplexFormComponent(before);
            return 1;
        }

        public Task<int> Replace(ComplexFormComponent beforeComponent, ComplexFormComponent afterComponent)
        {
            if (beforeComponent.ComplexFormEntryId == afterComponent.ComplexFormEntryId &&
                beforeComponent.ComponentEntryId == afterComponent.ComponentEntryId &&
                beforeComponent.ComponentSenseId == afterComponent.ComponentSenseId)
            {
                return Task.FromResult(0);
            }
            throw new InvalidOperationException($"changing complex form components is not supported, they should just be deleted and recreated");
        }
    }

    private class VariantsDiffApi(IMiniLcmApi api) : CollectionDiffApi<Variant, (Guid, Guid)>
    {
        public override (Guid, Guid) GetId(Variant variant) => variant.Ends();

        public override async Task<int> Add(Variant after)
        {
            await api.SubmitCreateVariant(after);
            return 1;
        }

        public override async Task<int> Remove(Variant before)
        {
            await api.DeleteVariant(before);
            return 1;
        }

        public override Task<int> Replace(Variant before, Variant after) => VariantSync.Sync(before, after, api);
    }

    internal class SensesDiffApi(IMiniLcmApi api, Guid entryId, SyncContext context) : IOrderableCollectionDiffApi<Sense, Guid>
    {
        public Guid GetId(Sense sense)
        {
            return sense.Id;
        }

        public async Task<int> Add(Sense sense, BetweenPosition<Sense> between)
        {
            var position = new BetweenPosition(between.Previous?.Id, between.Next?.Id) { MoreToCome = between.MoreToCome };
            // a known id arriving here is a move; its new parent's Add owns it, then a three-way sync applies edits
            if (context.ExistedBefore(sense) is { } before)
            {
                await api.SubmitMoveSense(entryId, sense.Id, position, MoveKind.Reparent);
                return 1 + await SenseSync.Sync(entryId, before, sense, api, context);
            }
            // a genuinely new sense whose payload holds a moved-in example or picture: create it without them, then move them in
            if (context.HasMovedInDescendants(sense))
            {
                var payload = context.WithoutMovedInDescendants(sense);
                await api.SubmitCreateSense(entryId, payload, position);
                return 1 + await SenseSync.Sync(entryId, payload, sense, api, context);
            }
            await api.SubmitCreateSense(entryId, sense, position);
            return 1;
        }

        public async Task<int> Move(Sense sense, BetweenPosition<Sense> between)
        {
            // tolerant: the sense may have been deleted on the side we're applying to, making the reorder moot
            await api.SubmitMoveSense(entryId, sense.Id, new BetweenPosition(between.Previous?.Id, between.Next?.Id) { MoreToCome = between.MoreToCome });
            return 1;
        }

        public Task<int> Remove(Sense sense)
        {
            if (context.StillExists(sense))
            {
                // it was moved. Add will handle it.
                return Task.FromResult(0);
            }

            // defer, so example sentences and pictures can be moved out before being cascade-deleted
            return context.HandleDelete(async () =>
            {
                await api.DeleteSense(entryId, sense.Id);
                return 1;
            });
        }

        public Task<int> Replace(Sense before, Sense after)
        {
            return SenseSync.Sync(entryId, before, after, api, context);
        }
    }
}
