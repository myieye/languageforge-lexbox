using MiniLcm.Culture;

namespace MiniLcm.Tests;

public class ReversalIndexReaderTests
{
    /// <summary>Such scripts, here Adlam, take two chars for each letter</summary>
    [Fact]
    public void AMatchAfterALetterOutsideTheBasicPlaneIsNotTheStartOfAWord()
    {
        const string query = "\U0001E924\U0001E925";
        var inside = new ReversalIndexReader.Node(Guid.NewGuid(), null, new() { { "ff", "\U0001E922" + query } });
        var start = new ReversalIndexReader.Node(Guid.NewGuid(), null, new() { { "ff", "\U0001E943 " + query } });

        ReversalIndexReader.Find([inside, start], "ff", StringComparer.Ordinal, query, false).Should().Equal(start.Id, inside.Id);
    }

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
