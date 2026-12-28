using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Gives an entry its number among the homographs it just joined. As in LibLCM, that is the first free one, and one that was alone becomes the first.
/// A dynamic change, never authored or stored.
/// </summary>
/// <param name="place">
/// The number a restored entry had when it was deleted, or 0. It goes back there and the later ones move up again, so an undo of a delete or merge
/// leaves nothing behind.
/// </param>
public class NumberHomographChange(Guid entityId, int place = 0) : EditChange<Entry>(entityId)
{
    public override async ValueTask ApplyChange(Entry entity, IChangeContext context)
    {
        var others = await HomographGroup.Of(entity, context) is { } group ? await group.GetOthers(entity.Id, context) : [];
        // Not a list without gaps when FieldWorks' numbers are still arriving, or were wrong before. LibLCM's CorrectHomographNumbers
        // fills a gap, and if that isn't enough it numbers all of them in their order
        int[] numbers = others is [{ HomographNumber: 0 }] ? [1] : [.. others.Select(o => o.HomographNumber)];
        var number = place == 0 ? HomographGroup.FirstFree(numbers.ToHashSet()) : place;
        var index = numbers.TakeWhile(n => n < number).Count();
        entity.HomographNumber = others.Length == 0 ? 0 : index + 1;
        HomographGroup.EmitInOrder([.. others[..index], entity, .. others[index..]], context);
    }
}
