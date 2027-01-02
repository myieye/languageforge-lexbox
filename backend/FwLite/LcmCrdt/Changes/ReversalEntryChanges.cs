using System.Text.Json.Serialization;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>On a deleted entry this brings it back, exactly as given here</summary>
[method: JsonConstructor]
public class CreateReversalEntryChange(
    Guid entityId,
    WritingSystemId writingSystem,
    MultiString? form,
    Guid? parentId,
    double order,
    Guid? partOfSpeechId,
    List<Guid>? senseIds) : CreateChange<ReversalEntry>(entityId), ISelfNamedType<CreateReversalEntryChange>
{
    public CreateReversalEntryChange(ReversalEntry entry) : this(entry.Id, entry.WritingSystem, entry.Form, entry.ParentId, entry.Order, entry.PartOfSpeechId, entry.SenseIds)
    {
    }

    public WritingSystemId WritingSystem { get; } = writingSystem;
    public MultiString? Form { get; } = form;
    public Guid? ParentId { get; } = parentId;
    public double Order { get; } = order;
    public Guid? PartOfSpeechId { get; } = partOfSpeechId;
    public List<Guid>? SenseIds { get; } = senseIds;

    public override async ValueTask<ReversalEntry> NewEntity(Commit commit, IChangeContext context)
    {
        return new ReversalEntry
        {
            Id = EntityId,
            WritingSystem = WritingSystem,
            Form = Form?.Copy() ?? [],
            // The parent can be below this entry, when this one was deleted before
            ParentId = await context.WouldMakeReversalLoop(EntityId, ParentId) ? null : ParentId,
            Order = Order,
            PartOfSpeechId = PartOfSpeechId,
            SenseIds = [.. (SenseIds ?? []).Distinct()],
        };
    }
}

/// <summary>Does nothing if it would put the entry below itself. Only sets the parent, the order is another change</summary>
public class SetReversalEntryParentChange(Guid entityId, Guid? parentId) : EditChange<ReversalEntry>(entityId), IPolyType
{
    // Named like SetOrderChange, so that this can become a generic class when other objects get parents
    public static string TypeName => "SetParentChange:" + nameof(ReversalEntry);

    public Guid? ParentId { get; } = parentId;

    public override async ValueTask ApplyChange(ReversalEntry entity, IChangeContext context)
    {
        if (await context.WouldMakeReversalLoop(EntityId, ParentId)) return;
        entity.ParentId = ParentId;
    }
}

/// <summary>Does nothing if the sense is there already, also when it is deleted. Such a sense keeps its place for when it is restored</summary>
/// <param name="afterSenseId">Null puts the sense first. If that sense isn't there any more, it goes last</param>
public class AddReversalSenseChange(Guid entityId, Guid senseId, Guid? afterSenseId) : EditChange<ReversalEntry>(entityId), ISelfNamedType<AddReversalSenseChange>
{
    public Guid SenseId { get; } = senseId;
    public Guid? AfterSenseId { get; } = afterSenseId;

    public override ValueTask ApplyChange(ReversalEntry entity, IChangeContext context)
    {
        if (entity.SenseIds.Contains(SenseId)) return ValueTask.CompletedTask;
        var previous = AfterSenseId is { } after ? entity.SenseIds.IndexOf(after) : -1;
        if (AfterSenseId is not null && previous < 0) entity.SenseIds.Add(SenseId);
        else entity.SenseIds.Insert(previous + 1, SenseId);
        return ValueTask.CompletedTask;
    }
}

public class RemoveReversalSenseChange(Guid entityId, Guid senseId) : EditChange<ReversalEntry>(entityId), ISelfNamedType<RemoveReversalSenseChange>
{
    public Guid SenseId { get; } = senseId;

    public override ValueTask ApplyChange(ReversalEntry entity, IChangeContext context)
    {
        entity.SenseIds.Remove(SenseId);
        return ValueTask.CompletedTask;
    }
}

internal static class ReversalEntryChangeContext
{
    /// <summary>
    /// Follows the stored parents, also those of deleted entries: they can come back, and would close the loop then.
    /// Also true below a loop that is there already.
    /// </summary>
    public static async ValueTask<bool> WouldMakeReversalLoop(this IChangeContext context, Guid entryId, Guid? parentId)
    {
        HashSet<Guid> visited = [entryId];
        while (parentId is { } id)
        {
            if (!visited.Add(id)) return true;
            parentId = ((await context.GetSnapshot(id))?.Entity.DbObject as ReversalEntry)?.ParentId;
        }
        return false;
    }
}
