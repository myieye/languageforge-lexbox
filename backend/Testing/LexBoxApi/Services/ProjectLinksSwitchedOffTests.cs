using LexBoxApi.Auth;
using LexBoxApi.Config;
using LexBoxApi.Controllers;
using LexBoxApi.Services.ProjectLinks;
using LexCore.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Testing.LexBoxApi.Services;

public class ProjectLinksSwitchedOffTests
{
    private static readonly ProjectLinkKeys Keys = new(Options.Create(JwtOptions.TestingOptions));
    // no database: when switched off, nothing may even look there
    private readonly ProjectLinkService _service = new(null!, Keys, null!, Options.Create(new ProjectLinksConfig()));

    [Fact]
    public async Task ALinkIsNotFound()
    {
        var key = Keys.Create(Guid.NewGuid());
        (await _service.OpenLink(key, Guid.NewGuid())).Should().Be(new ProjectLinkView(ProjectLinkAnswer.LinkNotFound));
        (await _service.Join(key, Guid.NewGuid())).Should().Be(ProjectLinkAnswer.LinkNotFound);
        (await _service.JoinOpenedLink(Guid.NewGuid(), Guid.NewGuid())).Should().Be(ProjectLinkAnswer.LinkNotFound);
        (await _service.GetOpenedLinks(Guid.NewGuid())).Should().BeEmpty();
    }

    [Fact]
    public async Task AManagerFindsNothing()
    {
        await _service.Invoking(s => s.GetLink(Guid.NewGuid(), Guid.NewGuid())).Should().ThrowAsync<NotFoundException>();
        await _service.Invoking(s => s.CreateLink(Guid.NewGuid(), Guid.NewGuid(), new())).Should().ThrowAsync<NotFoundException>();
        await _service.Invoking(s => s.TurnLink(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true)).Should().ThrowAsync<NotFoundException>();
        await _service.Invoking(s => s.GetWaitingPeople(Guid.NewGuid(), Guid.NewGuid())).Should().ThrowAsync<NotFoundException>();
        await _service.Invoking(s => s.Approve(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())).Should().ThrowAsync<NotFoundException>();
        await _service.Invoking(s => s.Decline(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task ManagersGetNoMail()
    {
        await new ProjectLinkMailer(null!, null!, null!, Options.Create(new ProjectLinksConfig()), NullLogger<ProjectLinkMailer>.Instance).MailManagers();
    }

    [Fact]
    public void AKeyIsNeverPartOfALogMessage()
    {
        var key = Keys.Create(Guid.NewGuid());
        new ProjectLinkController.KeyInput(key).ToString().Should().NotContain(key);
        new ManagedProjectLink(Guid.NewGuid(), key, default, default, 1, 0, 0, false, false, false).ToString().Should().NotContain(key);
    }
}
