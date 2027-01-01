using MiniLcm.Exceptions;
using MiniLcm.Models;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

namespace MiniLcm.SyncHelpers;

public static class EntrySync
{
    public static async Task<int> SyncFull(Entry[] beforeEntries,
        Entry[] afterEntries,
        IMiniLcmApi api)
    {
        (var changes, beforeEntries) = await RemoveLinksThatAreGone(beforeEntries, afterEntries, api);
        var (entryChanges, addedEntries) = await SyncWithoutComplexFormsAndComponents(beforeEntries, afterEntries, api);
        changes += entryChanges;
        var updatedBeforeEntries = beforeEntries.Where(before => afterEntries.Any(after => after.Id == before.Id));
        changes += await SyncComplexFormsAndComponents([.. updatedBeforeEntries, .. addedEntries], afterEntries, api);
        return changes;
    }

    /// <summary>
    /// Removes the links between entries that both remain but are no longer linked, before anything else is synced.
    /// A sense that moves takes its links along, and while a link that should be gone is still there, the move can
    /// close a circle with it: the link to the sense is then deleted, and stays deleted.
    /// </summary>
    /// <returns>the before entries without the removed links</returns>
    private static async Task<(int Changes, Entry[] BeforeEntries)> RemoveLinksThatAreGone(Entry[] beforeEntries,
        Entry[] afterEntries,
        IMiniLcmApi api)
    {
        var remainingEntries = afterEntries.Select(e => e.Id).ToHashSet();
        var remainingLinks = afterEntries.SelectMany(e => e.Components).Select(LinkKey).ToHashSet();
        var gone = beforeEntries.Where(e => remainingEntries.Contains(e.Id)).SelectMany(e => e.Components)
            .Where(link => remainingEntries.Contains(link.ComponentEntryId) && !remainingLinks.Contains(LinkKey(link)))
            .DistinctBy(LinkKey)
            .ToArray();
        if (gone.Length == 0) return (0, beforeEntries);
        foreach (var link in gone) await api.DeleteComplexFormComponent(await CurrentLink(link, api));

        var goneKeys = gone.Select(LinkKey).ToHashSet();
        return (gone.Length,
        [
            .. beforeEntries.Select(e => e with
            {
                Components = [.. e.Components.Where(link => !goneKeys.Contains(LinkKey(link)))],
                ComplexForms = [.. e.ComplexForms.Where(link => !goneKeys.Contains(LinkKey(link)))],
            })
        ]);
    }

    /// <summary>the link as the api has it now: when its sense was moved there too, it is under the sense's new entry</summary>
    private static async Task<ComplexFormComponent> CurrentLink(ComplexFormComponent link, IMiniLcmApi api)
    {
        var complexForm = link.ComponentSenseId is null ? null : await api.GetEntry(link.ComplexFormEntryId);
        return complexForm?.Components.FirstOrDefault(c => c.ComponentSenseId == link.ComponentSenseId) ?? link;
    }

    /// <summary>a link to a sense follows it to another entry, so the entry doesn't tell such links apart</summary>
    private static (Guid ComplexFormEntryId, Guid ComponentEntryId, Guid? ComponentSenseId) LinkKey(ComplexFormComponent link) =>
        (link.ComplexFormEntryId, link.ComponentSenseId is null ? link.ComponentEntryId : Guid.Empty, link.ComponentSenseId);

    public static async Task<(int Changes, ICollection<Entry> Added)> SyncWithoutComplexFormsAndComponents(Entry[] beforeEntries,
        Entry[] afterEntries,
        IMiniLcmApi api)
    {
        var context = SyncContext.For(beforeEntries, afterEntries);
        var (changes, added) = await DiffCollection.DiffAndGetAdded(beforeEntries, afterEntries, new EntriesDiffApi(api, context));
        changes += await context.FlushDeletes();
        return (changes, added);
    }

    /// <summary>
    /// Syncs only the complex forms and components of the before and after entries.
    /// <exception cref="InvalidOperationException">When the before and after entries do not match.</exception>
    /// </summary>
    public static async Task<int> SyncComplexFormsAndComponents(Entry[] beforeEntries,
        Entry[] afterEntries,
        IMiniLcmApi api)
    {
        // Every removed link goes before any is added: until then a new link can seem to close a loop, and would be dropped for good
        var (changes, remainingEntries) = await RemoveComplexFormsAndComponents(beforeEntries, afterEntries, api);
        return changes + await DiffCollection.Diff(remainingEntries, afterEntries,
            new ObjectWithIdCollectionReplaceDiffApi<Entry>(
                (before, after) => SyncComplexFormsAndComponents(before, after, api, linkedSensesBefore, linkedSenses)));
    }

    private static async Task<(int Changes, Entry[] Remaining)> RemoveComplexFormsAndComponents(Entry[] beforeEntries, Entry[] afterEntries, IMiniLcmApi api)
    {
        var changes = 0;
        var afterLinks = afterEntries.SelectMany(e => e.Components.Concat(e.ComplexForms)).Select(ComponentKey).ToHashSet();
        var remaining = beforeEntries.ToArray();
        for (var i = 0; i < remaining.Length; i++)
        {
            var before = remaining[i];
            if (before.Components.Concat(before.ComplexForms).All(c => afterLinks.Contains(ComponentKey(c)))) continue;
            remaining[i] = before with
            {
                Components = [.. before.Components.Where(c => afterLinks.Contains(ComponentKey(c)))],
                ComplexForms = [.. before.ComplexForms.Where(c => afterLinks.Contains(ComponentKey(c)))],
            };
            changes += await SyncComplexFormsAndComponents(before, remaining[i], api);
        }
        return (changes, remaining);
    }

    // we can't use the ID as there's none defined by Fw so it won't work as a sync key
    private static (Guid, Guid, Guid?) ComponentKey(ComplexFormComponent component) =>
        (component.ComplexFormEntryId, component.ComponentEntryId, component.ComponentSenseId);

    /// <summary>
    /// The viewer's updateEntry path. Re-parenting a translation between this entry's own example sentences
    /// is refused with <see cref="MoveNotSupportedException"/> and nothing is written.
    /// </summary>
    public static async Task<int> SyncFull(Entry beforeEntry, Entry afterEntry, IMiniLcmApi api)
    {
        var context = SyncContext.For(beforeEntry, afterEntry);
        var changes = await SyncWithoutComplexFormsAndComponents(beforeEntry, afterEntry, api, context);
        changes += await context.FlushDeletes();
        changes += await SyncComplexFormsAndComponents([beforeEntry], [afterEntry], api);
        return changes;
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
            return changes + (updateObjectInput is null ? 0 : 1);
        }
        catch (Exception e)
        {
            throw new SyncObjectException($"Failed to sync entry {afterEntry.Id}", e);
        }
    }

    public static Task<int> SyncComplexFormsAndComponents(Entry beforeEntry, Entry afterEntry, IMiniLcmApi api) =>
        SyncComplexFormsAndComponents(beforeEntry, afterEntry, api, LinkedSenses([beforeEntry]), LinkedSenses([afterEntry]));

    /// <summary>which sense each complex form links to, whatever entry the sense is in</summary>
    private static HashSet<(Guid ComplexFormEntryId, Guid SenseId)> LinkedSenses(Entry[] entries) =>
    [
        .. entries.SelectMany(e => e.Components.Concat(e.ComplexForms))
            .Where(link => link.ComponentSenseId.HasValue)
            .Select(link => (link.ComplexFormEntryId, link.ComponentSenseId.GetValueOrDefault()))
    ];

    private static async Task<int> SyncComplexFormsAndComponents(Entry beforeEntry, Entry afterEntry, IMiniLcmApi api,
        HashSet<(Guid ComplexFormEntryId, Guid SenseId)> linkedSensesBefore,
        HashSet<(Guid ComplexFormEntryId, Guid SenseId)> linkedSenses)
    {
        try
        {
            var changes = 0;
            changes += await SyncComplexFormComponents(beforeEntry.Components, afterEntry.Components, api);
            changes += await SyncComplexForms(beforeEntry.ComplexForms, afterEntry.ComplexForms, api, linkedSensesBefore, linkedSenses);
            return changes;
        }
        catch (Exception e)
        {
            throw new SyncObjectException($"Failed to sync complex forms and components of entry {afterEntry.Id}", e);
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

    private static async Task<int> SyncComplexForms(IList<ComplexFormComponent> beforeComponents, IList<ComplexFormComponent> afterComponents, IMiniLcmApi api,
        HashSet<(Guid ComplexFormEntryId, Guid SenseId)> linkedSensesBefore,
        HashSet<(Guid ComplexFormEntryId, Guid SenseId)> linkedSenses)
    {
        return await DiffCollection.Diff(
            beforeComponents,
            afterComponents,
            new ComplexFormsDiffApi(api, linkedSensesBefore, linkedSenses)
        );
    }

    private static async Task<int> SensesSync(Guid entryId,
        IList<Sense> beforeSenses,
        IList<Sense> afterSenses,
        IMiniLcmApi api,
        SyncContext context)
    {
        return await DiffCollection.DiffOrderable(beforeSenses, afterSenses, new SensesDiffApi(api, entryId, context));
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
            if (!context.HasMovedInDescendants(afterEntry))
                return (1, await api.CreateEntry(afterEntry, CreateEntryOptions.WithoutComplexFormsAndComponents));
            var payload = context.WithoutMovedInDescendants(afterEntry);
            var created = await api.CreateEntry(payload, CreateEntryOptions.WithoutComplexFormsAndComponents);
            var changes = 1 + await SyncWithoutComplexFormsAndComponents(payload, afterEntry, api, context);
            return (changes, created with { Senses = afterEntry.Senses });
        }

        public override Task<int> Remove(Entry entry)
        {
            // defer, so senses can be moved out before being cascade-deleted
            return context.HandleDelete(async () =>
            {
                await api.DeleteEntry(entry.Id);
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

    private class ComplexFormsDiffApi(IMiniLcmApi api,
        HashSet<(Guid ComplexFormEntryId, Guid SenseId)> linkedSensesBefore,
        HashSet<(Guid ComplexFormEntryId, Guid SenseId)> linkedSenses) : CollectionDiffApi<ComplexFormComponent, (Guid, Guid, Guid?)>
    {
        public override (Guid, Guid, Guid?) GetId(ComplexFormComponent component)
        {
            return ComponentKey(component);
        }

        public override async Task<int> Add(ComplexFormComponent after)
        {
            // The sense came to this entry and brought the link along, in both apis. Where the link is missing in the
            // other api, someone deleted it there, and adding it would undo that.
            if (after.ComponentSenseId is { } senseId && linkedSensesBefore.Contains((after.ComplexFormEntryId, senseId))) return 0;
            await api.SubmitCreateComplexFormComponent(after);
            return 1;
        }

        public override async Task<int> Remove(ComplexFormComponent before)
        {
            // the sense left this entry and took the link along, in both apis
            if (before.ComponentSenseId is { } senseId && linkedSenses.Contains((before.ComplexFormEntryId, senseId))) return 0;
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
            await api.DeleteComplexFormComponent(await CurrentLink(before, api));
            return 1;
        }

        public Task<int> Replace(ComplexFormComponent beforeComponent, ComplexFormComponent afterComponent)
        {
            if (beforeComponent.ComplexFormEntryId == afterComponent.ComplexFormEntryId &&
                (beforeComponent.ComponentEntryId == afterComponent.ComponentEntryId || beforeComponent.ComponentSenseId is not null) &&
                beforeComponent.ComponentSenseId == afterComponent.ComponentSenseId)
            {
                return Task.FromResult(0);
            }
            throw new InvalidOperationException($"changing complex form components is not supported, they should just be deleted and recreated");
        }
    }

    internal class SensesDiffApi(IMiniLcmApi api, Guid entryId, SyncContext context) : IOrderableCollectionDiffApi<Sense, Guid>
    {
        public Guid GetId(Sense sense)
        {
            return sense.Id;
        }

        public async Task<int> Add(Sense sense, BetweenPosition<Sense> between)
        {
            var position = new BetweenPosition(between.Previous?.Id, between.Next?.Id);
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
            await api.SubmitMoveSense(entryId, sense.Id, new BetweenPosition(between.Previous?.Id, between.Next?.Id));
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
