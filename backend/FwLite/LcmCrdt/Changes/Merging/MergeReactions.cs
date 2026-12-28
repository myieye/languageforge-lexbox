using LcmCrdt.Changes.Dynamic;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Merging;

/// <summary>
/// What is stored inside a merged entry or sense goes to the one it was merged into, when it is merged and whenever it changes later:
/// whoever changed it didn't know about the merge. When it comes back, however that happens, what it has goes from there again:
/// FieldWorks refuses a picture that is in two senses.
/// </summary>
public static class MergeReactions
{
    public static void Register(ReactionBuilder reactions)
    {
        reactions
            .On<Entry>("merged-entry-lists", order: 20, Changed)
            .On<Sense>("merged-sense-lists", order: 20, Changed)
            .On<Entry>("keep-merged-entry", order: 30, Deleted)
            .On<Sense>("keep-merged-sense", order: 30, Deleted);
    }

    /// <summary>
    /// Who has an app from before merging sees both words, and may delete the one that has everything by now as a duplicate.
    /// That one comes back, or both would be gone.
    /// </summary>
    private static ValueTask Deleted<T>(T? before, T after, IChangeContext context) where T : class, IMergeable
    {
        if (before is { DeletedAt: null } && after is { DeletedAt: not null, Merged: null, MergedHere.Length: > 0 }
            && context.AuthoredModelVersion() < LcmCrdtKernel.MergeModelVersion)
            context.Emit(FollowMergesChange.For(after, deletedAt: after.DeletedAt));
        return ValueTask.CompletedTask;
    }

    private static ValueTask Changed<T>(T? before, T after, IChangeContext context) where T : class, IMergeable
    {
        if (after.Merged is not { } merged)
        {
            if (before?.Merged is { } ended) context.Emit(new PassOnMergedChange<T>(ended.IntoId, after, null));
            return ValueTask.CompletedTask;
        }
        if (before?.Merged is null) before = null;
        if (before is null || !CopiedDataReactions.SameData(Lists(before), Lists(after)))
            context.Emit(new PassOnMergedChange<T>(merged.IntoId, before, after));
        return ValueTask.CompletedTask;
    }

    private static object Lists(IMergeable merged) => merged switch
    {
        Entry entry => new { Ids = entry.PublishIn.Select(p => p.Id).Concat(entry.ComplexFormTypes.Select(t => t.Id)), entry.FromMerged },
        Sense sense => new { Ids = sense.SemanticDomains.Select(d => d.Id), sense.Pictures, sense.FromMerged },
        _ => throw new NotSupportedException($"{merged.GetType().Name} can't be merged")
    };
}
