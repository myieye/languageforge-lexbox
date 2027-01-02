using FwLiteShared.Events;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using LcmCrdt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
using MiniLcm.Project;
using MiniLcm.Wrappers;
using Moq;

namespace FwLiteShared.Tests.Services;

public class TurnOnAudioRoleTests : IDisposable
{
    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-turn-on-audio-").FullName;
    private readonly ServiceProvider _services;

    public TurnOnAudioRoleTests()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddLcmCrdtClient()
            .AddSingleton(Mock.Of<IServerHttpClientProvider>())
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .BuildServiceProvider();
    }

    public void Dispose()
    {
        _services.Dispose();
        Directory.Delete(_projectPath, recursive: true);
    }

    [Theory]
    [InlineData(UserProjectRole.Manager, true)]
    [InlineData(UserProjectRole.Editor, false)]
    [InlineData(UserProjectRole.EditorLite, false)]
    [InlineData(UserProjectRole.Commenter, false)]
    [InlineData(UserProjectRole.Observer, false)]
    [InlineData(UserProjectRole.Unknown, false)]
    public async Task OnlyManagersCanTurnOnAudio(UserProjectRole role, bool allowed)
    {
        await using var scope = _services.CreateAsyncScope();
        var project = await scope.ServiceProvider.GetRequiredService<CrdtProjectsService>().CreateProject(new("audio-role", "audio-role"));
        var api = await scope.ServiceProvider.OpenCrdtProject(project);
        await api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(), WsId = "en", Type = WritingSystemType.Vernacular, Name = "English", Abbreviation = "Eng", Font = "",
        });
        await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().UpdateUserRole(role);
        var before = (await api.GetWritingSystems()).Vernacular;
        var bus = new ProjectEventBus(new GlobalEventBus(NullLogger<GlobalEventBus>.Instance), NullLogger<ProjectEventBus>.Instance);
        using var jsApi = new MiniLcmJsInvokable(api, Mock.Of<IBackgroundSyncService>(), project, NullLogger<MiniLcmJsInvokable>.Instance,
            new MiniLcmApiNotifyWrapperFactory(bus), scope.ServiceProvider.GetRequiredService<MiniLcmApiUserFacingWrappers>(),
            new ProjectSaveQueue(NullLogger<ProjectSaveQueue>.Instance), scope.ServiceProvider.GetRequiredService<CurrentAuthorService>(),
            Options.Create(new FwLiteConfig()));
        var audio = (await jsApi.GetMissingAudioWritingSystems()).Single();

        var turnOn = () => jsApi.TurnOnAudio(audio.WsId);

        if (allowed) await turnOn();
        else await turnOn.Should().ThrowAsync<UnauthorizedAccessException>();
        (await api.GetWritingSystems()).Vernacular.Should().HaveCount(before.Length + (allowed ? 1 : 0));
    }
}
