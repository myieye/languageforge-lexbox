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
        var bus = new ProjectEventBus(new GlobalEventBus(NullLogger<GlobalEventBus>.Instance), NullLogger<ProjectEventBus>.Instance);
        using var jsApi = new MiniLcmJsInvokable(api, Mock.Of<IBackgroundSyncService>(), project, NullLogger<MiniLcmJsInvokable>.Instance,
            new MiniLcmApiNotifyWrapperFactory(bus), scope.ServiceProvider.GetRequiredService<MiniLcmApiUserFacingWrappers>(),
            new ProjectSaveQueue(NullLogger<ProjectSaveQueue>.Instance), scope.ServiceProvider.GetRequiredService<CurrentAuthorService>(),
            Options.Create(new FwLiteConfig()));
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

        (await jsApi.DeleteEntryIfUnchanged(With("theirs"))).Should().BeTrue();
        (await api.GetEntry(seen.Id)).Should().BeNull();
    }
}
