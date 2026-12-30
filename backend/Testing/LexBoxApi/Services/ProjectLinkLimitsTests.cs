using LexBoxApi.Services.ProjectLinks;

namespace Testing.LexBoxApi.Services;

public class ProjectLinkLimitsTests
{
    [Fact]
    public async Task TriesComeBackAfterAWhile()
    {
        using var limits = new ProjectLinkLimits(TimeSpan.FromMilliseconds(500));
        var person = Guid.NewGuid();
        while (limits.AllowsPerson(person)) { }

        await Task.Delay(1000);

        limits.AllowsPerson(person).Should().BeTrue();
    }

    [Fact]
    public void PeopleAndLinksAreCountedApart()
    {
        using var limits = new ProjectLinkLimits(TimeSpan.FromDays(1));
        var id = Guid.NewGuid();
        for (var i = 0; i < ProjectLinkLimits.TriesPerPerson; i++) limits.AllowsPerson(id).Should().BeTrue();

        limits.AllowsPerson(id).Should().BeFalse();
        limits.AllowsPerson(Guid.NewGuid()).Should().BeTrue();
        limits.AllowsWithoutLogin(id).Should().BeTrue();
    }
}
