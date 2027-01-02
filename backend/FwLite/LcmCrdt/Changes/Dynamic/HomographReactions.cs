using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Numbers homographs the way LibLCM does, on the same occasions: when an entry joins or leaves the ones with its headword.
/// It isn't a repair: numbers that are wrong for another reason stay until then, and FieldWorks corrects them in a sync.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>FieldWorks users can choose the order,</b> so a number that somebody wrote is taken as it is, and later renumbering keeps that order.
/// Only the sync writes numbers, for all homographs at once.</item>
/// <item><b>What was authored before <see cref="LcmCrdtKernel.HomographsModelVersion"/> replays as it did,</b>
/// or the upgrade would change numbers that both sides agreed on.</item>
/// <item><b>Another default vernacular writing system</b> changes no numbers, as in LibLCM. FieldWorks asks its user, and the answer arrives as written numbers.</item>
/// </list>
/// </remarks>
public static class HomographReactions
{
    public static void Register(ReactionBuilder reactions)
    {
        reactions.On<Entry>("homograph-numbers", order: 15, EntryChanged);
    }

    private static async ValueTask EntryChanged(Entry? before, Entry after, IChangeContext context)
    {
        // A new one emits its change itself, unless it has a number: see CreateEntryChange
        if (before is null || context.AuthoredModelVersion() < LcmCrdtKernel.HomographsModelVersion) return;
        var isLive = after.DeletedAt is null;
        if (before.DeletedAt is not null)
        {
            if (isLive) context.Emit(new NumberHomographChange(after.Id, after.HomographNumber));
            return;
        }

        if (isLive && (HomographGroup.HasSameForms(before, after) || await HomographGroup.IsSame(before, after, context))) return;
        HomographGroup.EmitInOrder(await HomographGroup.GetOthers(before, context), context);
        if (isLive && before.HomographNumber == after.HomographNumber) context.Emit(new NumberHomographChange(after.Id));
    }
}
