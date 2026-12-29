using MiniLcm.Culture;

namespace MiniLcm.Tests;

public class ReversalIndexReaderTests
{
    /// <summary>The change types prevent loops, but a list that hangs or hides entries would be worse than an odd one</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("below")]
    public void EntriesInALoopOfParentsAreShown(string? query)
    {
        var a = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = { { "en", "loop" } } };
        var b = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = { { "en", "loop" } }, ParentId = a.Id };
        a.ParentId = b.Id;
        var below = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = { { "en", "below" } }, ParentId = b.Id };
        ReversalEntry[] entries = [a, b, below];

        var ids = ReversalIndexReader.Find([.. entries.Select(e => new ReversalIndexReader.Node(e.Id, e.ParentId, e.Form))], "en", StringComparer.Ordinal, query, false);
        var rows = ReversalIndexReader.ToRows(ids, entries, new Dictionary<Guid, ReversalWord>(), "en");

        rows.SelectMany(WithSubentries).Should().Contain([a.Id, b.Id, below.Id]);

        static IEnumerable<Guid> WithSubentries(ReversalIndexRow row) => row.Subentries.SelectMany(WithSubentries).Prepend(row.Id);
    }
}
