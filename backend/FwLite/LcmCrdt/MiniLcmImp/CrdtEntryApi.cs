using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Objects;
using LinqToDB.Async;
using LinqToDB.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;

namespace LcmCrdt.MiniLcmImp;

public class CrdtEntryApi(
    MiniLcmRepositoryFactory repoFactory,
    HarmonyChangeWriter harmonyChangeWriter,
    CrdtVariantTypesApi variantTypesApi,
    ILogger<CrdtEntryApi> logger)
{
    // Flush threshold (in accumulated IChange records) for BulkCreateEntries; internal so tests can force multi-batch behavior.
    // Each batch goes through all snapshots once to look for homographs, so small ones make a large import slow.
    internal int BulkCreateBatchSize { get; set; } = 10_000;

    // The entry that someone is editing, as they saw it. Not set for the sync with FieldWorks, which only calls SubmitUpdateEntry
    private readonly AsyncLocal<Entry?> _shown = new();

    public async Task<int> CountEntries(string? query = null, FilterQueryOptions? options = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.CountEntries(query, options);
    }

    public IAsyncEnumerable<Entry> GetEntries(QueryOptions? options = null)
    {
        return SearchEntries(null, options);
    }

    public async IAsyncEnumerable<Entry> SearchEntries(string? query, QueryOptions? options = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await foreach (var entry in repo.GetEntries(query, options))
        {
            yield return entry;
        }
    }

    public async Task<Entry?> GetEntry(Guid id)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetEntry(id);
    }

    /// <inheritdoc cref="MovedIntoDeleted"/>
    public async Task<MovedIntoDeleted> FindMovedIntoDeleted(IEnumerable<Guid> ids, IReadOnlyDictionary<Guid, Guid> leftInFieldWorks)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.FindMovedIntoDeleted(ids, leftInFieldWorks);
    }

    public async Task<Entry[]> GetEntriesByIds(IReadOnlyCollection<Guid> ids)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetEntriesByIds(ids);
    }

    public async Task<Guid[]> GetEntriesChangedWith(Guid entryId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetEntriesChangedWith(entryId);
    }

    public async Task<EntryOutline[]> GetEntryOutlines(int offset, int count)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetEntryOutlines(offset, count);
    }

    public async Task<int> GetEntryIndex(Guid entryId, string? query = null, IndexQueryOptions? options = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetEntryIndex(entryId, query, options);
    }

    public async IAsyncEnumerable<GlossRow> GetGlossRows(string? query = null, GlossRowOptions? options = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        foreach (var row in await repo.GetGlossRows(query, options ?? GlossRowOptions.Default)) yield return row;
    }

    public async Task<GlossRowCount> CountGlossRows(string? query = null, GlossRowOptions? options = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.CountGlossRows(query, options ?? GlossRowOptions.Default);
    }

    public async Task<int> GetGlossRowIndex(Guid entryId, Guid? senseId = null, string? query = null, GlossRowOptions? options = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetGlossRowIndex(entryId, senseId, query, options ?? GlossRowOptions.Default);
    }

    public async Task<EntryLetter[]> GetGlossLetters(string? query = null, GlossRowOptions? options = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetGlossLetters(query, options ?? GlossRowOptions.Default);
    }

    public async Task<EntryLetter[]> GetEntryLetters(string? query = null, IndexQueryOptions? options = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetEntryLetters(query, options);
    }

    public async Task<WordLetters[]> GetWordLetters()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetWordLetters();
    }

    public async Task BulkCreateEntries(IAsyncEnumerable<Entry> entries)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var semanticDomains = await repo.SemanticDomains.ToDictionaryAsync(sd => sd.Id, sd => sd.ToReference());
        //we're using this change list to ensure that we partially commit in case of an error
        //this lets us attempt an import again skipping the entries that were already imported
        var changeList = new List<IChange>(1300);
        // Only an import calls this, so no entry was deleted before
        var customFields = await repo.GetKnownCustomFields();
        var createdEntryIds = await repo.Entries.Select(e => e.Id).ToAsyncEnumerable().ToHashSetAsync();
        // Entries that are there already are from an import that stopped half-way
        var toCreate = await entries.ToArrayAsync();
        var homographs = HomographGroup.WithHomographs([.. toCreate, .. createdEntryIds.Count == 0 ? [] : await repo.Entries.ToArrayAsyncLinqToDB()]);
        int entryCount = 0;
        foreach (var entry in toCreate)
        {
            entryCount++;
            if (HasVariants(entry)) await variantTypesApi.StoreStandardTypesOnFirstUse();
            changeList.AddRange(CreateEntryChanges(entry, semanticDomains, createdEntryIds, homographs, customFields));
            createdEntryIds.Add(entry.Id);
            if (changeList.Count > BulkCreateBatchSize)
            {
                await harmonyChangeWriter.AddChanges(changeList);
                changeList.Clear();
                logger.LogInformation("Added {Count} entries so far", entryCount);
            }
        }
        if (changeList.Count > 0)
        {
            await harmonyChangeWriter.AddChanges(changeList);
            changeList.Clear();
        }

        logger.LogInformation("Added {Count} entries", entryCount);
    }

    /// <summary>
    /// An import takes FieldWorks' numbers as they are. A 0 leaves it to the replay, which is right for an entry without homographs.
    /// For any other it is wrong in FieldWorks: then the entry is created with a number, so that the replay does nothing, and gets its 0 afterwards.
    /// </summary>
    private static IEnumerable<IChange> CreateWithImportedNumber(Entry entry, IReadOnlySet<Guid> homographs) =>
        entry.HomographNumber > 0 || !homographs.Contains(entry.Id)
            ? [new CreateEntryChange(entry)]
            : [new CreateEntryChange(entry) { HomographNumber = 1 }, .. SetHomographNumber(entry.Id, 0)];

    private static IEnumerable<IChange> SetHomographNumber(Guid entryId, int number) =>
        new JsonPatchDocument<Entry>().Replace(e => e.HomographNumber, number).ToChanges(entryId);

    private static bool HasVariants(Entry entry) => entry.VariantOf.Count > 0 || entry.Variants.Count > 0;

    private IEnumerable<IChange> CreateEntryChanges(Entry entry,
        Dictionary<Guid, SemanticDomain> semanticDomains,
        HashSet<Guid> createdEntryIds,
        HashSet<Guid> homographs,
        KnownCustomFields customFields)
    {
        foreach (var change in CreateWithImportedNumber(entry, homographs)) yield return change;
        foreach (var change in CrdtCustomFieldApi.NewObjectChanges(entry.Id, entry, customFields)) yield return change;

        var componentOrder = 1;
        foreach (var component in entry.Components)
        {
            //only add components if the component entry was created already, otherwise it will be added when the component entry is created
            if (!createdEntryIds.Contains(component.ComponentEntryId)) continue;
            if (component.Order == 0) component.Order = componentOrder++;
            yield return new AddEntryComponentChange(component);
        }
        foreach (var complexForm in entry.ComplexForms)
        {
            //only add complex forms if the complex form entry was created already, otherwise it will be added when the complex form entry is created
            if (!createdEntryIds.Contains(complexForm.ComplexFormEntryId)) continue;
            yield return new AddEntryComponentChange(complexForm);
        }
        foreach (var addComplexFormTypeChange in entry.ComplexFormTypes.Select(c => new AddComplexFormTypeChange(entry.Id, c)))
        {
            yield return addComplexFormTypeChange;
        }
        foreach (var addPublicationChange in entry.PublishIn.Select(c => new AddPublicationChange(entry.Id, c)))
        {
            yield return addPublicationChange;
        }
        var senseOrder = 1;
        foreach (var sense in entry.Senses)
        {
            sense.SemanticDomains = sense.SemanticDomains
                .Select(sd => semanticDomains.TryGetValue(sd.Id, out var selectedSd) ? selectedSd : null)
                .OfType<SemanticDomain>()
                .ToList();
            sense.Order = senseOrder++;
            foreach (var change in CrdtSenseApi.NewSenseChanges(entry.Id, sense, customFields))
            {
                yield return change;
            }
        }
        //after the senses, because a variant can link to one. As for components, the entry that is created last adds the link
        foreach (var variant in entry.VariantOf.Where(v => createdEntryIds.Contains(v.MainEntryId))
                     .Concat(entry.Variants.Where(v => createdEntryIds.Contains(v.VariantEntryId))))
        {
            yield return new AddVariantChange(variant);
        }
    }

    public async Task<Entry> CreateEntry(Entry entry, CreateEntryOptions? options = null)
    {
        options ??= CreateEntryOptions.WithMainPublication;
        await using var repo = await repoFactory.CreateRepoAsync();
        if (!options.AllowExistingIds) await repo.ThrowIfInUse(CreatedIds.Of(entry));

        if (options.AutoAddMainPublication)
        {
            var mainPublication = await repo.GetMainPublication();
            if (mainPublication is not null && entry.PublishIn.All(pub => pub.Id != mainPublication.Id))
            {
                entry.PublishIn.Add(mainPublication);
            }
        }
        if (options.IncludeComplexFormsAndComponents && HasVariants(entry)) await variantTypesApi.StoreStandardTypesOnFirstUse();
        var customFields = await repo.GetKnownCustomFields([entry, .. entry.Senses, .. entry.Senses.SelectMany(s => s.ExampleSentences)]);
        await harmonyChangeWriter.AddChanges((IEnumerable<IChange>)[
            new CreateEntryChange(entry) { HomographNumber = 0 },
            ..CrdtCustomFieldApi.NewObjectChanges(entry.Id, entry, customFields),
            // The sync has FieldWorks' number. 0 leaves it to the replay
            ..entry.HomographNumber > 0 ? SetHomographNumber(entry.Id, entry.HomographNumber) : [],
            ..await entry.Senses.ToAsyncEnumerable()
                .SelectMany((s, i) =>
                {
                    s.Order = i + 1;
                    return CrdtSenseApi.CreateSenseChanges(entry.Id, s, repo.SemanticDomains, customFields);
                })
                .ToArrayAsync(),
            ..await ToPublications(entry.PublishIn).ToArrayAsync(),
            ..options.IncludeComplexFormsAndComponents ?
                await ToComplexFormComponents(entry.Components).ToArrayAsync() :
                Enumerable.Empty<AddEntryComponentChange>(),
            ..options.IncludeComplexFormsAndComponents ?
                await ToComplexFormComponents(entry.ComplexForms).ToArrayAsync() :
                Enumerable.Empty<AddEntryComponentChange>(),
            ..await ToComplexFormTypes(entry.ComplexFormTypes).ToArrayAsync(),
            ..options.IncludeComplexFormsAndComponents ? ToVariants() : []
        ]);
        if (options.OnHomographRenumbered is { } onRenumbered)
        {
            foreach (var id in await repo.GetEntriesChangedWith(entry.Id)) onRenumbered(id);
        }
        return await repo.GetEntry(entry.Id) ?? throw NotFoundException.ForType<Entry>(entry.Id);

        async IAsyncEnumerable<AddEntryComponentChange> ToComplexFormComponents(IList<ComplexFormComponent> complexFormComponents)
        {
            var currOrder = 1;
            foreach (var complexFormComponent in complexFormComponents)
            {
                if (complexFormComponent.ComponentEntryId == default) complexFormComponent.ComponentEntryId = entry.Id;
                if (complexFormComponent.ComplexFormEntryId == default) complexFormComponent.ComplexFormEntryId = entry.Id;
                if (complexFormComponent.ComponentEntryId == complexFormComponent.ComplexFormEntryId)
                {
                    throw new InvalidOperationException($"Complex form component {complexFormComponent} has the same component id as its complex form");
                }
                if (entry.Senses.All(s => s.Id != complexFormComponent.ComponentSenseId))
                    await repo.EnsureComponentSenseIsKnown(complexFormComponent);
                //these tests break under sync when the entry was deleted in a CRDT but that's not yet been synced to FW
                //todo enable these tests when the api is not syncing but being called normally
                // if (complexFormComponent.ComponentEntryId != entry.Id &&
                //     await IsEntryDeleted(complexFormComponent.ComponentEntryId))
                // {
                //     throw new InvalidOperationException($"Complex form component {complexFormComponent} references deleted entry {complexFormComponent.ComponentEntryId} as its component");
                // }
                // if (complexFormComponent.ComplexFormEntryId != entry.Id &&
                //     await IsEntryDeleted(complexFormComponent.ComplexFormEntryId))
                // {
                //     throw new InvalidOperationException($"Complex form component {complexFormComponent} references deleted entry {complexFormComponent.ComplexFormEntryId} as its complex form");
                // }

                // if (complexFormComponent.ComponentSenseId != null &&
                //     !await Senses.AnyAsyncEF(s => s.Id == complexFormComponent.ComponentSenseId.Value))
                // {
                //     throw new InvalidOperationException($"Complex form component {complexFormComponent} references deleted sense {complexFormComponent.ComponentSenseId} as its component");
                // }
                if (complexFormComponent.ComplexFormEntryId == entry.Id)
                {
                    // the entry is the complex-form and picks what order its components are in
                    complexFormComponent.Order = currOrder++;
                    yield return new AddEntryComponentChange(complexFormComponent);
                }
                else
                {
                    // the entry is a component, so we let its complex-form pick the order
                    yield return await repo.CreateComplexFormComponentChange(complexFormComponent);
                }
            }
        }

        IEnumerable<AddVariantChange> ToVariants() => entry.VariantOf.Concat(entry.Variants)
            .Select(v => new AddVariantChange(v with
            {
                Id = Guid.NewGuid(),
                VariantEntryId = v.VariantEntryId == default ? entry.Id : v.VariantEntryId,
                MainEntryId = v.MainEntryId == default ? entry.Id : v.MainEntryId
            }));

        async IAsyncEnumerable<AddComplexFormTypeChange> ToComplexFormTypes(IList<ComplexFormType> complexFormTypes)
        {
            foreach (var complexFormType in complexFormTypes)
            {
                if (complexFormType.Id == default)
                {
                    throw new InvalidOperationException("Complex form type must have an id");
                }

                if (!await repo.ComplexFormTypes.AnyAsyncEF(t => t.Id == complexFormType.Id))
                {
                    throw new InvalidOperationException($"Complex form type {complexFormType} does not exist");
                }
                yield return new AddComplexFormTypeChange(entry.Id, complexFormType);
            }
        }

        async IAsyncEnumerable<AddPublicationChange> ToPublications(IList<Publication> publications)
        {
            foreach (var publication in publications)
            {
                if (publication.Id == default)
                {
                    throw new InvalidOperationException("Publication must have an id");
                }

                if (!await repo.Publications.AnyAsyncEF(t => t.Id == publication.Id))
                {
                    throw new InvalidOperationException($"Publication {publication} does not exist");
                }
                yield return new AddPublicationChange(entry.Id, publication);
            }
        }
    }

    private async ValueTask<bool> IsEntryDeleted(Guid id)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return !await repo.Entries.AnyAsyncEF(e => e.Id == id);
    }

    public async Task SubmitUpdateEntry(Guid id, UpdateObjectInput<Entry> update)
    {
        var changes = update.Patch.ToChanges(id);
        if (_shown.Value is { } shown && LexemeFormEdit.IsIn(update.Patch))
        {
            await using var repo = await repoFactory.CreateRepoAsync();
            var edit = new LexemeFormEdit(await repo.GetNewestFieldWorksCommitId(),
                new() { [id] = new(shown.LexemeForm, shown.MorphType) });
            await harmonyChangeWriter.AddCommit(changes, edit.AddTo);
        }
        else
        {
            await harmonyChangeWriter.AddChanges(changes);
        }
    }

    public async Task<Guid?> GetNewestCommitId()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetNewestCommitId();
    }

    public async Task<Dictionary<Guid, Commit>> GetCommits(IEnumerable<Guid> ids)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetCommits(ids);
    }

    public async Task<ILookup<Guid, (Commit Commit, IChange Change)>> GetEntryChanges(IReadOnlyCollection<Guid> entryIds, IEnumerable<ChangeEntity<IChange>> mergesInto)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetEntryChanges(entryIds, mergesInto);
    }

    public async Task<Entry> UpdateEntry(Guid id,
        UpdateObjectInput<Entry> update)
    {
        _shown.Value = await GetEntry(id);
        await SubmitUpdateEntry(id, update);
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetEntry(id) ?? throw NotFoundException.ForType<Entry>(id);
    }

    public async Task<Entry> UpdateEntry(Entry before, Entry after, IMiniLcmApi api, Entry? onlyIfStill)
    {
        _shown.Value = before;
        return await harmonyChangeWriter.SaveTogether(async () =>
        {
            if (onlyIfStill is not null)
            {
                await using var repo = await repoFactory.CreateRepoAsync();
                var current = await repo.GetEntry(after.Id) ?? throw NotFoundException.ForType<Entry>(after.Id);
                current = await ReplacedValues.WithWhatMoved(before, current, repo.GetSense, repo.GetExampleSentence);
                ReplacedValues.ThrowIfAny(before, after, onlyIfStill, current, await ReplacedValues.SingleTexts(api.GetCustomFieldDefinitions()));
            }
            // With another headword it is numbered anew. A number written beside that would be taken as it is, and the others left with a gap
            if (!HomographGroup.HasSameForms(before, after)) before = before with { HomographNumber = after.HomographNumber };
            await EntrySync.SyncFull(before, after, api);
            // throws when the entry is deleted by now, and then nothing may be saved
            return await GetEntry(after.Id) ?? throw NotFoundException.ForType<Entry>(after.Id);
        });
    }
}
