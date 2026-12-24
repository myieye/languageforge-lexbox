using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>Experiment, never to be merged. Sets a field that lives on the entry itself</summary>
public class SetReviewStateChange(Guid entityId, string? reviewState) : EditChange<Entry>(entityId), ISelfNamedType<SetReviewStateChange>
{
    public string? ReviewState { get; } = reviewState;

    public override ValueTask ApplyChange(Entry entity, IChangeContext context)
    {
        entity.ReviewState = ReviewState;
        return ValueTask.CompletedTask;
    }
}
