using System.Diagnostics.CodeAnalysis;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Utils;

/// <summary>A commit with a chosen time, as if another client made it</summary>
public class SyncedCommit : Commit
{
    [SetsRequiredMembers]
    private SyncedCommit(Guid id, HybridDateTime hybridDateTime) : base(id, hybridDateTime)
    {
        HybridDateTime = hybridDateTime;
    }

    public static SyncedCommit Create(DateTimeOffset time, params IChange[] changes) => Create(new HybridDateTime(time, 0), changes);

    public static SyncedCommit Create(HybridDateTime time, params IChange[] changes)
    {
        var id = Guid.NewGuid();
        return new SyncedCommit(id, time)
        {
            ClientId = Guid.NewGuid(),
            ChangeEntities =
            [
                ..changes.Select((change, i) => new ChangeEntity<IChange>
                {
                    Index = i, CommitId = id, EntityId = change.EntityId, Change = change
                })
            ]
        };
    }
}
