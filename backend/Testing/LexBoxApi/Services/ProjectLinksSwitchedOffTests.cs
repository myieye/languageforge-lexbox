using LexBoxApi.Auth;
using LexBoxApi.Config;
using LexBoxApi.Controllers;
using LexBoxApi.Services.ProjectLinks;
using LexCore.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Testing.LexBoxApi.Services;

public class ProjectLinksSwitchedOffTests
{
    private static readonly ProjectLinkKeys Keys = new(Options.Create(JwtOptions.TestingOptions));
    // no database: when switched off, nothing may even look there
    private readonly ProjectLinkService _service = new(null!, Keys, Options.Create(new ProjectLinksConfig()));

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
        await _service.Invoking(s => s.TurnLink(Guid.NewGuid(), Guid.NewGuid(), true)).Should().ThrowAsync<NotFoundException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheApiIsNotFoundUnlessSwitchedOn(bool enabled)
    {
        var services = new ServiceCollection()
            .AddSingleton(Options.Create(new ProjectLinksConfig { Enabled = enabled })).BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        var context = new ActionExecutingContext(
            new ActionContext(httpContext, new RouteData(), new ActionDescriptor()), [], new Dictionary<string, object?>(), null!);

        new ProjectLinksEnabledAttribute().OnActionExecuting(context);

        if (enabled) context.Result.Should().BeNull();
        else context.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public void AKeyIsNeverPartOfALogMessage()
    {
        var key = Keys.Create(Guid.NewGuid());
        new ProjectLinkController.KeyInput(key).ToString().Should().NotContain(key);
        new ManagedProjectLink(Guid.NewGuid(), key, default, default, 1, 0, 0, false, false, false).ToString().Should().NotContain(key);
    }
}
