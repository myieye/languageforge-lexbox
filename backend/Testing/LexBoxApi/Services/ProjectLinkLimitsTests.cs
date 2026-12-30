using LexBoxApi.Auth;
using LexBoxApi.Config;
using LexBoxApi.Services.ProjectLinks;
using Microsoft.Extensions.Options;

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

    [Fact]
    public async Task AMadeUpKeyIsNotCountedSoItTakesNoMemory()
    {
        // without limits and without a database, because neither may be used
        var service = new ProjectLinkService(null!, new ProjectLinkKeys(Options.Create(JwtOptions.TestingOptions)), null!,
            Options.Create(new ProjectLinksConfig { Enabled = true }));

        (await service.OpenLink("made up", null)).Answer.Should().Be(ProjectLinkAnswer.LinkNotFound);
        (await service.Join("made up", Guid.NewGuid())).Should().Be(ProjectLinkAnswer.LinkNotFound);
    }
}
