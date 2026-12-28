using LcmCrdt.Changes.Dynamic;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Merging;

/// <summary>
/// What is stored inside a merged entry or sense goes to the one it was merged into, when it is merged and whenever it changes later:
/// whoever changed it didn't know about the merge.
/// </summary>
public static class MergeReactions
{
    public static void Register(ReactionBuilder reactions)
    {
        reactions
            .On<Entry>("merged-entry-lists", order: 20, Changed)
            .On<Sense>("merged-sense-lists", order: 20, Changed);
    }

    private static ValueTask Changed<T>(T? before, T after, IChangeContext context) where T : class, IMergeable
    {
        if (after.Merged is not { } merged) return ValueTask.CompletedTask;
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
