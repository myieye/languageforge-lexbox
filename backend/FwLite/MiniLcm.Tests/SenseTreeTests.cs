using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

public class SenseTreeTests
{
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Dictionary<char, Guid> _ids = "abcdex".ToDictionary(c => c, _ => Guid.NewGuid());

    /// <param name="fieldWorks">each sense with the one above it, "-" for none</param>
    /// <param name="lite">the order of the list, without what was deleted there</param>
    [Theory]
    [InlineData("a- ba cb da x-", "acdx", "acdx", "cd")] // b is deleted
    [InlineData("a- ba cb dc ea x-", "adex", "adex", "de")] // b and c are deleted
    [InlineData("a- ba cb da x-", "bcdx", "bcdx", "c")] // a is deleted
    [InlineData("a- ba cb da x-", "axbcd", "abcdx", "bcd")] // x was moved
    public void ASubsenseGoesToTheNearestSenseAboveItThatIsLeft(string fieldWorks, string lite, string arranged, string subsenses)
    {
        var tree = new SenseTree([Entry(fieldWorks.Split(' ').Select(s => (s[0], s[1])))]);
        var entry = Entry(lite.Select(c => (c, '-')));

        Letters(tree.Arrange(entry).Select(s => s.Id)).Should().Be(arranged);
        Letters(tree.Subsenses(entry)).Order().Should().Equal(subsenses);
    }

    private Entry Entry(IEnumerable<(char Sense, char Parent)> senses) => new()
    {
        Id = _entryId,
        Senses = [.. senses.Select(s => new Sense { Id = _ids[s.Sense], ParentSenseId = s.Parent == '-' ? null : _ids[s.Parent] })],
    };

    private string Letters(IEnumerable<Guid> ids) => string.Concat(ids.Select(id => _ids.Single(l => l.Value == id).Key));
}
