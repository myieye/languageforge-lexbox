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
/// <item><b>FieldWorks users can choose the order,</b> so a number that somebody wrote is kept. Only the entry that has the same one moves,
/// to where the first one was. That way a new order arrives right, whatever order the sync writes its numbers in.</item>
/// <item><b>What was authored before <see cref="LcmCrdtKernel.HomographsModelVersion"/> replays as it did,</b>
/// or the upgrade would change numbers that both sides agreed on.</item>
/// <item><b>Another default vernacular writing system</b> changes no numbers, as in LibLCM. FieldWorks asks its user, and the answer arrives as written numbers.</item>
/// </list>
/// </remarks>
public static class HomographReactions
{
    public static void Register(ReactionBuilder reactions)
    {
        // before those of MergeReactions, which can bring back an entry that was just deleted
        reactions.On<Entry>("homograph-numbers", order: 15, EntryChanged);
    }

    private static async ValueTask EntryChanged(Entry? before, Entry after, IChangeContext context)
    {
        if (context.AuthoredModelVersion() < LcmCrdtKernel.HomographsModelVersion) return;
        var was = before is { DeletedAt: null } ? before : null;
        var isLive = after.DeletedAt is null;
        var isWritten = after.HomographNumber != before?.HomographNumber && !context.IsDynamic();

        if (was is null)
        {
            // A new one emits this itself, unless it has a number: see CreateEntryChange
            if (isLive && before is not null) context.Emit(new NumberHomographChange(after.Id, after.HomographNumber));
            return;
        }

        if (isLive && !isWritten && HomographGroup.HasSameForms(was, after)) return;
        var oldGroup = await HomographGroup.Of(was, context);
        var newGroup = isLive ? await HomographGroup.Of(after, context) : null;
        var hasMoved = oldGroup != newGroup;
        if (hasMoved && oldGroup is not null)
        {
            HomographGroup.EmitInOrder(await oldGroup.GetOthers(after.Id, context), context);
        }
        if (!isLive) return;
        if (isWritten) await KeepWrittenNumber(after, hasMoved ? 0 : was.HomographNumber, context);
        else if (hasMoved) context.Emit(new NumberHomographChange(after.Id));
    }

    private static async ValueTask KeepWrittenNumber(Entry entry, int previous, IChangeContext context)
    {
        if (entry.HomographNumber == 0 || await HomographGroup.Of(entry, context) is not { } group) return;
        var others = await group.GetOthers(entry.Id, context);
        var taken = others.Select(o => o.HomographNumber).Append(entry.HomographNumber).ToHashSet();
        foreach (var other in others.Where(o => o.HomographNumber == entry.HomographNumber))
        {
            var free = previous > 0 && !taken.Contains(previous) ? previous : HomographGroup.FirstFree(taken);
            taken.Add(free);
            context.Emit(new SetHomographNumberChange(other.Id, free));
        }
    }
}
