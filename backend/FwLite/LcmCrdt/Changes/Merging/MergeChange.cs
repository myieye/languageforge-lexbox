using System.Text.Json.Serialization;
using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Merging;

/// <summary>
/// Merges an entry or sense into another one: what points at it goes there, and it is deleted. It remembers where it went, so that
/// what comes later follows (<see cref="Merges.FollowMerges(IChangeContext, Guid)"/>), and what it moved, for <see cref="UndoMergeChange{T}"/>.
/// What is stored inside it goes along through <see cref="MergeReactions"/>.
/// </summary>
/// <remarks>
/// Does nothing at all when the other one is gone. Also when that was merged itself, because the texts chosen for the result are for it.
/// Nor when links through other entries would then make a loop. Nor when something was merged into it that the author didn't know, or into the
/// other one and the author chose a text for that: somebody chose texts then that have what the author's texts for the result lack.
/// In all these cases the two stay as they are and can be merged again.
/// </remarks>
/// <param name="combinedSenses">only for entries: senses of the two that become part of another sense of the two, when the entries are merged</param>
/// <param name="included">
/// what was merged into the two, and into the senses of <paramref name="combinedSenses"/> and <paramref name="edits"/>, directly or through others,
/// as far as the author knew
/// </param>
/// <param name="edits">
/// what gives the one that stays the texts chosen for the result. Applied when the two are merged, also when somebody else did that before.
/// Those of a sense that others become part of depend on that instead. Those of any other sense aren't applied if something was merged into it that the author didn't know
/// </param>
/// <param name="seenCommits">
/// the commits that edited any of those entries and senses, as far as the author had them and their app could read them completely. The merge itself doesn't need them:
/// they tell a text that the author left out from one that arrived too late for them. They say nothing about any other entry or sense.
/// Without them, or for a commit that isn't among them, the author hadn't seen it
/// </param>
public class MergeChange<T>(Guid entityId, Guid intoId, CombinedSense[]? combinedSenses = null, Guid[]? included = null, IChange[]? edits = null, Guid[]? seenCommits = null) : EditChange<T>(entityId), IPolyType
    where T : class, IMergeable
{
    public static string TypeName => "Merge:" + typeof(T).Name;

    public Guid IntoId { get; } = intoId;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CombinedSense[]? CombinedSenses { get; } = combinedSenses is { Length: > 0 } ? combinedSenses : null;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? Included { get; } = included is { Length: > 0 } ? included : null;
    /// <inheritdoc cref="Merges.Readable"/>
    [JsonConverter(typeof(EditsJsonConverter)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IChange[]? Edits { get; } = Merges.Readable(edits);
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid[]? SeenCommits { get; } = seenCommits is { Length: > 0 } ? seenCommits : null;

    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (IntoId == EntityId) return;
        // Somebody else merged the two already, either way round, and may not have combined these senses
        if (await context.FollowMerges(EntityId) == await context.FollowMerges(IntoId)) await CombineSenses(context);
        if (await context.GetSnapshot(IntoId) is not { Entity.DbObject: T into }) return;
        var lacksTexts = Edits?.Any(e => e.EntityId == IntoId) is true && await context.HasOtherMergesThan(into, Included, EntityId);
        if (entity.DeletedAt is not null)
        {
            if (entity.Merged?.IntoId == IntoId) await ApplyEdits(context);
            return;
        }
        if (into.DeletedAt is not null || lacksTexts || await context.HasOtherMergesThan(entity, Included, EntityId)) return;
        if (await context.AreLinkedThroughOthers(EntityId, IntoId)) return;

        // First, so that they are part of others already when the rest moves
        await CombineSenses(context);
        var moved = await MoveContents(context);
        entity.DeletedAt = context.Commit.DateTime;
        entity.Merged = new(IntoId, context.Commit.Id, moved);
        await ApplyEdits(context);
    }

    private ValueTask ApplyEdits(IChangeContext context) =>
        context.EmitEdits(Edits?.Where(e => CombinedSenses?.Any(c => c.IntoId == e.EntityId) is not true), Included, EntityId);

    /// <summary>How many objects are still on their way to the same one. Only set on emitted changes</summary>
    private int _comingFirst;

    /// <summary>All of these are applied before anything that the first one moves, so each has to leave room for the ones before it</summary>
    private async ValueTask CombineSenses(IChangeContext context)
    {
        Dictionary<Guid, int> coming = [];
        Guid[] included = [.. Included ?? [], .. CombinedSenses?.Select(c => c.SenseId) ?? []];
        foreach (var (senseId, senseIntoId) in CombinedSenses ?? [])
        {
            var comingFirst = coming.GetValueOrDefault(senseIntoId);
            var edits = Edits?.Where(e => e.EntityId == senseIntoId).ToArray();
            context.Emit(new MergeChange<Sense>(senseId, senseIntoId, included: included, edits: edits) { _comingFirst = comingFirst });
            coming[senseIntoId] = comingFirst + await context.GetObjectsReferencing(senseId).OfType<ExampleSentence>().CountAsync();
        }
    }

    private async ValueTask<MovedByMerge[]> MoveContents(IChangeContext context)
    {
        List<MovedByMerge> moved = [];
        var contents = await context.GetObjectsReferencing(EntityId).ToArrayAsync();
        var existing = await context.GetObjectsReferencing(IntoId).ToArrayAsync();
        MoveOrdered<Sense>((_, _) => true);
        MoveOrdered<ExampleSentence>((_, _) => true);
        MoveOrdered<ComplexFormComponent>((c, id) => c.ComplexFormEntryId == id);
        foreach (var link in contents)
        {
            if (link is ComplexFormComponent c && c.ComplexFormEntryId != EntityId) Move(c, new(c.Id, IsTarget: true), c.ComponentSenseId ?? c.ComponentEntryId);
            if (link is Variant v) Move(v, new(v.Id, IsTarget: v.VariantEntryId != EntityId), v.VariantEntryId == EntityId ? EntityId : v.Ends().TargetId);
        }
        // Harmony doesn't know a thread's subject as a reference
        await foreach (var thread in context.GetObjectsOfType<CommentThread>().Where(t => t.SubjectId == EntityId))
            Move(thread, new(thread.Id), EntityId);
        return [.. moved];

        // After what the other one has already
        void MoveOrdered<TObject>(Func<TObject, Guid, bool> isInside) where TObject : class, IObjectWithId, IOrderableNoId
        {
            var order = existing.OfType<TObject>().Where(o => isInside(o, IntoId)).Select(o => o.Order).DefaultIfEmpty().Max() + _comingFirst;
            foreach (var o in contents.OfType<TObject>().Where(o => isInside(o, EntityId)).OrderBy(o => o.Order).ThenBy(o => o.Id))
                Move(o, new(o.Id, o.Order), EntityId, ++order);
        }

        void Move(IObjectWithId o, MovedByMerge record, Guid end, double? newOrder = null)
        {
            // A link to a sense only follows that sense. It is refreshed here, before the delete would take it along, but an undo has nothing to do
            if (end == EntityId) moved.Add(record);
            context.Emit(FollowMergesChange.For(o, newOrder));
        }
    }
}

public record CombinedSense(Guid SenseId, Guid IntoId);
