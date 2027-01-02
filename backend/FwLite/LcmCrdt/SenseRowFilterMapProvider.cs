using System.Linq.Expressions;
using MiniLcm.Filtering;

namespace LcmCrdt;

/// <summary>An entry joined with one of its senses, or with none if it has none.</summary>
internal class SenseRow
{
    public required Entry Entry { get; init; }
    public Sense? Sense { get; init; }
    /// <summary>Only <see cref="Sense"/>, for filtering the row like an entry.</summary>
    public required List<Sense> Senses { get; init; }
    /// <summary>In the sort writing system, empty when missing.</summary>
    public required string Gloss { get; init; }
}

internal class SenseRowFilterMapProvider() : SenseRowFilterMapProvider<Entry, SenseRow>(
    new EntryFilterMapProvider(),
    row => row.Entry,
    nameof(Entry.Senses),
    (Expression<Func<SenseRow, List<Sense>>>)(row => row.Senses))
{
    // linq2db can compare an association with null, but not a list in its place
    public override Expression<Func<SenseRow, object?>> EntrySenses => row => row.Sense;
}
