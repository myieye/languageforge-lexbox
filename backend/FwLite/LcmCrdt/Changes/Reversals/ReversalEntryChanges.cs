using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Reversals;

// Lab prototype: none of these change types ever ship.

public class CreateReversalEntryChange(Guid entityId, string writingSystem, MultiString form, Guid? parentId = null,
    double order = 0, Guid[]? senseIds = null, bool keepsDeletedSenses = false)
    : CreateChange<ReversalEntry>(entityId), ISelfNamedType<CreateReversalEntryChange>
{
    public string WritingSystem { get; } = writingSystem;
    public MultiString Form { get; } = form;
    public Guid? ParentId { get; } = parentId;
    public double Order { get; } = order;
    public Guid[] SenseIds { get; } = senseIds ?? [];
    public bool KeepsDeletedSenses { get; } = keepsDeletedSenses;

    public override async ValueTask<ReversalEntry> NewEntity(Commit commit, IChangeContext context)
    {
        var entry = new ReversalEntry
        {
            Id = EntityId,
            WritingSystem = WritingSystem,
            Form = Form.Copy(),
            ParentId = ParentId,
            Order = Order,
            KeepsDeletedSenses = KeepsDeletedSenses,
        };
        foreach (var senseId in SenseIds.Distinct())
        {
            if (KeepsDeletedSenses || !await context.IsObjectDeleted(senseId)) entry.SenseIds.Add(senseId);
        }
        if (ParentId is { } parent && await context.IsObjectDeleted(parent)) entry.DeletedAt = commit.DateTime;
        return entry;
    }
}

public class AddReversalSenseChange(Guid entityId, Guid senseId) : EditChange<ReversalEntry>(entityId), ISelfNamedType<AddReversalSenseChange>
{
    public Guid SenseId { get; } = senseId;

    public override async ValueTask ApplyChange(ReversalEntry entity, IChangeContext context)
    {
        if (entity.SenseIds.Contains(SenseId)) return;
        if (!entity.KeepsDeletedSenses && await context.IsObjectDeleted(SenseId)) return;
        entity.SenseIds.Add(SenseId);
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

public class MoveReversalEntryChange(Guid entityId, Guid? parentId, double order) : EditChange<ReversalEntry>(entityId), ISelfNamedType<MoveReversalEntryChange>
{
    public Guid? ParentId { get; } = parentId;
    public double Order { get; } = order;

    public override async ValueTask ApplyChange(ReversalEntry entity, IChangeContext context)
    {
        // a move that would close a loop, or that goes under a deleted entry, does nothing
        for (var above = ParentId; above is { } id;)
        {
            if (id == EntityId || await context.GetCurrent<ReversalEntry>(id) is not { DeletedAt: null } parent) return;
            above = parent.ParentId;
        }
        entity.ParentId = ParentId;
        entity.Order = Order;
    }
}
