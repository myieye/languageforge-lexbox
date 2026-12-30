using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>Assigns a view, or none when <paramref name="viewId"/> is null. The later one wins, whatever happened to the view.</summary>
/// <remarks>
/// Stored for ever. A later version that adds a member, such as a role, must list this type again in its model version, or devices
/// that stored the change before their update end up different. A missing member means unchanged, but <see cref="ViewId"/> is always written.
/// A lock needs a change type of its own.
/// </remarks>
/// <param name="entityId">Says for whom: <see cref="ViewAssignment.EveryoneId"/></param>
/// <param name="viewId"><see cref="ViewAssignment.ViewId"/></param>
public class SetViewAssignmentChange(Guid entityId, string? viewId) : Change<ViewAssignment>(entityId), ISelfNamedType<SetViewAssignmentChange>
{
    public string? ViewId { get; } = viewId;

    public override ValueTask<ViewAssignment> NewEntity(Commit commit, IChangeContext context) =>
        ValueTask.FromResult(new ViewAssignment { Id = EntityId, ViewId = ViewId });

    public override ValueTask ApplyChange(ViewAssignment entity, IChangeContext context)
    {
        entity.ViewId = ViewId;
        return ValueTask.CompletedTask;
    }
}
