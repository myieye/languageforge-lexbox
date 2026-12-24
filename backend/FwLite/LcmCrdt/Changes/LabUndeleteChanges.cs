using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

// Experiment, never to be merged. Stand-ins for the restore of a deleted entry on claude/restore-entry, which
// undeletes each object and leaves its content alone.
public class LabUndeleteEntryChange(Guid entityId) : EditChange<Entry>(entityId), ISelfNamedType<LabUndeleteEntryChange>
{
    public override ValueTask ApplyChange(Entry entity, IChangeContext context)
    {
        entity.DeletedAt = null;
        return ValueTask.CompletedTask;
    }
}

public class LabUndeleteSenseChange(Guid entityId) : EditChange<Sense>(entityId), ISelfNamedType<LabUndeleteSenseChange>
{
    public override ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        entity.DeletedAt = null;
        return ValueTask.CompletedTask;
    }
}
