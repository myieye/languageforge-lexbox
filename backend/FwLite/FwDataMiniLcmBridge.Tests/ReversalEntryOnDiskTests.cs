using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests;

public class ReversalEntryOnDiskTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly FwDataProject _project;

    public ReversalEntryOnDiskTests()
    {
        _services = new ServiceCollection()
            .AddTestFwDataBridge(mockProjectLoader: false)
            .PostConfigure<FwDataBridgeConfig>(config => config.TemplatesFolder = Path.GetFullPath("Templates"))
            .BuildServiceProvider();
        var projectsFolder = _services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(projectsFolder);
        _project = new FwDataProject($"reversal-entries_{Guid.NewGuid()}", projectsFolder);
        _services.GetRequiredService<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
    }

    public void Dispose()
    {
        _services.Dispose();
        if (Directory.Exists(_project.ProjectFolder))
            Directory.Delete(_project.ProjectFolder, true);
    }

    // LibLCM loads objects lazily, so a sense of a project that was just opened doesn't know yet what refers to it.
    [Fact]
    public async Task ReversalEntriesForSense_WorksAsTheFirstReadOfAnOpenedProject()
    {
        var factory = _services.GetRequiredService<FwDataFactory>();
        var api = factory.GetFwDataMiniLcmApi(_project, false);
        var entry = await api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "headword" } },
            Senses = [new Sense { Gloss = { { "en", "gloss" } } }]
        });
        var senseId = entry.Senses[0].Id;
        var services = api.Cache.ServiceLocator;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", services.ActionHandler, () =>
        {
            var index = services.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(api.Cache.DefaultAnalWs);
            var parent = services.GetInstance<IReversalIndexEntryFactory>().Create();
            index.EntriesOC.Add(parent);
            var subentry = services.GetInstance<IReversalIndexEntryFactory>().Create();
            parent.SubentriesOS.Add(subentry);
            subentry.ReversalForm.set_String(api.Cache.DefaultAnalWs, "form");
            subentry.SensesRS.Add(services.GetInstance<ILexSenseRepository>().GetObject(senseId));
        });
        api.Save();
        await factory.CloseProjectAsync(_project);

        var reopened = factory.GetFwDataMiniLcmApi(_project, false);
        var found = await reopened.GetReversalEntriesForSense(senseId).ToArrayAsync();

        found.Should().ContainSingle();
        found[0].Form["en"].Should().Be("form");
        found[0].SenseIds.Should().Equal(senseId);
        found.Should().BeEquivalentTo(await reopened.GetReversalEntries("en").Skip(1).ToArrayAsync());
    }
}
