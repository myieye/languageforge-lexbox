using FwLiteShared.Events;
using LcmCrdt;
using LexCore.Utils;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Wrappers;

namespace FwLiteShared.Services;

public class MiniLcmApiNotifyWrapperFactory(ProjectEventBus bus) : IMiniLcmWrapperFactory
{
    public IMiniLcmApi Create(IMiniLcmApi api, IProjectIdentifier project)
    {
        return new MiniLcmApiNotifyWrapper(api, bus, project);
    }
}

public partial class MiniLcmApiNotifyWrapper(
    IMiniLcmApi api,
    ProjectEventBus bus,
    IProjectIdentifier project) : IMiniLcmApi
{
    [BeaKona.AutoInterface(IncludeBaseInterfaces = true, MemberMatch = BeaKona.MemberMatchTypes.Any)]
    private readonly IMiniLcmApi _api = api;

    // follows the calls of one write: another one at the same time would publish its changes before they are saved
    private readonly AsyncLocal<PendingChangeNotifications?> _pendingChanges = new();

    // Merges notifications into one event until disposed, including those from calls back into this wrapper (the
    // `api ?? this` passed down by the Update methods).
    private IAsyncDisposable BeginTrackingChanges()
    {
        if (_pendingChanges.Value is not null) return Defer.NoopAsync;
        return _pendingChanges.Value = new PendingChangeNotifications(this);
    }

    /// <summary>
    /// Such an update of a CRDT project is saved whole or not at all. When it fails there is nothing to report, and the viewer
    /// would load the entry again and replace what was typed.
    /// </summary>
    private async Task<T> SavedTogether<T>(Task<T> update)
    {
        try
        {
            return await update;
        }
        catch when (project.DataFormat == ProjectDataFormat.Harmony)
        {
            _pendingChanges.Value?.Clear();
            throw;
        }
    }

    private record PendingChangeNotifications(MiniLcmApiNotifyWrapper Wrapper): IAsyncDisposable
    {
        public HashSet<Guid> ChangedEntryIds { get; init; } = [];
        public HashSet<Guid> DeletedEntryIds { get; init; } = [];

        public void Clear()
        {
            ChangedEntryIds.Clear();
            DeletedEntryIds.Clear();
        }

        public ValueTask DisposeAsync()
        {
            Wrapper._pendingChanges.Value = null;
            Wrapper.PublishChanges([.. ChangedEntryIds.Except(DeletedEntryIds)], [.. DeletedEntryIds]);
            return ValueTask.CompletedTask;
        }
    }

    public void NotifyEntryChanged(Guid entryId) => NotifyEntriesChanged(entryId);

    public void NotifyEntriesChanged(params ReadOnlySpan<Guid> entryIds)
    {
        if (_pendingChanges.Value is { } pending)
        {
            foreach (var entryId in entryIds) pending.ChangedEntryIds.Add(entryId);
            return;
        }
        // the published event owns a heap array; the span only saves the allocation while buffering
        PublishChanges(entryIds.ToArray(), []);
    }

    public void NotifyEntryDeleted(Guid entryId)
    {
        if (_pendingChanges.Value is { } pending)
        {
            pending.DeletedEntryIds.Add(entryId);
            return;
        }
        PublishChanges([], [entryId]);
    }

    private void PublishChanges(Guid[] changedEntryIds, Guid[] deletedEntryIds)
    {
        if (changedEntryIds.Length == 0 && deletedEntryIds.Length == 0) return;
        bus.PublishEntriesChanged(project, changedEntryIds, deletedEntryIds);
    }

    private static IEnumerable<Guid> LinkedEntryIds(Entry entry) =>
    [
        .. entry.Components.Concat(entry.ComplexForms).SelectMany(c => new[] { c.ComplexFormEntryId, c.ComponentEntryId }),
        .. entry.VariantOf.Concat(entry.Variants).SelectMany(v => new[] { v.VariantEntryId, v.MainEntryId }),
    ];

    // ********** Overrides go here **********

    async Task<Entry> IMiniLcmWriteApi.CreateEntry(Entry entry, CreateEntryOptions? options)
    {
        await using var _ = BeginTrackingChanges();
        // Null options mean WithMainPublication, see CreateEntry
        options = (options ?? CreateEntryOptions.WithMainPublication) with { OnHomographRenumbered = NotifyEntryChanged };
        var result = await _api.CreateEntry(entry, options);
        // Links created with the entry change the entries at their other ends too.
        NotifyEntriesChanged([result.Id, .. LinkedEntryIds(result)]);
        return result;
    }

    async Task<Entry> IMiniLcmWriteApi.UpdateEntry(Entry before, Entry after, IMiniLcmApi? api, bool onlyIfUnchanged)
    {
        await using var _ = BeginTrackingChanges();
        var result = await SavedTogether(_api.UpdateEntry(before, after, api ?? this, onlyIfUnchanged));
        NotifyEntriesChanged([result.Id, .. await _api.GetEntriesChangedWith(result.Id)]);
        return result;
    }

    async Task IMiniLcmWriteApi.SetCustomFieldTexts<T>(Guid entryId, Guid objectId, IReadOnlyList<CustomFieldText> texts)
    {
        await _api.SetCustomFieldTexts<T>(entryId, objectId, texts);
        NotifyEntryChanged(entryId);
    }

    async Task<Allomorph> IMiniLcmWriteApi.AddAllomorph(Guid entryId, Guid id, MultiString form, MorphTypeKind morphType)
    {
        var result = await _api.AddAllomorph(entryId, id, form, morphType);
        NotifyEntryChanged(entryId);
        return result;
    }

    async Task<Sense> IMiniLcmWriteApi.CreateSense(Guid entryId, Sense sense, BetweenPosition? position)
    {
        await using var _ = BeginTrackingChanges();
        var result = await _api.CreateSense(entryId, sense, position);
        NotifyEntryChanged(entryId);
        return result;
    }

    async Task<Sense> IMiniLcmWriteApi.UpdateSense(Guid entryId, Sense before, Sense after, IMiniLcmApi? api)
    {
        await using var _ = BeginTrackingChanges();
        var result = await SavedTogether(_api.UpdateSense(entryId, before, after, api ?? this));
        NotifyEntryChanged(entryId);
        return result;
    }

    async Task<ExampleSentence> IMiniLcmWriteApi.CreateExampleSentence(Guid entryId, Guid senseId, ExampleSentence exampleSentence, BetweenPosition? position)
    {
        await using var _ = BeginTrackingChanges();
        var result = await _api.CreateExampleSentence(entryId, senseId, exampleSentence, position);
        NotifyEntryChanged(entryId);
        return result;
    }

    async Task<ExampleSentence> IMiniLcmWriteApi.UpdateExampleSentence(Guid entryId, Guid senseId, ExampleSentence before, ExampleSentence after, IMiniLcmApi? api)
    {
        await using var _ = BeginTrackingChanges();
        var result = await SavedTogether(_api.UpdateExampleSentence(entryId, senseId, before, after, api ?? this));
        NotifyEntryChanged(entryId);
        return result;
    }

    async Task<Picture> IMiniLcmWriteApi.CreatePicture(Guid entryId, Guid senseId, Picture picture, BetweenPosition? position)
    {
        await using var _ = BeginTrackingChanges();
        var result = await _api.CreatePicture(entryId, senseId, picture, position);
        NotifyEntryChanged(entryId);
        return result;
    }

    async Task<Picture> IMiniLcmWriteApi.UpdatePicture(Guid entryId, Guid senseId, Guid pictureId, UpdateObjectInput<Picture> update)
    {
        await using var _ = BeginTrackingChanges();
        var result = await _api.UpdatePicture(entryId, senseId, pictureId, update);
        NotifyEntryChanged(entryId);
        return result;
    }

    async Task<Picture> IMiniLcmWriteApi.UpdatePicture(Guid entryId, Guid senseId, Picture before, Picture after, IMiniLcmApi? api)
    {
        await using var _ = BeginTrackingChanges();
        var result = await _api.UpdatePicture(entryId, senseId, before, after, api ?? this);
        NotifyEntryChanged(entryId);
        return result;
    }

    async Task IMiniLcmWriteApi.MovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition position, MoveKind kind)
    {
        await _api.MovePicture(entryId, senseId, pictureId, position, kind);
        NotifyEntryChanged(entryId);
    }

    async Task IMiniLcmWriteApi.DeletePicture(Guid entryId, Guid senseId, Guid pictureId)
    {
        await _api.DeletePicture(entryId, senseId, pictureId);
        NotifyEntryChanged(entryId);
    }

    async Task<ComplexFormComponent> IMiniLcmWriteApi.CreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? position)
    {
        var result = await _api.CreateComplexFormComponent(complexFormComponent, position);
        NotifyEntriesChanged(result.ComplexFormEntryId, result.ComponentEntryId);
        return result;
    }

    async Task IMiniLcmWriteApi.SubmitCreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? position)
    {
        await _api.SubmitCreateComplexFormComponent(complexFormComponent, position);
        NotifyEntriesChanged(complexFormComponent.ComplexFormEntryId, complexFormComponent.ComponentEntryId);
    }

    async Task IMiniLcmWriteApi.DeleteComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        await _api.DeleteComplexFormComponent(complexFormComponent);
        NotifyEntriesChanged(complexFormComponent.ComplexFormEntryId, complexFormComponent.ComponentEntryId);
    }

    async Task<Variant> IMiniLcmWriteApi.CreateVariant(Variant variant)
    {
        var result = await _api.CreateVariant(variant);
        NotifyVariantChanged(result);
        return result;
    }

    async Task IMiniLcmWriteApi.SubmitCreateVariant(Variant variant)
    {
        await _api.SubmitCreateVariant(variant);
        NotifyVariantChanged(variant);
    }

    async Task<Variant> IMiniLcmWriteApi.UpdateVariant(Variant before, Variant after, IMiniLcmApi? api)
    {
        await using var _ = BeginTrackingChanges();
        var result = await SavedTogether(_api.UpdateVariant(before, after, api ?? this));
        NotifyVariantChanged(result);
        return result;
    }

    async Task IMiniLcmWriteApi.SubmitUpdateVariant(Variant variant, UpdateObjectInput<Variant> update)
    {
        await _api.SubmitUpdateVariant(variant, update);
        NotifyVariantChanged(variant);
    }

    async Task IMiniLcmWriteApi.DeleteVariant(Variant variant)
    {
        await _api.DeleteVariant(variant);
        NotifyVariantChanged(variant);
    }

    async Task IMiniLcmWriteApi.AddVariantType(Variant variant, Guid variantTypeId)
    {
        await _api.AddVariantType(variant, variantTypeId);
        NotifyVariantChanged(variant);
    }

    async Task IMiniLcmWriteApi.RemoveVariantType(Variant variant, Guid variantTypeId)
    {
        await _api.RemoveVariantType(variant, variantTypeId);
        NotifyVariantChanged(variant);
    }

    private void NotifyVariantChanged(Variant variant) => NotifyEntriesChanged(variant.VariantEntryId, variant.MainEntryId);

    // Deleting an entry or sense also deletes the complex-form and variant links to it, which changes the entries at their other
    // ends: read those links first, as they are gone afterwards.
    async Task IMiniLcmWriteApi.DeleteEntry(Guid id, Entry? onlyIfStill)
    {
        await using var _ = BeginTrackingChanges();
        var entry = await _api.GetEntry(id);
        await _api.DeleteEntry(id, onlyIfStill);
        if (entry is not null) NotifyEntriesChanged([.. LinkedEntryIds(entry)]);
        NotifyEntriesChanged(await _api.GetEntriesChangedWith(id));
        NotifyEntryDeleted(id);
    }

    private void NotifyLinkedEntriesChanged(Entry entry) => NotifyEntriesChanged([.. LinkedEntryIds(entry)]);

    async Task<Entry> IMiniLcmWriteApi.MergeEntries(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses, bool customTextsChosen)
    {
        await using var _ = BeginTrackingChanges();
        // The links of the source, and those between the two, are gone afterwards
        var before = await _api.GetEntriesByIds([source.Id, target.Id]);
        var merged = await _api.MergeEntries(source, target, result, combinedSenses, customTextsChosen);
        foreach (var entry in before.Append(merged)) NotifyLinkedEntriesChanged(entry);
        NotifyEntryChanged(target.Id);
        // It stays when the merge did nothing, because someone else changed one of the two in the meantime
        if (await _api.GetEntry(source.Id) is null) NotifyEntryDeleted(source.Id);
        else NotifyEntryChanged(source.Id);
        NotifyEntriesChanged(await _api.GetEntriesChangedWith(source.Id));
        NotifyCommentsChanged();
        return merged;
    }

    async Task<Entry[]> IMiniLcmWriteApi.UndoMergeEntries(Guid mergedEntryId)
    {
        await using var _ = BeginTrackingChanges();
        var changed = await _api.UndoMergeEntries(mergedEntryId);
        foreach (var entry in changed)
        {
            NotifyLinkedEntriesChanged(entry);
            NotifyEntryChanged(entry.Id);
        }
        NotifyEntriesChanged(await _api.GetEntriesChangedWith(mergedEntryId));
        NotifyCommentsChanged();
        return changed;
    }

    async Task IMiniLcmWriteApi.DeleteSense(Guid entryId, Guid senseId)
    {
        await using var _ = BeginTrackingChanges();
        var entry = await _api.GetEntry(entryId);
        await _api.DeleteSense(entryId, senseId);
        NotifyEntriesChanged([entryId, .. EntriesLinkedToSense(entry, senseId)]);
    }

    private static Guid[] EntriesLinkedToSense(Entry? entry, Guid senseId) =>
    [
        .. (entry?.ComplexForms ?? []).Where(c => c.ComponentSenseId == senseId).Select(c => c.ComplexFormEntryId),
        .. (entry?.Variants ?? []).Where(v => v.MainSenseId == senseId).Select(v => v.VariantEntryId),
    ];

    Task IMiniLcmWriteApi.MoveSense(Guid entryId, Guid senseId, BetweenPosition position, MoveKind kind) =>
        MoveSense(entryId, senseId, kind, () => _api.MoveSense(entryId, senseId, position, kind));

    Task IMiniLcmWriteApi.SubmitMoveSense(Guid entryId, Guid senseId, BetweenPosition position, MoveKind kind) =>
        MoveSense(entryId, senseId, kind, () => _api.SubmitMoveSense(entryId, senseId, position, kind));

    // The entries that link to the sense show the entry it is in
    private async Task MoveSense(Guid entryId, Guid senseId, MoveKind kind, Func<Task> move)
    {
        var from = kind == MoveKind.Reparent && await _api.GetSense(senseId) is { } sense ? await _api.GetEntry(sense.EntryId) : null;
        await move();
        NotifyEntriesChanged([entryId, .. from is null ? Array.Empty<Guid>() : [from.Id, .. EntriesLinkedToSense(from, senseId)]]);
    }

    async Task IMiniLcmWriteApi.DeleteExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId)
    {
        await _api.DeleteExampleSentence(entryId, senseId, exampleSentenceId);
        NotifyEntryChanged(entryId);
    }

    private void NotifyPartsOfSpeechChanged() => bus.PublishPartsOfSpeechChanged(project);

    async Task<PartOfSpeech> IMiniLcmWriteApi.CreatePartOfSpeech(PartOfSpeech partOfSpeech)
    {
        var result = await _api.CreatePartOfSpeech(partOfSpeech);
        NotifyPartsOfSpeechChanged();
        return result;
    }

    async Task<PartOfSpeech> IMiniLcmWriteApi.UpdatePartOfSpeech(Guid id, UpdateObjectInput<PartOfSpeech> update)
    {
        var result = await _api.UpdatePartOfSpeech(id, update);
        NotifyPartsOfSpeechChanged();
        return result;
    }

    async Task IMiniLcmWriteApi.SubmitUpdatePartOfSpeech(Guid id, UpdateObjectInput<PartOfSpeech> update)
    {
        await _api.SubmitUpdatePartOfSpeech(id, update);
        NotifyPartsOfSpeechChanged();
    }

    // Notifies through SubmitUpdatePartOfSpeech, which it calls on this wrapper when something changed.
    Task<PartOfSpeech> IMiniLcmWriteApi.UpdatePartOfSpeech(PartOfSpeech before, PartOfSpeech after, IMiniLcmApi? api)
    {
        return _api.UpdatePartOfSpeech(before, after, api ?? this);
    }

    async Task IMiniLcmWriteApi.DeletePartOfSpeech(Guid id)
    {
        await _api.DeletePartOfSpeech(id);
        NotifyPartsOfSpeechChanged();
    }

    private void NotifyCommentsChanged() => bus.PublishCommentsChanged(project);

    async Task<CommentThread> IMiniLcmWriteApi.CreateCommentThread(CommentThread thread, UserComment firstComment)
    {
        var result = await _api.CreateCommentThread(thread, firstComment);
        NotifyCommentsChanged();
        return result;
    }

    async Task<UserComment> IMiniLcmWriteApi.AddUserComment(Guid threadId, UserComment comment)
    {
        var result = await _api.AddUserComment(threadId, comment);
        NotifyCommentsChanged();
        return result;
    }

    async Task<UserComment> IMiniLcmWriteApi.EditUserComment(Guid commentId, string text)
    {
        var result = await _api.EditUserComment(commentId, text);
        NotifyCommentsChanged();
        return result;
    }

    async Task<CommentThread> IMiniLcmWriteApi.SetCommentThreadStatus(Guid threadId, ThreadStatus status)
    {
        var result = await _api.SetCommentThreadStatus(threadId, status);
        NotifyCommentsChanged();
        return result;
    }

    async Task IMiniLcmWriteApi.DeleteUserComment(Guid commentId)
    {
        await _api.DeleteUserComment(commentId);
        NotifyCommentsChanged();
    }

    async Task IMiniLcmWriteApi.DeleteCommentThread(Guid threadId)
    {
        await _api.DeleteCommentThread(threadId);
        NotifyCommentsChanged();
    }

    // Not a full CommentsChanged: a thread that was just read must not make its entry vanish from a list of unread ones.
    private void NotifyReadStatusChanged() => bus.PublishCommentsChanged(project, readStatusOnly: true);

    async Task IMiniLcmWriteApi.MarkCommentRead(Guid commentId)
    {
        await _api.MarkCommentRead(commentId);
        NotifyReadStatusChanged();
    }

    async Task IMiniLcmWriteApi.MarkCommentThreadUnread(Guid threadId)
    {
        await _api.MarkCommentThreadUnread(threadId);
        NotifyReadStatusChanged();
    }

    async Task IMiniLcmWriteApi.MarkCommentThreadRead(Guid threadId)
    {
        await _api.MarkCommentThreadRead(threadId);
        NotifyReadStatusChanged();
    }

    async Task<Guid[]> IMiniLcmWriteApi.MarkAllCommentsRead()
    {
        var commentIds = await _api.MarkAllCommentsRead();
        NotifyCommentsChanged();
        return commentIds;
    }

    async Task IMiniLcmWriteApi.MarkCommentsUnread(Guid[] commentIds)
    {
        await _api.MarkCommentsUnread(commentIds);
        NotifyCommentsChanged();
    }

    async Task<int> IMiniLcmWriteApi.MarkReviewed(IReadOnlyCollection<CheckedEntry> entries)
    {
        var marked = await _api.MarkReviewed(entries);
        NotifyEntriesChanged([.. entries.Select(e => e.EntryId)]);
        return marked;
    }

    async Task IMiniLcmWriteApi.RemoveReviewMark(Guid entryId)
    {
        await _api.RemoveReviewMark(entryId);
        NotifyEntryChanged(entryId);
    }

    void IDisposable.Dispose()
    {
    }
}
