using FwLiteShared.Sync;
using LcmCrdt;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Wrappers;
using Reinforced.Typings.Attributes;

namespace FwLiteShared.Services;

public class MiniLcmJsInvokable(
    IMiniLcmApi api,
    IBackgroundSyncService backgroundSyncService,
    IProjectIdentifier project,
    ILogger<MiniLcmJsInvokable> logger,
    MiniLcmApiNotifyWrapperFactory notificationWrapperFactory,
    MiniLcmApiUserFacingWrappers userFacingWrappers,
    ProjectSaveQueue saveQueue,
    CurrentAuthorService currentAuthorService,
    IOptions<FwLiteConfig> config
    ) : IDisposable
{
    private readonly IMiniLcmApi _wrappedApi = userFacingWrappers.Apply(api, project, notificationWrapperFactory);

    public record MiniLcmFeatures(bool? History, bool? Write, bool? OpenWithFlex, bool? Feedback, bool? Sync, bool? Audio, bool? CustomViews, bool? Comments, bool? CommentWrite, bool? FieldWorksSync, bool? Plugins, bool? MergeEntries, bool? UndoMergeEntries, bool? Reviews, bool? Allomorphs);
    private bool SupportsSync => project.DataFormat == ProjectDataFormat.Harmony && api is CrdtMiniLcmApi;
    [JSInvokable]
    public MiniLcmFeatures SupportedFeatures()
    {
        var isCrdtProject = project.DataFormat == ProjectDataFormat.Harmony;
        var isFwDataProject = project.DataFormat == ProjectDataFormat.FwData;
        return new(History: isCrdtProject, Write: CanWrite, OpenWithFlex: isFwDataProject, Feedback: true, Sync: SupportsSync, Audio: true, CustomViews: isCrdtProject, Comments: isCrdtProject, CommentWrite: CanComment, FieldWorksSync: CanSyncFieldWorks, Plugins: isCrdtProject,
            MergeEntries: OffersMerging, UndoMergeEntries: isCrdtProject && OffersMerging, Reviews: isCrdtProject, Allomorphs: isFwDataProject);
    }

    // Not CrdtProject.Data: that's a snapshot from when the project was opened, and a sync can update the role afterwards.
    private bool CanWrite => api is not CrdtMiniLcmApi crdtApi || !crdtApi.ProjectData.IsReadonly;
    private bool CanComment => api is CrdtMiniLcmApi crdtApi && crdtApi.ProjectData.CanComment;
    private bool CanSyncFieldWorks => api is CrdtMiniLcmApi crdtApi && crdtApi.ProjectData.CanSyncFieldWorks;

    /// <param name="OwnIds">Every author id whose comments the current user may edit, see <see cref="CurrentAuthorService.IsCurrentAuthor"/>.</param>
    public record CommentAuthor(string? Id, string? Name, string[] OwnIds);

    [JSInvokable]
    public CommentAuthor? GetCommentAuthor()
    {
        if (api is not CrdtMiniLcmApi) return null;
        var author = currentAuthorService.GetCurrentAuthor();
        return new(author.Id, author.Name, currentAuthorService.CurrentAuthorIds());
    }
    private bool OffersMerging => CanWrite && (project.DataFormat == ProjectDataFormat.FwData || config.Value.OfferMergingInCrdtProjects);

    //todo move info notify wrapper factory
    private void OnDataChanged()
    {
        // Do *not* check wrappedApi here
        if (api is IMiniLcmSaveApi saveApi)
        {
            saveApi.Save();
        }
        if (SupportsSync)
        {
            backgroundSyncService.TriggerSync(project);
        }
    }

    [JSInvokable]
    public Task<WritingSystems> GetWritingSystems()
    {
        return _wrappedApi.GetWritingSystems();
    }

    [JSInvokable]
    public ValueTask<PartOfSpeech[]> GetPartsOfSpeech()
    {
        return _wrappedApi.GetPartsOfSpeech().ToArrayAsync();
    }

    [JSInvokable]
    public ValueTask<Publication[]> GetPublications()
    {
        return _wrappedApi.GetPublications().ToArrayAsync();
    }

    [JSInvokable]
    public Task<SemanticDomain[]> GetSemanticDomains()
    {
        return Task.Run(async () => await _wrappedApi.GetSemanticDomains().ToArrayAsync());
    }

    [JSInvokable]
    public ValueTask<ComplexFormType[]> GetComplexFormTypes()
    {
        return _wrappedApi.GetComplexFormTypes().ToArrayAsync();
    }

    [JSInvokable]
    public ValueTask<VariantType[]> GetVariantTypes()
    {
        return _wrappedApi.GetVariantTypes().ToArrayAsync();
    }

    [JSInvokable]
    public ValueTask<CustomView[]> GetCustomViews()
    {
        return _wrappedApi.GetCustomViews().ToArrayAsync();
    }

    [JSInvokable]
    public Task<CustomView?> GetCustomView(Guid id)
    {
        return _wrappedApi.GetCustomView(id);
    }

    [JSInvokable]
    public Task<string?> GetDefaultView()
    {
        return _wrappedApi.GetDefaultView();
    }

    [JSInvokable]
    public Task<ComplexFormType?> GetComplexFormType(Guid id)
    {
        return _wrappedApi.GetComplexFormType(id);
    }

    [JSInvokable]
    public async ValueTask<MorphTypeWithEntryCount[]> GetMorphTypes()
    {
        var morphTypes = ApplyEmptyMorphTypeFallback(await _wrappedApi.GetMorphTypes().ToArrayAsync());
        //FwData counts synchronously over every entry, so keep it off the UI thread like CountEntries
        var entryCounts = await Task.Run(() => _wrappedApi.CountEntriesByMorphType());
        return [.. morphTypes.Select(mt => new MorphTypeWithEntryCount(mt, entryCounts.GetValueOrDefault(mt.Kind)))];
    }

    /// <summary>
    /// Temporary UI stopgap after #2350 removed migrate-time morph-type seeding for blank CRDT projects.
    /// </summary>
    internal static MorphType[] ApplyEmptyMorphTypeFallback(MorphType[] morphTypes)
    {
        if (morphTypes.Length != 0) return morphTypes;
        return [.. CanonicalMorphTypes.All.Values.Select(mt => mt.Copy())];
    }

    [JSInvokable]
    public Task<int> CountEntries(string? query, FilterQueryOptions? options)
    {
        return Task.Run(() => _wrappedApi.CountEntries(query, options));
    }

    [JSInvokable]
    public Task<int> GetEntryIndex(Guid id, string? query, IndexQueryOptions? options)
    {
        return Task.Run(() => _wrappedApi.GetEntryIndex(id, query, options));
    }

    [JSInvokable]
    public Task<GlossRow[]> GetGlossRows(string? query, GlossRowOptions? options)
    {
        return Task.Run(async () => await _wrappedApi.GetGlossRows(query, options).ToArrayAsync());
    }

    [JSInvokable]
    public Task<GlossRowCount> CountGlossRows(string? query, GlossRowOptions? options)
    {
        return Task.Run(() => _wrappedApi.CountGlossRows(query, options));
    }

    [JSInvokable]
    public Task<int> GetGlossRowIndex(Guid entryId, Guid? senseId = null, string? query = null, GlossRowOptions? options = null)
    {
        return Task.Run(() => _wrappedApi.GetGlossRowIndex(entryId, senseId, query, options));
    }

    [JSInvokable]
    public Task<EntryLetter[]> GetGlossLetters(string? query, GlossRowOptions? options)
    {
        return Task.Run(() => _wrappedApi.GetGlossLetters(query, options));
    }

    [JSInvokable]
    public Task<EntryLetter[]> GetEntryLetters(string? query, IndexQueryOptions? options)
    {
        return Task.Run(() => _wrappedApi.GetEntryLetters(query, options));
    }

    [JSInvokable]
    public Task<WordLetters[]> GetWordLetters()
    {
        return Task.Run(() => _wrappedApi.GetWordLetters());
    }

    [JSInvokable]
    public Task<Entry[]> GetEntries(QueryOptions? options = null)
    {
        return Task.Run(async () => await _wrappedApi.GetEntries(options).ToArrayAsync());
    }

    [JSInvokable]
    public Task<Entry[]> SearchEntries(string query, QueryOptions? options = null)
    {
        return Task.Run(async () => await _wrappedApi.SearchEntries(query, options).ToArrayAsync());
    }

    [JSInvokable]
    public Task<Entry?> GetEntry(Guid id)
    {
        return Task.Run(async () => await _wrappedApi.GetEntry(id));
    }

    [JSInvokable]
    public Task<Entry[]> GetEntriesByIds(Guid[] ids)
    {
        return Task.Run(async () => await _wrappedApi.GetEntriesByIds(ids));
    }

    [JSInvokable]
    public Task<EntryOutline[]> GetEntryOutlines(int offset, int count)
    {
        return Task.Run(async () => await _wrappedApi.GetEntryOutlines(offset, count));
    }

    [JSInvokable]
    public Task<ReversalIndex[]> GetReversalIndexes()
    {
        return Task.Run(() => _wrappedApi.GetReversalIndexes());
    }

    [JSInvokable]
    public Task<Guid[]> FindReversalEntries(WritingSystemId writingSystem, string query, bool matchDiacritics)
    {
        return Task.Run(() => _wrappedApi.FindReversalEntries(writingSystem, query, matchDiacritics));
    }

    [JSInvokable]
    public Task<ReversalIndexRow[]> GetReversalIndexRows(WritingSystemId writingSystem, Guid[] ids)
    {
        return Task.Run(() => _wrappedApi.GetReversalIndexRows(writingSystem, ids));
    }

    [JSInvokable]
    public ValueTask<Allomorph[]> GetAllomorphs(Guid entryId)
    {
        return _wrappedApi.GetAllomorphs(entryId).ToArrayAsync();
    }

    [JSInvokable]
    public Task<NewAllomorphType> GetNewAllomorphType(Guid entryId)
    {
        return _wrappedApi.GetNewAllomorphType(entryId);
    }

    [JSInvokable]
    public Task<Sense?> GetSense(Guid entryId, Guid id)
    {
        return _wrappedApi.GetSense(entryId, id);
    }

    [JSInvokable]
    public Task<PartOfSpeech?> GetPartOfSpeech(Guid id)
    {
        return _wrappedApi.GetPartOfSpeech(id);
    }

    [JSInvokable]
    public Task<SemanticDomain?> GetSemanticDomain(Guid id)
    {
        return _wrappedApi.GetSemanticDomain(id);
    }

    [JSInvokable]
    public Task<ExampleSentence?> GetExampleSentence(Guid entryId, Guid senseId, Guid id)
    {
        return _wrappedApi.GetExampleSentence(entryId, senseId, id);
    }

    [JSInvokable]
    public async Task<WritingSystem> CreateWritingSystem(WritingSystemType type, WritingSystem writingSystem)
    {
        var createdWritingSystem = await Task.Run(async () => await _wrappedApi.CreateWritingSystem(writingSystem));
        OnDataChanged();
        return createdWritingSystem;
    }

    /// <summary>The audio writing systems that can still be added for vernacular texts.</summary>
    [JSInvokable]
    public async Task<WritingSystem[]> GetMissingAudioWritingSystems()
    {
        return AudioWritingSystems.FindMissing(await _wrappedApi.GetWritingSystems());
    }

    [JSInvokable]
    public async Task<WritingSystem> TurnOnAudio(WritingSystemId audioWsId)
    {
        // Like custom views and plugins: it changes the project for everyone
        if (api is CrdtMiniLcmApi crdtApi && crdtApi.ProjectData.Role != UserProjectRole.Manager)
            throw new UnauthorizedAccessException("Only managers can turn on audio.");
        var writingSystem = await _wrappedApi.TurnOnAudio(audioWsId);
        OnDataChanged();
        return writingSystem;
    }

    [JSInvokable]
    public async Task<WritingSystem> UpdateWritingSystem(WritingSystem before, WritingSystem after)
    {
        var updatedWritingSystem = await Task.Run(async () => await _wrappedApi.UpdateWritingSystem(before, after));
        OnDataChanged();
        return updatedWritingSystem;
    }

    [JSInvokable]
    public async Task<PartOfSpeech> CreatePartOfSpeech(PartOfSpeech partOfSpeech)
    {
        var createdPartOfSpeech = await _wrappedApi.CreatePartOfSpeech(partOfSpeech);
        OnDataChanged();
        return createdPartOfSpeech;
    }

    [JSInvokable]
    public async Task<PartOfSpeech> UpdatePartOfSpeech(PartOfSpeech before, PartOfSpeech after)
    {
        var updatedPartOfSpeech = await _wrappedApi.UpdatePartOfSpeech(before, after);
        OnDataChanged();
        return updatedPartOfSpeech;
    }

    [JSInvokable]
    public async Task DeletePartOfSpeech(Guid id)
    {
        await _wrappedApi.DeletePartOfSpeech(id);
        OnDataChanged();
    }

    [JSInvokable]
    public async Task<SemanticDomain> CreateSemanticDomain(SemanticDomain semanticDomain)
    {
        var createdSemanticDomain = await _wrappedApi.CreateSemanticDomain(semanticDomain);
        OnDataChanged();
        return createdSemanticDomain;
    }

    [JSInvokable]
    public async Task<SemanticDomain> UpdateSemanticDomain(SemanticDomain before, SemanticDomain after)
    {
        var updatedSemanticDomain = await _wrappedApi.UpdateSemanticDomain(before, after);
        OnDataChanged();
        return updatedSemanticDomain;
    }

    [JSInvokable]
    public async Task DeleteSemanticDomain(Guid id)
    {
        await _wrappedApi.DeleteSemanticDomain(id);
        OnDataChanged();
    }

    [JSInvokable]
    public async Task<ComplexFormType> CreateComplexFormType(ComplexFormType complexFormType)
    {
        var createdComplexFormType = await _wrappedApi.CreateComplexFormType(complexFormType);
        OnDataChanged();
        return createdComplexFormType;
    }

    [JSInvokable]
    public async Task<VariantType> CreateVariantType(VariantType variantType)
    {
        var createdVariantType = await _wrappedApi.CreateVariantType(variantType);
        OnDataChanged();
        return createdVariantType;
    }

    [JSInvokable]
    public async Task<ComplexFormType> UpdateComplexFormType(ComplexFormType before, ComplexFormType after)
    {
        var updatedComplexFormType = await _wrappedApi.UpdateComplexFormType(before, after);
        OnDataChanged();
        return updatedComplexFormType;
    }

    [JSInvokable]
    public async Task DeleteComplexFormType(Guid id)
    {
        await _wrappedApi.DeleteComplexFormType(id);
        OnDataChanged();
    }

    [JSInvokable]
    public async Task<CustomView> CreateCustomView(CustomView customView)
    {
        var createdCustomView = await _wrappedApi.CreateCustomView(customView);
        OnDataChanged();
        return createdCustomView;
    }

    [JSInvokable]
    public async Task<CustomView> UpdateCustomView(CustomView customView, CustomView? before)
    {
        var updatedCustomView = await _wrappedApi.UpdateCustomView(customView, before);
        OnDataChanged();
        return updatedCustomView;
    }

    [JSInvokable]
    public async Task DeleteCustomView(Guid id)
    {
        await _wrappedApi.DeleteCustomView(id);
        OnDataChanged();
    }

    [JSInvokable]
    public async Task SetDefaultView(string? viewId)
    {
        await _wrappedApi.SetDefaultView(viewId);
        OnDataChanged();
    }

    [JSInvokable]
    public ValueTask<Plugin[]> GetPlugins()
    {
        return _wrappedApi.GetPlugins().ToArrayAsync();
    }

    [JSInvokable]
    [TsFunction(Type = "Promise<IPlugin | null>")]
    public Task<Plugin?> GetPlugin(Guid id)
    {
        return _wrappedApi.GetPlugin(id);
    }

    [JSInvokable]
    public async Task<Plugin> CreatePlugin(Plugin plugin)
    {
        var createdPlugin = await _wrappedApi.CreatePlugin(plugin);
        OnDataChanged();
        return createdPlugin;
    }

    [JSInvokable]
    public async Task<Plugin> UpdatePlugin(Plugin plugin)
    {
        var updatedPlugin = await _wrappedApi.UpdatePlugin(plugin);
        OnDataChanged();
        return updatedPlugin;
    }

    [JSInvokable]
    public async Task DeletePlugin(Guid id)
    {
        await _wrappedApi.DeletePlugin(id);
        OnDataChanged();
    }

    [JSInvokable]
    public ValueTask<CommentThread[]> GetCommentThreads(SubjectType subjectType, Guid subjectId, bool includeComments = false)
    {
        return _wrappedApi.GetCommentThreads(subjectType, subjectId, includeComments).ToArrayAsync();
    }

    [JSInvokable]
    public Task<EntryComments> GetEntryComments(Guid entryId)
    {
        return _wrappedApi.GetEntryComments(entryId);
    }

    [JSInvokable]
    public Task<CommentThread?> GetCommentThread(Guid id)
    {
        return _wrappedApi.GetCommentThread(id);
    }

    [JSInvokable]
    public ValueTask<UserComment[]> GetUserComments(Guid threadId)
    {
        return _wrappedApi.GetUserComments(threadId).ToArrayAsync();
    }

    [JSInvokable]
    public Task<UserComment?> GetUserComment(Guid id)
    {
        return _wrappedApi.GetUserComment(id);
    }

    [JSInvokable]
    public ValueTask<UserComment[]> GetUnreadComments(Guid? threadId = null)
    {
        return _wrappedApi.GetUnreadComments(threadId).ToArrayAsync();
    }

    [JSInvokable]
    public ValueTask<UserComment[]> GetUnreadCommentsForSubject(SubjectType subjectType, Guid subjectId)
    {
        return _wrappedApi.GetUnreadCommentsForSubject(subjectType, subjectId).ToArrayAsync();
    }

    [JSInvokable]
    public ValueTask<UserComment[]> GetUnreadCommentsForEntry(Guid entryId)
    {
        return _wrappedApi.GetUnreadCommentsForEntry(entryId).ToArrayAsync();
    }

    [JSInvokable]
    public Task<int> CountUnreadComments(Guid? threadId = null)
    {
        return _wrappedApi.CountUnreadComments(threadId);
    }

    [JSInvokable]
    public async Task<CommentThread> CreateCommentThread(CommentThread thread, UserComment firstComment)
    {
        var createdThread = await _wrappedApi.CreateCommentThread(thread, firstComment);
        OnDataChanged();
        return createdThread;
    }

    [JSInvokable]
    public async Task<UserComment> AddUserComment(Guid threadId, UserComment comment)
    {
        var createdComment = await _wrappedApi.AddUserComment(threadId, comment);
        OnDataChanged();
        return createdComment;
    }

    [JSInvokable]
    public async Task<UserComment> EditUserComment(Guid commentId, string text)
    {
        var updatedComment = await _wrappedApi.EditUserComment(commentId, text);
        OnDataChanged();
        return updatedComment;
    }

    [JSInvokable]
    public async Task<CommentThread> SetCommentThreadStatus(Guid threadId, ThreadStatus status)
    {
        var updatedThread = await _wrappedApi.SetCommentThreadStatus(threadId, status);
        OnDataChanged();
        return updatedThread;
    }

    [JSInvokable]
    public async Task DeleteUserComment(Guid commentId)
    {
        await _wrappedApi.DeleteUserComment(commentId);
        OnDataChanged();
    }

    [JSInvokable]
    public async Task DeleteCommentThread(Guid threadId)
    {
        await _wrappedApi.DeleteCommentThread(threadId);
        OnDataChanged();
    }

    [JSInvokable]
    public Task MarkCommentRead(Guid commentId)
    {
        return _wrappedApi.MarkCommentRead(commentId);
    }

    [JSInvokable]
    public Task MarkCommentThreadUnread(Guid threadId)
    {
        return _wrappedApi.MarkCommentThreadUnread(threadId);
    }

    [JSInvokable]
    public Task MarkCommentThreadRead(Guid threadId)
    {
        return _wrappedApi.MarkCommentThreadRead(threadId);
    }

    [JSInvokable]
    public Task<Guid[]> MarkAllCommentsRead()
    {
        return _wrappedApi.MarkAllCommentsRead();
    }

    [JSInvokable]
    public Task<EntryWithReview?> GetEntryWithReview(Guid id)
    {
        return Task.Run(() => _wrappedApi.GetEntryWithReview(id));
    }

    [JSInvokable]
    public Task<EntryReview[]> GetEntryReviews(Guid[] entryIds)
    {
        return Task.Run(() => _wrappedApi.GetEntryReviews(entryIds));
    }

    [JSInvokable]
    public Task<bool> HasReviewMarks()
    {
        return Task.Run(() => _wrappedApi.HasReviewMarks());
    }

    [JSInvokable]
    public async Task<int> MarkReviewed(CheckedEntry[] entries)
    {
        var marked = await Task.Run(() => _wrappedApi.MarkReviewed(entries));
        OnDataChanged();
        return marked;
    }

    [JSInvokable]
    public async Task RemoveReviewMark(Guid entryId)
    {
        await _wrappedApi.RemoveReviewMark(entryId);
        OnDataChanged();
    }

    [JSInvokable]
    public Task MarkCommentsUnread(Guid[] commentIds)
    {
        return _wrappedApi.MarkCommentsUnread(commentIds);
    }

    [JSInvokable]
    public Task<Entry> CreateEntry(Entry entry, CreateEntryOptions options)
    {
        return Save(() => _wrappedApi.CreateEntry(entry, options));
    }

    [JSInvokable]
    public Task<Allomorph> AddAllomorph(Guid entryId, Guid id, MultiString form, MorphTypeKind morphType)
    {
        return Save(() => _wrappedApi.AddAllomorph(entryId, id, form, morphType));
    }

    [JSInvokable]
    public Task<Entry> UpdateEntry(Entry before, Entry after)
    {
        return Save(() => _wrappedApi.UpdateEntry(before, after, api: null, onlyIfStill: null));
    }

    /// <returns>Null, and nothing is saved, if the edit would replace something that isn't as it was in <paramref name="before"/> any more</returns>
    [JSInvokable]
    public Task<Entry?> UpdateEntryIfUnchanged(Entry before, Entry after)
    {
        return Save(async () =>
        {
            try
            {
                return await _wrappedApi.UpdateEntry(before, after, api: null, onlyIfStill: before);
            }
            catch (ChangedMeanwhileException)
            {
                return null;
            }
        });
    }

    public record SavedOver(Entry Saved, Entry? Replaced);

    /// <summary>The edit wins, and what it replaced comes back. In one call, because a closing page can't answer a refusal any more.</summary>
    /// <returns>With the entry as it was right before, if somebody else had changed there what the edit changes</returns>
    [JSInvokable]
    public Task<SavedOver> UpdateEntryOverNewer(Entry before, Entry after)
    {
        return Save(async () =>
        {
            Entry? replaced = null;
            for (var attempts = 1; ; attempts++)
            {
                try
                {
                    return new SavedOver(await _wrappedApi.UpdateEntry(before, after, api: null, onlyIfStill: replaced ?? before), replaced);
                }
                catch (ChangedMeanwhileException e) when (attempts < 20)
                {
                    replaced = e.Current;
                }
            }
        });
    }

    [JSInvokable]
    public Task<Entry> MergeEntries(Entry source, Entry target, Entry result, Dictionary<Guid, Guid> combinedSenses)
    {
        return Save(() => _wrappedApi.MergeEntries(source, target, result, combinedSenses, customTextsChosen: true));
    }

    [JSInvokable]
    public Task<Entry[]> UndoMergeEntries(Guid mergedEntryId)
    {
        return Save(() => _wrappedApi.UndoMergeEntries(mergedEntryId));
    }

    /// <returns>
    /// The entry that this one was merged into, or that one's if it was merged itself. It can be deleted since.
    /// Null if this one wasn't merged. A FieldWorks project only knows it until it's closed, and as long as the other entry exists
    /// </returns>
    [JSInvokable]
    public async Task<Guid?> GetMergedInto(Guid entryId)
    {
        if (api is IRemembersMerges fwDataApi) return await Task.Run(() => fwDataApi.GetMergedInto(entryId));
        if (api is not CrdtMiniLcmApi crdtApi) return null;
        var merged = await Task.Run(async () => await crdtApi.Merges.GetMergedInto([entryId]));
        return merged.TryGetValue(entryId, out var intoId) ? intoId : null;
    }

    /// <returns>The commit that merged this entry into another one, which <see cref="UndoMergeEntries"/> takes back. Null if it isn't merged, or in FieldWorks projects</returns>
    [JSInvokable]
    public async Task<Guid?> GetMergeCommit(Guid entryId)
    {
        if (api is not CrdtMiniLcmApi crdtApi) return null;
        return (await Task.Run(async () => await crdtApi.Merges.GetEvenIfMerged<Entry>(entryId)))?.Merged?.CommitId;
    }

    /// <returns>Whether the merge of this entry has left this device, so that FieldWorks can have it too</returns>
    [JSInvokable]
    public async Task<bool> IsMergeSynced(Guid mergedEntryId)
    {
        return api is CrdtMiniLcmApi crdtApi && await Task.Run(() => crdtApi.Merges.IsMergeSynced(mergedEntryId));
    }

    [JSInvokable]
    public ValueTask<CustomFieldDefinition[]> GetCustomFieldDefinitions()
    {
        return _wrappedApi.GetCustomFieldDefinitions().ToArrayAsync();
    }

    [JSInvokable]
    public Task DeleteEntry(Guid id)
    {
        return Save(() => _wrappedApi.DeleteEntry(id, onlyIfStill: null));
    }

    /// <returns>False, and nothing is deleted, if the entry has something else or more than <paramref name="seen"/></returns>
    [JSInvokable]
    public Task<bool> DeleteEntryIfUnchanged(Entry seen)
    {
        return Save(async () =>
        {
            try
            {
                await _wrappedApi.DeleteEntry(seen.Id, seen);
                return true;
            }
            catch (ChangedMeanwhileException)
            {
                return false;
            }
        });
    }

    [JSInvokable]
    public Task<ComplexFormComponent> CreateComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        return Save(() => _wrappedApi.CreateComplexFormComponent(complexFormComponent));
    }

    [JSInvokable]
    public Task DeleteComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        return Save(() => _wrappedApi.DeleteComplexFormComponent(complexFormComponent));
    }

    [JSInvokable]
    public Task AddComplexFormType(Guid entryId, Guid complexFormTypeId)
    {
        return Save(() => _wrappedApi.AddComplexFormType(entryId, complexFormTypeId));
    }

    [JSInvokable]
    public Task RemoveComplexFormType(Guid entryId, Guid complexFormTypeId)
    {
        return Save(() => _wrappedApi.RemoveComplexFormType(entryId, complexFormTypeId));
    }

    [JSInvokable]
    public Task<Sense> CreateSense(Guid entryId, Sense sense)
    {
        return Save(() => _wrappedApi.CreateSense(entryId, sense));
    }

    [JSInvokable]
    public Task<Sense> UpdateSense(Guid entryId, Sense before, Sense after)
    {
        return Save(() => _wrappedApi.UpdateSense(entryId, before, after));
    }

    [JSInvokable]
    public Task DeleteSense(Guid entryId, Guid senseId)
    {
        return Save(() => _wrappedApi.DeleteSense(entryId, senseId));
    }

    [JSInvokable]
    public Task AddSemanticDomainToSense(Guid senseId, SemanticDomain semanticDomain)
    {
        return Save(() => _wrappedApi.AddSemanticDomainToSense(senseId, semanticDomain));
    }

    [JSInvokable]
    public Task RemoveSemanticDomainFromSense(Guid senseId, Guid semanticDomainId)
    {
        return Save(() => _wrappedApi.RemoveSemanticDomainFromSense(senseId, semanticDomainId));
    }

    [JSInvokable]
    public Task<ExampleSentence> CreateExampleSentence(Guid entryId, Guid senseId, ExampleSentence exampleSentence)
    {
        return Save(() => _wrappedApi.CreateExampleSentence(entryId, senseId, exampleSentence));
    }

    [JSInvokable]
    public Task<ExampleSentence> UpdateExampleSentence(Guid entryId, Guid senseId, ExampleSentence before, ExampleSentence after)
    {
        return Save(() => _wrappedApi.UpdateExampleSentence(entryId, senseId, before, after));
    }

    [JSInvokable]
    public Task DeleteExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId)
    {
        return Save(() => _wrappedApi.DeleteExampleSentence(entryId, senseId, exampleSentenceId));
    }

    [JSInvokable]
    public Task<Picture> CreatePicture(Guid entryId, Guid senseId, Picture picture)
    {
        return Save(() => _wrappedApi.CreatePicture(entryId, senseId, picture));
    }

    [JSInvokable]
    public Task<Picture> UpdatePicture(Guid entryId, Guid senseId, Picture before, Picture after)
    {
        return Save(() => _wrappedApi.UpdatePicture(entryId, senseId, before, after));
    }

    [JSInvokable]
    // previousPictureId and nextPictureId represent the target position, where the picture should end up after being moved
    public Task MovePicture(Guid entryId, Guid senseId, Guid pictureId, Guid? previousPictureId = null, Guid? nextPictureId = null)
    {
        return Save(() => _wrappedApi.MovePicture(entryId, senseId, pictureId, new MiniLcm.SyncHelpers.BetweenPosition(previousPictureId, nextPictureId)));
    }

    [JSInvokable]
    public Task DeletePicture(Guid entryId, Guid senseId, Guid pictureId)
    {
        return Save(() => _wrappedApi.DeletePicture(entryId, senseId, pictureId));
    }

    [JSInvokable]
    public async Task<ReadFileResponseJs> GetFileStream(string mediaUri, bool downloadIfMissing)
    {
        var result = await _wrappedApi.GetFileStream(new MediaUri(mediaUri), downloadIfMissing);
        var stream = result.Stream is null ? null : new DotNetStreamReference(result.Stream);
        return new ReadFileResponseJs(stream, result.FileName, result.Result, result.ErrorMessage);
    }

    public record ReadFileResponseJs(
        DotNetStreamReference? Stream,
        string? FileName,
        ReadFileResult Result,
        string? ErrorMessage);
    public const int TenMbFileLimit = 10 * 1024 * 1024;

    [JSInvokable]
    public Task<UploadFileResponse> SaveFile(IJSStreamReference streamReference, LcmFileMetadata metadata)
    {
        if (streamReference.Length > TenMbFileLimit)
            return Task.FromResult(new UploadFileResponse(UploadFileResult.TooBig));

        return Task.Run(async () =>
        {
            await using var stream = await streamReference.OpenReadStreamAsync(TenMbFileLimit);
            var result = await _wrappedApi.SaveFile(stream, metadata);
            try
            {
                await streamReference.DisposeAsync();
            }
            catch (Exception e)
            {
                logger.LogError(e, "Error disposing stream reference");
            }
            return result;
        });
    }

    /// <summary>After the saves sent before it, so e.g. deleting an entry doesn't overtake an edit to it.</summary>
    private Task<T> Save<T>(Func<Task<T>> save)
    {
        return saveQueue.Run(project, async () =>
        {
            var result = await Task.Run(save).ConfigureAwait(false);
            OnDataChanged();
            return result;
        });
    }

    private Task Save(Func<Task> save)
    {
        return Save(async () =>
        {
            await save();
            return true;
        });
    }

    public Task WaitForSentSaves() => saveQueue.WaitForSentSaves(project);

    public void Dispose()
    {
        _wrappedApi.Dispose();
        // Note we do *not* call .Dispose() on the api handed to us in the constructor param: that's the job of the DI container,
        // or for FwData projects of ProjectServicesProvider.OpenFwDataProject
    }
}
