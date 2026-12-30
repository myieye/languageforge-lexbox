namespace MiniLcm.Tests.Models;

public class SenseNumbersTests
{
    // the same cases as in sense-numbers.test.ts: "b<a" is the sense b with the parent a
    [Theory]
    [InlineData("", "")]
    [InlineData("a b c", "1 2 3")]
    [InlineData("a b<a c<b d<a e", "1 1.1 1.1.1 1.2 2")]
    // the parent was deleted, or moved below its subsense
    [InlineData("a b<x c", "1 2 3")]
    [InlineData("b<a c<b a d<a", "1 1.1 2 2.1")]
    // another sense stands between the parent and its subsense
    [InlineData("a b<a x c<a", "1 1.1 2 3")]
    // the parent was deleted, and FieldWorks will give its subsenses to the one above
    [InlineData("a b<x c<a d", "1 1.1 1.2 2")]
    [InlineData("a b<x c<b d<x e<a f", "1 1.1 1.1.1 1.2 1.3 2")]
    [InlineData("a b<a c<x d<b e<y f<a", "1 1.1 1.1.1 1.1.2 1.2 1.3")]
    // loops
    [InlineData("a<a b<c c<b", "1 2 2.1")]
    public void NumbersFollowTheTree(string senses, string expected)
    {
        var ids = new Dictionary<string, Guid>();
        var list = senses.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Split('<'))
            .Select(s => new Sense { Id = Id(s[0]), ParentSenseId = s.Length > 1 ? Id(s[1]) : null })
            .ToList();

        var numbers = SenseNumbers.Of(list);

        string.Join(" ", list.Select(s => numbers[s.Id])).Should().Be(expected);

        Guid Id(string name) => ids.TryGetValue(name, out var id) ? id : ids[name] = Guid.NewGuid();
    }
}
