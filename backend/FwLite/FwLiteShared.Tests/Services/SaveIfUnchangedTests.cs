using FwLiteShared.Events;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using LcmCrdt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.Project;
using MiniLcm.Wrappers;
using Moq;

namespace FwLiteShared.Tests.Services;

/// <summary>Through everything that is between the viewer and the project</summary>
public class SaveIfUnchangedTests : IDisposable
{
    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-save-if-unchanged-").FullName;
    private readonly ServiceProvider _services;

    public SaveIfUnchangedTests()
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

    [Fact]
    public async Task WhatSomebodyElseChangedStays()
    {
        await using var scope = _services.CreateAsyncScope();
        var project = await scope.ServiceProvider.GetRequiredService<CrdtProjectsService>().CreateProject(new("if-unchanged", "if-unchanged"));
        var api = await scope.ServiceProvider.OpenCrdtProject(project);
        await api.CreateWritingSystem(new()
        {
            Id = Guid.NewGuid(), WsId = "en", Type = WritingSystemType.Vernacular, Name = "English", Abbreviation = "Eng", Font = "",
        });
        using var jsApi = JsApi(api, project, scope.ServiceProvider);
        // Composed, as the viewer may send it
        var seen = await api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "\u00e9t\u00e9" }, CitationForm = { ["en"] = "\u00e9t\u00e9" } });
        seen.LexemeForm["en"] = seen.CitationForm["en"] = "\u00e9t\u00e9";
        Entry With(string lexeme)
        {
            var entry = seen.Copy();
            entry.LexemeForm["en"] = lexeme;
            return entry;
        }

        (await jsApi.UpdateEntryIfUnchanged(seen, With("theirs")))!.LexemeForm["en"].Should().Be("theirs");

        (await jsApi.UpdateEntryIfUnchanged(seen, With("mine"))).Should().BeNull();
        (await jsApi.DeleteEntryIfUnchanged(seen)).Should().BeFalse();
        (await api.GetEntry(seen.Id))!.LexemeForm["en"].Should().Be("theirs");

        // Sent one after the other, as while typing: the own earlier save isn't what somebody else changed
        var first = jsApi.UpdateEntryOverNewer(seen, With("mine"));
        var second = jsApi.UpdateEntryOverNewer(With("mine"), With("mine!"));
        (await first).Replaced!.LexemeForm["en"].Should().Be("theirs");
        (await second).Replaced.Should().BeNull();
        (await second).Saved.LexemeForm["en"].Should().Be("mine!");

        // Both wrote the same
        (await jsApi.UpdateEntryOverNewer(seen, With("mine!"))).Replaced.Should().BeNull();

        (await jsApi.DeleteEntryIfUnchanged(With("mine!"))).Should().BeTrue();
        (await api.GetEntry(seen.Id)).Should().BeNull();
        await FluentActions.Awaiting(() => jsApi.UpdateEntryOverNewer(seen, With("mine"))).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AnotherChangeBetweenTheRefusalAndTheSecondSaveIsSeenToo()
    {
        var (before, own, theirs, newer) = (Create(), Create(), Create(), Create());
        var api = new Mock<IMiniLcmApi>();
        var seen = new List<Entry?>();
        api.Setup(a => a.UpdateEntry(It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<IMiniLcmApi>(), It.IsAny<Entry?>()))
            .Returns<Entry, Entry, IMiniLcmApi?, Entry?>((_, after, _, onlyIfStill) =>
            {
                seen.Add(onlyIfStill);
                return seen.Count switch
                {
                    1 => throw new ChangedMeanwhileException(theirs),
                    2 => throw new ChangedMeanwhileException(newer),
                    _ => Task.FromResult(after),
                };
            });
        using var jsApi = JsApi(api.Object);

        (await jsApi.UpdateEntryOverNewer(before, own)).Replaced.Should().BeSameAs(newer);
        seen.Select(e => e!.Id).Should().Equal(before.Id, theirs.Id, newer.Id);
    }

    [Fact]
    public async Task ASaveThatIsAlwaysRefusedGivesUp()
    {
        var api = new Mock<IMiniLcmApi>();
        api.Setup(a => a.UpdateEntry(It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<IMiniLcmApi>(), It.IsAny<Entry?>()))
            .ThrowsAsync(new ChangedMeanwhileException(Create()));
        using var jsApi = JsApi(api.Object);
        await FluentActions.Awaiting(() => jsApi.UpdateEntryOverNewer(Create(), Create())).Should().ThrowAsync<ChangedMeanwhileException>();
    }

    private record MockProject(string Name, ProjectDataFormat DataFormat) : IProjectIdentifier;

    private static Entry Create() => new() { Id = Guid.NewGuid() };

    private MiniLcmJsInvokable JsApi(IMiniLcmApi api, IProjectIdentifier? project = null, IServiceProvider? services = null)
    {
        services ??= _services;
        var bus = new ProjectEventBus(new GlobalEventBus(NullLogger<GlobalEventBus>.Instance), NullLogger<ProjectEventBus>.Instance);
        return new(api, Mock.Of<IBackgroundSyncService>(), project ?? new MockProject("mock", ProjectDataFormat.FwData), NullLogger<MiniLcmJsInvokable>.Instance,
            new MiniLcmApiNotifyWrapperFactory(bus), services.GetRequiredService<MiniLcmApiUserFacingWrappers>(),
            new ProjectSaveQueue(NullLogger<ProjectSaveQueue>.Instance), services.GetRequiredService<CurrentAuthorService>(),
            Options.Create(new FwLiteConfig()));
    }
}
