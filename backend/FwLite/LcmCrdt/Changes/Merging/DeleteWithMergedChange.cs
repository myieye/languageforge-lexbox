using System.Text.Json.Serialization;
using LcmCrdt.Changes.Dynamic;
using SIL.Harmony.Changes;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Merging;

/// <summary>
/// Deletes an entry or sense that others were merged into, by somebody who knew that. Other merges into it are undone,
/// as all are after an ordinary <see cref="DeleteChange{T}"/>, see <see cref="MergeReactions"/>.
/// </summary>
/// <param name="included">what was merged into it, and into the senses of an entry, directly or through others, as far as the author knew</param>
public class DeleteWithMergedChange<T>(Guid entityId, Guid[] included) : DeleteChange<T>(entityId), IPolyType
    where T : class, IMergeable
{
    public static new string TypeName => "DeleteWithMerged:" + typeof(T).Name;

    public Guid[] Included { get; } = included;
}
