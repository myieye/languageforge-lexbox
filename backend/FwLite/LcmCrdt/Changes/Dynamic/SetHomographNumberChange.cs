using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>Moves an entry up or down because of another one, see <see cref="HomographReactions"/>. A dynamic change, never authored or stored.</summary>
public class SetHomographNumberChange(Guid entityId, int number) : EditChange<Entry>(entityId)
{
    public override ValueTask ApplyChange(Entry entity, IChangeContext context)
    {
        entity.HomographNumber = number;
        return ValueTask.CompletedTask;
    }
}
