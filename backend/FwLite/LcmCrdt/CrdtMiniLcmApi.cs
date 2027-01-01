using LcmCrdt.Changes;
using LcmCrdt.Harmony;
using LcmCrdt.MiniLcmImp;
using LcmCrdt.Merging;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using MiniLcm.Media;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt;

public partial class CrdtMiniLcmApi(
    CurrentProjectService projectService,
    CrdtWritingSystemApi writingSystemApi,
    CrdtSemanticDomainsApi semanticDomainsApi,
    CrdtPublicationApi publicationApi,
    CrdtComplexFormComponentApi complexFormComponentApi,
    CrdtMorphTypeApi morphTypeApi,
    CrdtPartsOfSpeechApi partsOfSpeechApi,
    CrdtComplexFormTypesApi complexFormTypesApi,
    CrdtVariantTypesApi variantTypesApi,
    CrdtVariantApi variantApi,
    CrdtEntryApi entryApi,
    CrdtMergeApi mergeApi,
    CrdtSenseApi senseApi,
    CrdtExampleSentenceApi exampleSentenceApi,
    CrdtPictureApi pictureApi,
    CrdtMediaApi mediaApi,
    CrdtCustomViewApi customViewApi,
    CrdtCommentApi commentApi,
    CrdtPluginApi pluginApi,
    CrdtCustomFieldApi customFieldApi,
    CrdtReversalEntryApi reversalEntryApi,
    CrdtReviewApi reviewApi,
    DataModel dataModel,
    IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    HarmonyChangeWriter changeWriter) : IMiniLcmApi
{
    public ProjectData ProjectData => projectService.ProjectData;
    public CrdtProject Project => projectService.Project;
    /// <summary>What the sync with FieldWorks needs to know and write about merges</summary>
    public CrdtMergeApi Merges => mergeApi;
    public FieldWorksMergeStore MergesOfFieldWorks => new(dataModel, dbContextFactory);
    /// <inheritdoc cref="DataModel.FindSkippedChange"/>
    public Task<SkippedChange?> FindSkippedChange() => dataModel.FindSkippedChange();
    /// <inheritdoc cref="EntryRestoreService.RestoreEverybodysLateParts"/>
    public Task<Guid[]> RestoreEverybodysLateParts() => new EntryRestoreService(dataModel, dbContextFactory, this, changeWriter).RestoreEverybodysLateParts();

    #region WritingSystemApi
    public Task<WritingSystems> GetWritingSystems()
    {
        return writingSystemApi.GetWritingSystems();
    }

    public Task<WritingSystem> CreateWritingSystem(WritingSystem writingSystem,
        BetweenPosition<WritingSystemId?>? between = null)
    {
        return writingSystemApi.CreateWritingSystem(writingSystem, between);
    }

    public Task<WritingSystem> UpdateWritingSystem(WritingSystemId id,
        WritingSystemType type,
        UpdateObjectInput<WritingSystem> update)
    {
        return writingSystemApi.UpdateWritingSystem(id, type, update);
    }

    public Task<WritingSystem> UpdateWritingSystem(WritingSystem before,
        WritingSystem after,
        IMiniLcmApi? api = null)
    {
        return writingSystemApi.UpdateWritingSystem(before, after, api ?? this);
    }

    public Task MoveWritingSystem(WritingSystemId id, WritingSystemType type, BetweenPosition<WritingSystemId?> between)
    {
        return writingSystemApi.MoveWritingSystem(id, type, between);
    }

    public Task<WritingSystem?> GetWritingSystem(WritingSystemId id, WritingSystemType type)
    {
        return writingSystemApi.GetWritingSystem(id, type);
    }
    #endregion

    #region PartsOfSpeechApi
    public IAsyncEnumerable<PartOfSpeech> GetPartsOfSpeech()
    {
        return partsOfSpeechApi.GetPartsOfSpeech();
    }

    public async Task<PartOfSpeech?> GetPartOfSpeech(Guid id)
    {
        return await partsOfSpeechApi.GetPartOfSpeech(id);
    }

    public async Task<PartOfSpeech> CreatePartOfSpeech(PartOfSpeech partOfSpeech)
    {
        return await partsOfSpeechApi.CreatePartOfSpeech(partOfSpeech);
    }

    public async Task SubmitUpdatePartOfSpeech(Guid id, UpdateObjectInput<PartOfSpeech> update)
    {
        await partsOfSpeechApi.SubmitUpdatePartOfSpeech(id, update);
    }

    public async Task<PartOfSpeech> UpdatePartOfSpeech(Guid id, UpdateObjectInput<PartOfSpeech> update)
    {
        return await partsOfSpeechApi.UpdatePartOfSpeech(id, update);
    }

    public async Task<PartOfSpeech> UpdatePartOfSpeech(PartOfSpeech before, PartOfSpeech after, IMiniLcmApi? api)
    {
        return await partsOfSpeechApi.UpdatePartOfSpeech(before, after, api ?? this);
    }

    public async Task DeletePartOfSpeech(Guid id)
    {
        await partsOfSpeechApi.DeletePartOfSpeech(id);
    }

    public async Task SetSensePartOfSpeech(Guid senseId, Guid? partOfSpeechId)
    {
        await partsOfSpeechApi.SetSensePartOfSpeech(senseId, partOfSpeechId);
    }
    #endregion

    #region PublicationApi
    public IAsyncEnumerable<Publication> GetPublications()
    {
        return publicationApi.GetPublications();
    }

    public async Task<Publication?> GetPublication(Guid id)
    {
        return await publicationApi.GetPublication(id);
    }

    public async Task<Publication> CreatePublication(Publication pub)
    {
        return await publicationApi.CreatePublication(pub);
    }

    public async Task SubmitUpdatePublication(Guid id, UpdateObjectInput<Publication> update)
    {
        await publicationApi.SubmitUpdatePublication(id, update);
    }

    public async Task<Publication> UpdatePublication(Guid id, UpdateObjectInput<Publication> update)
    {
        return await publicationApi.UpdatePublication(id, update);
    }

    public async Task<Publication> UpdatePublication(Publication before, Publication after, IMiniLcmApi? api = null)
    {
        return await publicationApi.UpdatePublication(before, after, api ?? this);
    }

    public async Task DeletePublication(Guid id)
    {
        await publicationApi.DeletePublication(id);
    }

    public async Task AddPublication(Guid entryId, Guid publicationId)
    {
        await publicationApi.AddPublication(entryId, publicationId);
    }

    public async Task RemovePublication(Guid entryId, Guid publicationId)
    {
        await publicationApi.RemovePublication(entryId, publicationId);
    }
    #endregion

    #region SemanticDomainApi
    public IAsyncEnumerable<SemanticDomain> GetSemanticDomains()
    {
        return semanticDomainsApi.GetSemanticDomains();
    }

    public async Task<SemanticDomain?> GetSemanticDomain(Guid id)
    {
        return await semanticDomainsApi.GetSemanticDomain(id);
    }

    public async Task<SemanticDomain> CreateSemanticDomain(SemanticDomain semanticDomain)
    {
        return await semanticDomainsApi.CreateSemanticDomain(semanticDomain);
    }

    public async Task SubmitUpdateSemanticDomain(Guid id, UpdateObjectInput<SemanticDomain> update)
    {
        await semanticDomainsApi.SubmitUpdateSemanticDomain(id, update);
    }

    public async Task<SemanticDomain> UpdateSemanticDomain(Guid id, UpdateObjectInput<SemanticDomain> update)
    {
        return await semanticDomainsApi.UpdateSemanticDomain(id, update);
    }

    public async Task<SemanticDomain> UpdateSemanticDomain(SemanticDomain before, SemanticDomain after, IMiniLcmApi? api = null)
    {
        return await semanticDomainsApi.UpdateSemanticDomain(before, after, api ?? this);
    }

    public async Task DeleteSemanticDomain(Guid id)
    {
        await semanticDomainsApi.DeleteSemanticDomain(id);
    }

    public async Task BulkImportSemanticDomains(IAsyncEnumerable<SemanticDomain> semanticDomains)
    {
        await semanticDomainsApi.BulkImportSemanticDomains(semanticDomains);
    }

    public async Task AddSemanticDomainToSense(Guid senseId, SemanticDomain semanticDomain)
    {
        await semanticDomainsApi.AddSemanticDomainToSense(senseId, semanticDomain);
    }

    public async Task RemoveSemanticDomainFromSense(Guid senseId, Guid semanticDomainId)
    {
        await semanticDomainsApi.RemoveSemanticDomainFromSense(senseId, semanticDomainId);
    }
    #endregion

    #region ComplexFormTypeApi
    public IAsyncEnumerable<ComplexFormType> GetComplexFormTypes()
    {
        return complexFormTypesApi.GetComplexFormTypes();
    }

    public async Task<ComplexFormType?> GetComplexFormType(Guid id)
    {
        return await complexFormTypesApi.GetComplexFormType(id);
    }

    public async Task<ComplexFormType> CreateComplexFormType(ComplexFormType complexFormType)
    {
        return await complexFormTypesApi.CreateComplexFormType(complexFormType);
    }

    public async Task SubmitUpdateComplexFormType(Guid id, UpdateObjectInput<ComplexFormType> update)
    {
        await complexFormTypesApi.SubmitUpdateComplexFormType(id, update);
    }

    public async Task<ComplexFormType> UpdateComplexFormType(Guid id, UpdateObjectInput<ComplexFormType> update)
    {
        return await complexFormTypesApi.UpdateComplexFormType(id, update);
    }

    public async Task<ComplexFormType> UpdateComplexFormType(ComplexFormType before, ComplexFormType after, IMiniLcmApi? api = null)
    {
        return await complexFormTypesApi.UpdateComplexFormType(before, after, api ?? this);
    }

    public async Task DeleteComplexFormType(Guid id)
    {
        await complexFormTypesApi.DeleteComplexFormType(id);
    }

    public async Task AddComplexFormType(Guid entryId, Guid complexFormTypeId)
    {
        await complexFormTypesApi.AddComplexFormType(entryId, complexFormTypeId);
    }

    public async Task RemoveComplexFormType(Guid entryId, Guid complexFormTypeId)
    {
        await complexFormTypesApi.RemoveComplexFormType(entryId, complexFormTypeId);
    }
    #endregion

    #region ComplexFormComponentApi
    public async Task SubmitCreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? between = null)
    {
        await complexFormComponentApi.SubmitCreateComplexFormComponent(complexFormComponent, between);
    }

    public async Task<ComplexFormComponent> CreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? between = null)
    {
        return await complexFormComponentApi.CreateComplexFormComponent(complexFormComponent, between);
    }

    public async Task MoveComplexFormComponent(ComplexFormComponent component, BetweenPosition<ComplexFormComponent> between)
    {
        await complexFormComponentApi.MoveComplexFormComponent(component, between);
    }

    public async Task SubmitMoveComplexFormComponent(ComplexFormComponent component, BetweenPosition<ComplexFormComponent> between)
    {
        await complexFormComponentApi.SubmitMoveComplexFormComponent(component, between);
    }

    public async Task DeleteComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        await complexFormComponentApi.DeleteComplexFormComponent(complexFormComponent);
    }
    #endregion

    #region VariantApi
    public IAsyncEnumerable<VariantType> GetVariantTypes()
    {
        return variantTypesApi.GetVariantTypes();
    }

    public async Task<VariantType?> GetVariantType(Guid id)
    {
        return await variantTypesApi.GetVariantType(id);
    }

    public async Task<VariantType> CreateVariantType(VariantType variantType)
    {
        return await variantTypesApi.CreateVariantType(variantType);
    }

    public async Task SubmitUpdateVariantType(Guid id, UpdateObjectInput<VariantType> update)
    {
        await variantTypesApi.SubmitUpdateVariantType(id, update);
    }

    public async Task<VariantType> UpdateVariantType(Guid id, UpdateObjectInput<VariantType> update)
    {
        return await variantTypesApi.UpdateVariantType(id, update);
    }

    public async Task<VariantType> UpdateVariantType(VariantType before, VariantType after, IMiniLcmApi? api = null)
    {
        return await variantTypesApi.UpdateVariantType(before, after, api ?? this);
    }

    public async Task DeleteVariantType(Guid id)
    {
        await variantTypesApi.DeleteVariantType(id);
    }

    public async Task<Variant> CreateVariant(Variant variant)
    {
        return await variantApi.CreateVariant(variant);
    }

    public async Task SubmitCreateVariant(Variant variant)
    {
        await variantApi.SubmitCreateVariant(variant, this);
    }

    public async Task<Variant> UpdateVariant(Variant before, Variant after, IMiniLcmApi? api = null)
    {
        return await variantApi.UpdateVariant(before, after, api ?? this);
    }

    public async Task SubmitUpdateVariant(Variant variant, UpdateObjectInput<Variant> update)
    {
        await variantApi.SubmitUpdateVariant(variant, update);
    }

    public async Task DeleteVariant(Variant variant)
    {
        await variantApi.DeleteVariant(variant);
    }

    public async Task AddVariantType(Variant variant, Guid variantTypeId)
    {
        await variantApi.AddVariantType(variant, variantTypeId);
    }

    public async Task RemoveVariantType(Variant variant, Guid variantTypeId)
    {
        await variantApi.RemoveVariantType(variant, variantTypeId);
    }
    #endregion

    #region MorphTypeApi
    public IAsyncEnumerable<MorphType> GetMorphTypes()
    {
        return morphTypeApi.GetMorphTypes();
    }

    public async Task<Dictionary<MorphTypeKind, int>> CountEntriesByMorphType()
    {
        return await morphTypeApi.CountEntriesByMorphType();
    }

    public async Task<MorphType?> GetMorphType(Guid id)
    {
        return await morphTypeApi.GetMorphType(id);
    }

    public async Task<MorphType?> GetMorphType(MorphTypeKind kind)
    {
        return await morphTypeApi.GetMorphType(kind);
    }

    public async Task<MorphType> CreateMorphType(MorphType morphType)
    {
        return await morphTypeApi.CreateMorphType(morphType);
    }

    public async Task<MorphType> UpdateMorphType(Guid id, UpdateObjectInput<MorphType> update)
    {
        return await morphTypeApi.UpdateMorphType(id, update);
    }

    public async Task<MorphType> UpdateMorphType(MorphType before, MorphType after, IMiniLcmApi? api = null)
    {
        return await morphTypeApi.UpdateMorphType(before, after, api ?? this);
    }
    #endregion

    #region EntryApi
    public async Task<int> CountEntries(string? query = null, FilterQueryOptions? options = null)
    {
        return await entryApi.CountEntries(query, options);
    }

    public IAsyncEnumerable<Entry> GetEntries(QueryOptions? options = null)
    {
        return entryApi.GetEntries(options);
    }

    public IAsyncEnumerable<Entry> SearchEntries(string? query, QueryOptions? options = null)
    {
        return entryApi.SearchEntries(query, options);
    }

    public async Task<Entry?> GetEntry(Guid id)
    {
        return await entryApi.GetEntry(id);
    }

    /// <inheritdoc cref="Data.MovedIntoDeleted"/>
    public Task<Data.MovedIntoDeleted> FindMovedIntoDeleted(IEnumerable<Guid> ids, IReadOnlyDictionary<Guid, Guid> leftInFieldWorks)
    {
        return entryApi.FindMovedIntoDeleted(ids, leftInFieldWorks);
    }

    public async Task<Entry[]> GetEntriesByIds(IReadOnlyCollection<Guid> ids)
    {
        return await entryApi.GetEntriesByIds(ids);
    }

    public async Task<Guid[]> GetEntriesChangedWith(Guid entryId)
    {
        return await entryApi.GetEntriesChangedWith(entryId);
    }

    public async Task<EntryOutline[]> GetEntryOutlines(int offset, int count)
    {
        return await entryApi.GetEntryOutlines(offset, count);
    }

    public async Task<int> GetEntryIndex(Guid entryId, string? query = null, IndexQueryOptions? options = null)
    {
        return await entryApi.GetEntryIndex(entryId, query, options);
    }

    public IAsyncEnumerable<GlossRow> GetGlossRows(string? query = null, GlossRowOptions? options = null)
    {
        return entryApi.GetGlossRows(query, options);
    }

    public async Task<GlossRowCount> CountGlossRows(string? query = null, GlossRowOptions? options = null)
    {
        return await entryApi.CountGlossRows(query, options);
    }

    public async Task<int> GetGlossRowIndex(Guid entryId, Guid? senseId = null, string? query = null, GlossRowOptions? options = null)
    {
        return await entryApi.GetGlossRowIndex(entryId, senseId, query, options);
    }

    public async Task<EntryLetter[]> GetGlossLetters(string? query = null, GlossRowOptions? options = null)
    {
        return await entryApi.GetGlossLetters(query, options);
    }

    public async Task<EntryLetter[]> GetEntryLetters(string? query = null, IndexQueryOptions? options = null)
    {
        return await entryApi.GetEntryLetters(query, options);
    }

    public async Task<WordLetters[]> GetWordLetters()
    {
        return await entryApi.GetWordLetters();
    }

    public async Task BulkCreateEntries(IAsyncEnumerable<Entry> entries)
    {
        await entryApi.BulkCreateEntries(entries);
    }

    public async Task<Entry> CreateEntry(Entry entry, CreateEntryOptions? options = null)
    {
        return await entryApi.CreateEntry(entry, options);
    }

    /// <inheritdoc cref="LcmCrdt.Data.MiniLcmRepository.GetNewestCommitId"/>
    public Task<Guid?> GetNewestCommitId() => entryApi.GetNewestCommitId();

    /// <inheritdoc cref="LcmCrdt.Data.MiniLcmRepository.GetCommits"/>
    public Task<Dictionary<Guid, Commit>> GetCommits(IEnumerable<Guid> ids) => entryApi.GetCommits(ids);

    /// <summary>All changes of the entries themselves, without their senses, in the order in which they apply. Also merges of others into them, and their undos: the entry of such a change is the other one</summary>
    public async Task<ILookup<Guid, (Commit Commit, IChange Change)>> GetEntryChanges(IReadOnlyCollection<Guid> entryIds) =>
        await entryApi.GetEntryChanges(entryIds, await mergeApi.GetAppliedMergesInto(entryIds));

    public async Task SubmitUpdateEntry(Guid id, UpdateObjectInput<Entry> update)
    {
        await entryApi.SubmitUpdateEntry(id, update);
    }

    public async Task<Entry> UpdateEntry(Guid id,
        UpdateObjectInput<Entry> update)
    {
        return await entryApi.UpdateEntry(id, update);
    }

    public async Task<Entry> UpdateEntry(Entry before, Entry after, IMiniLcmApi? api, Entry? onlyIfStill)
    {
        return await entryApi.UpdateEntry(before, after, api ?? this, onlyIfStill);
    }

    public async Task DeleteEntry(Guid id, Entry? onlyIfStill)
    {
        await mergeApi.DeleteEntry(id, onlyIfStill);
    }

    public async Task<Entry> MergeEntries(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses = null, bool customTextsChosen = false)
    {
        return await mergeApi.MergeEntries(source, target, result, combinedSenses, customTextsChosen);
    }

    public async Task<Entry[]> UndoMergeEntries(Guid mergedEntryId)
    {
        return await mergeApi.UndoMergeEntries(mergedEntryId);
    }
    #endregion

    #region SenseApi
    public async Task<Sense?> GetSense(Guid senseId)
    {
        return await senseApi.GetSense(senseId);
    }

    public async Task<Sense?> GetSense(Guid entryId, Guid senseId)
    {
        return await senseApi.GetSense(entryId, senseId);
    }

    public async Task SubmitCreateSense(Guid entryId, Sense sense, BetweenPosition? between = null)
    {
        await senseApi.SubmitCreateSense(entryId, sense, between);
    }

    public async Task<Sense> CreateSense(Guid entryId, Sense sense, BetweenPosition? between = null)
    {
        return await senseApi.CreateSense(entryId, sense, between);
    }

    public async Task SubmitUpdateSense(Guid entryId, Guid senseId, UpdateObjectInput<Sense> update)
    {
        await senseApi.SubmitUpdateSense(entryId, senseId, update);
    }

    public async Task<Sense> UpdateSense(Guid entryId,
        Guid senseId,
        UpdateObjectInput<Sense> update)
    {
        return await senseApi.UpdateSense(entryId, senseId, update);
    }

    public async Task<Sense> UpdateSense(Guid entryId, Sense before, Sense after, IMiniLcmApi? api = null)
    {
        return await senseApi.UpdateSense(entryId, before, after, api ?? this);
    }

    public async Task MoveSense(Guid entryId, Guid senseId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        await senseApi.MoveSense(entryId, senseId, between, kind);
    }

    public async Task SubmitMoveSense(Guid entryId, Guid senseId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        await senseApi.SubmitMoveSense(entryId, senseId, position, kind);
    }

    /// <inheritdoc cref="CrdtSenseApi.CopySenseParents"/>
    public async Task<IReadOnlyList<SetSenseParentChange>> CopySenseParents(IReadOnlyDictionary<Guid, Guid> parents)
    {
        return await senseApi.CopySenseParents(parents);
    }

    public async Task DeleteSense(Guid entryId, Guid senseId)
    {
        await mergeApi.Delete<Sense>(senseId);
    }
    #endregion

    #region ExampleSentenceApi
    public async Task SubmitCreateExampleSentence(Guid entryId,
        Guid senseId,
        ExampleSentence exampleSentence,
        BetweenPosition? between = null)
    {
        await exampleSentenceApi.SubmitCreateExampleSentence(entryId, senseId, exampleSentence, between);
    }

    public async Task<ExampleSentence> CreateExampleSentence(Guid entryId,
        Guid senseId,
        ExampleSentence exampleSentence,
        BetweenPosition? between = null)
    {
        return await exampleSentenceApi.CreateExampleSentence(entryId, senseId, exampleSentence, between);
    }

    public async Task<ExampleSentence?> GetExampleSentence(Guid id)
    {
        return await exampleSentenceApi.GetExampleSentence(id);
    }

    public async Task<ExampleSentence?> GetExampleSentence(Guid entryId, Guid senseId, Guid id)
    {
        return await exampleSentenceApi.GetExampleSentence(entryId, senseId, id);
    }

    public async Task SubmitUpdateExampleSentence(Guid entryId,
        Guid senseId,
        Guid exampleSentenceId,
        UpdateObjectInput<ExampleSentence> update)
    {
        await exampleSentenceApi.SubmitUpdateExampleSentence(entryId, senseId, exampleSentenceId, update);
    }

    public async Task<ExampleSentence> UpdateExampleSentence(Guid entryId,
        Guid senseId,
        Guid exampleSentenceId,
        UpdateObjectInput<ExampleSentence> update)
    {
        return await exampleSentenceApi.UpdateExampleSentence(entryId, senseId, exampleSentenceId, update);
    }

    public async Task<ExampleSentence> UpdateExampleSentence(Guid entryId,
        Guid senseId,
        ExampleSentence before,
        ExampleSentence after,
        IMiniLcmApi? api = null)
    {
        return await exampleSentenceApi.UpdateExampleSentence(entryId, senseId, before, after, api ?? this);
    }

    public async Task MoveExampleSentence(Guid entryId, Guid senseId, Guid exampleId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        await exampleSentenceApi.MoveExampleSentence(entryId, senseId, exampleId, between, kind);
    }

    public async Task SubmitMoveExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        await exampleSentenceApi.SubmitMoveExampleSentence(entryId, senseId, exampleSentenceId, position, kind);
    }

    public async Task DeleteExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId)
    {
        await exampleSentenceApi.DeleteExampleSentence(entryId, senseId, exampleSentenceId);
    }

    public async Task AddTranslation(Guid entryId, Guid senseId, Guid exampleSentenceId, Translation translation)
    {
        await exampleSentenceApi.AddTranslation(entryId, senseId, exampleSentenceId, translation);
    }

    public async Task RemoveTranslation(Guid entryId, Guid senseId, Guid exampleSentenceId, Guid translationId)
    {
        await exampleSentenceApi.RemoveTranslation(entryId, senseId, exampleSentenceId, translationId);
    }

    public async Task UpdateTranslation(Guid entryId,
        Guid senseId,
        Guid exampleSentenceId,
        Guid translationId,
        UpdateObjectInput<Translation> update)
    {
        await exampleSentenceApi.UpdateTranslation(entryId, senseId, exampleSentenceId, translationId, update);
    }

    [Obsolete($"Use {nameof(AddTranslation)} instead")]
    public async Task SetMissingTranslationIds(IDictionary<Guid, Guid> firstTranslationIds, ILookup<Guid, Translation> laterTranslations)
    {
        await exampleSentenceApi.SetMissingTranslationIds(firstTranslationIds, laterTranslations);
    }
    #endregion

    #region PictureApi
    public async Task<Picture> CreatePicture(Guid entryId,
        Guid senseId,
        Picture picture,
        BetweenPosition? between = null)
    {
        return await pictureApi.CreatePicture(entryId, senseId, picture, between);
    }

    public async Task SubmitCreatePicture(Guid entryId, Guid senseId, Picture picture, BetweenPosition? between = null)
    {
        await pictureApi.SubmitCreatePicture(entryId, senseId, picture, between);
    }

    public async Task<Picture?> GetPicture(Guid entryId, Guid senseId, Guid id)
    {
        return await pictureApi.GetPicture(entryId, senseId, id);
    }

    public async Task SubmitUpdatePicture(Guid entryId,
        Guid senseId,
        Guid pictureId,
        UpdateObjectInput<Picture> update)
    {
        await pictureApi.SubmitUpdatePicture(entryId, senseId, pictureId, update);
    }

    public async Task<Picture> UpdatePicture(Guid entryId,
        Guid senseId,
        Guid pictureId,
        UpdateObjectInput<Picture> update)
    {
        return await pictureApi.UpdatePicture(entryId, senseId, pictureId, update);
    }

    public async Task<Picture> UpdatePicture(Guid entryId,
        Guid senseId,
        Picture before,
        Picture after,
        IMiniLcmApi? api = null)
    {
        return await pictureApi.UpdatePicture(entryId, senseId, before, after, api ?? this);
    }

    public async Task MovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        await pictureApi.MovePicture(entryId, senseId, pictureId, between, kind);
    }

    public async Task SubmitMovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        await pictureApi.SubmitMovePicture(entryId, senseId, pictureId, between, kind);
    }

    public async Task DeletePicture(Guid entryId, Guid senseId, Guid pictureId)
    {
        await pictureApi.DeletePicture(entryId, senseId, pictureId);
    }
    #endregion

    #region MediaApi
    public Task<HashSet<Guid>> GetNeverUploadedMedia()
    {
        return mediaApi.GetNeverUploaded();
    }

    public async Task<ReadFileResponse> GetFileStream(MediaUri mediaUri, bool downloadIfMissing = true)
    {
        return await mediaApi.GetFileStream(mediaUri, downloadIfMissing);
    }

    public async Task<UploadFileResponse> SaveFile(Stream stream, LcmFileMetadata metadata)
    {
        return await mediaApi.SaveFile(stream, metadata);
    }

    public async Task DeleteFile(MediaUri mediaUri)
    {
        await mediaApi.DeleteFile(mediaUri);
    }
    #endregion

    #region CustomViewApi
    public IAsyncEnumerable<CustomView> GetCustomViews()
    {
        return customViewApi.GetCustomViews();
    }

    public async Task<CustomView?> GetCustomView(Guid id)
    {
        return await customViewApi.GetCustomView(id);
    }

    public async Task<CustomView> CreateCustomView(CustomView customView)
    {
        return await customViewApi.CreateCustomView(customView);
    }

    public async Task<CustomView> UpdateCustomView(CustomView customView, CustomView? before = null)
    {
        return await customViewApi.UpdateCustomView(customView, before);
    }

    public async Task DeleteCustomView(Guid id)
    {
        await customViewApi.DeleteCustomView(id);
    }

    public Task<string?> GetDefaultView()
    {
        return customViewApi.GetDefaultView();
    }

    public async Task SetDefaultView(string? viewId)
    {
        await customViewApi.SetDefaultView(viewId);
    }
    #endregion

    #region ReversalEntryApi
    public IAsyncEnumerable<ReversalEntry> GetReversalEntries(WritingSystemId? writingSystem = null)
    {
        return reversalEntryApi.GetReversalEntries(writingSystem);
    }

    /// <summary>For the sync: the links to these senses are there too, also when the sense is deleted</summary>
    public IAsyncEnumerable<ReversalEntry> GetReversalEntries(IReadOnlySet<Guid> shownDeletedSenses)
    {
        return reversalEntryApi.GetReversalEntries(shownDeletedSenses: shownDeletedSenses);
    }

    public async Task<ReversalEntry?> GetReversalEntry(Guid id)
    {
        return await reversalEntryApi.GetReversalEntry(id);
    }

    public IAsyncEnumerable<ReversalEntry> GetReversalEntriesForSense(Guid senseId)
    {
        return reversalEntryApi.GetReversalEntriesForSense(senseId);
    }

    public Task<ReversalIndex[]> GetReversalIndexes()
    {
        return reversalEntryApi.GetReversalIndexes();
    }

    public Task<Guid[]> FindReversalEntries(WritingSystemId writingSystem, string? query = null, bool matchDiacritics = false)
    {
        return reversalEntryApi.FindReversalEntries(writingSystem, query, matchDiacritics);
    }

    public Task<ReversalIndexRow[]> GetReversalIndexRows(WritingSystemId writingSystem, IReadOnlyCollection<Guid> ids)
    {
        return reversalEntryApi.GetReversalIndexRows(writingSystem, ids);
    }

    public async Task CreateReversalEntries(IReadOnlyCollection<ReversalEntry> reversalEntries)
    {
        await reversalEntryApi.CreateReversalEntries(reversalEntries);
    }

    public async Task UpdateReversalEntries(IReadOnlyCollection<(ReversalEntry Before, ReversalEntry After)> updates)
    {
        await reversalEntryApi.UpdateReversalEntries(updates);
    }

    public async Task DeleteReversalEntries(IReadOnlyCollection<Guid> ids)
    {
        await reversalEntryApi.DeleteReversalEntries(ids);
    }
    #endregion

    #region PluginApi
    public IAsyncEnumerable<Plugin> GetPlugins()
    {
        return pluginApi.GetPlugins();
    }

    public async Task<Plugin?> GetPlugin(Guid id)
    {
        return await pluginApi.GetPlugin(id);
    }

    public async Task<Plugin> CreatePlugin(Plugin plugin)
    {
        return await pluginApi.CreatePlugin(plugin);
    }

    public async Task<Plugin> UpdatePlugin(Plugin plugin)
    {
        return await pluginApi.UpdatePlugin(plugin);
    }

    public async Task DeletePlugin(Guid id)
    {
        await pluginApi.DeletePlugin(id);
    }
    #endregion

    #region CommentApi
    public IAsyncEnumerable<CommentThread> GetCommentThreads(SubjectType subjectType, Guid subjectId, bool includeComments = false)
    {
        return commentApi.GetCommentThreads(subjectType, subjectId, includeComments);
    }

    public async Task<EntryComments> GetEntryComments(Guid entryId)
    {
        return await commentApi.GetEntryComments(entryId);
    }

    public async Task<CommentThread?> GetCommentThread(Guid id)
    {
        return await commentApi.GetCommentThread(id);
    }

    public IAsyncEnumerable<UserComment> GetUserComments(Guid threadId)
    {
        return commentApi.GetUserComments(threadId);
    }

    public async Task<UserComment?> GetUserComment(Guid id)
    {
        return await commentApi.GetUserComment(id);
    }

    public IAsyncEnumerable<UserComment> GetUnreadComments(Guid? threadId = null)
    {
        return commentApi.GetUnreadComments(threadId);
    }

    public IAsyncEnumerable<UserComment> GetUnreadCommentsForSubject(SubjectType subjectType, Guid subjectId)
    {
        return commentApi.GetUnreadCommentsForSubject(subjectType, subjectId);
    }

    public IAsyncEnumerable<UserComment> GetUnreadCommentsForEntry(Guid entryId)
    {
        return commentApi.GetUnreadCommentsForEntry(entryId);
    }

    public async Task<int> CountUnreadComments(Guid? threadId = null)
    {
        return await commentApi.CountUnreadComments(threadId);
    }

    public async Task<CommentThread> CreateCommentThread(CommentThread thread, UserComment firstComment)
    {
        return await commentApi.CreateCommentThread(thread, firstComment);
    }

    public async Task<UserComment> AddUserComment(Guid threadId, UserComment comment)
    {
        return await commentApi.AddUserComment(threadId, comment);
    }

    public async Task<UserComment> EditUserComment(Guid commentId, string text)
    {
        return await commentApi.EditUserComment(commentId, text);
    }

    public async Task<CommentThread> SetCommentThreadStatus(Guid threadId, ThreadStatus status)
    {
        return await commentApi.SetCommentThreadStatus(threadId, status);
    }

    public async Task DeleteUserComment(Guid commentId)
    {
        await commentApi.DeleteUserComment(commentId);
    }

    public async Task DeleteCommentThread(Guid threadId)
    {
        await commentApi.DeleteCommentThread(threadId);
    }

    public async Task MarkCommentRead(Guid commentId)
    {
        await commentApi.MarkCommentRead(commentId);
    }

    public async Task MarkCommentThreadUnread(Guid threadId)
    {
        await commentApi.MarkCommentThreadUnread(threadId);
    }

    public async Task MarkCommentThreadRead(Guid threadId)
    {
        await commentApi.MarkCommentThreadRead(threadId);
    }

    public async Task<Guid[]> MarkAllCommentsRead()
    {
        return await commentApi.MarkAllCommentsRead();
    }

    public async Task MarkCommentsUnread(Guid[] commentIds)
    {
        await commentApi.MarkCommentsUnread(commentIds);
    }
    #endregion

    #region ReviewApi
    public async Task<EntryWithReview?> GetEntryWithReview(Guid id)
    {
        return await reviewApi.GetEntryWithReview(id);
    }

    public async Task<EntryReview[]> GetEntryReviews(IReadOnlyCollection<Guid> entryIds)
    {
        return await reviewApi.GetEntryReviews(entryIds);
    }

    public async Task<bool> HasReviewMarks()
    {
        return await reviewApi.HasReviewMarks();
    }

    public async Task<int> MarkReviewed(IReadOnlyCollection<CheckedEntry> entries)
    {
        return await reviewApi.MarkReviewed(entries);
    }

    public async Task RemoveReviewMark(Guid entryId)
    {
        await reviewApi.RemoveReviewMark(entryId);
    }
    #endregion

    public void Dispose()
    {
    }
}
