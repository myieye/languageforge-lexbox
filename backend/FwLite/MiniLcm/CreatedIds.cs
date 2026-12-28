using MiniLcm.Exceptions;
using MiniLcm.Models;

namespace MiniLcm;

public static class CreatedIds
{
    /// <summary>
    /// The ids a create of <paramref name="entry"/> assigns: its own and those of its senses and example sentences.
    /// Empty ids are left out, the create generates those.
    /// </summary>
    /// <exception cref="DuplicateObjectException">The same id is given twice.</exception>
    public static IReadOnlyCollection<Guid> Of(Entry entry) => Unique([entry.Id, .. entry.Senses.SelectMany(WithExamples)]);

    /// <summary>The ids a create of <paramref name="sense"/> assigns: its own and those of its example sentences.</summary>
    /// <exception cref="DuplicateObjectException">The same id is given twice.</exception>
    public static IReadOnlyCollection<Guid> Of(Sense sense) => Unique(WithExamples(sense));

    private static IEnumerable<Guid> WithExamples(Sense sense) => [sense.Id, .. sense.ExampleSentences.Select(e => e.Id)];

    private static HashSet<Guid> Unique(IEnumerable<Guid> ids)
    {
        var unique = new HashSet<Guid>();
        foreach (var id in ids)
        {
            if (id != Guid.Empty && !unique.Add(id)) throw new DuplicateObjectException($"Id {id} is given to more than one object");
        }
        return unique;
    }
}
