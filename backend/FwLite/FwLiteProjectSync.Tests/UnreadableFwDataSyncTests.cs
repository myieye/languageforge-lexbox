using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public sealed class UnreadableFwDataSyncTests : IAsyncLifetime
{
    private readonly ServiceProvider _root = new ServiceCollection()
        .AddSyncServices(nameof(UnreadableFwDataSyncTests), mockFwProjectLoader: false).BuildServiceProvider();
    private AsyncServiceScope _scope;
    private FwDataProject _project = null!;
    private CrdtMiniLcmApi _crdt = null!;
    private readonly Entry _entry = new()
    {
        Id = Guid.NewGuid(),
        LexemeForm = { ["en"] = "word" },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, Definition = { ["en"] = new RichString("the definition", "en") } }],
    };

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private FwDataMiniLcmApi FwData => Get<FwDataFactory>().GetFwDataMiniLcmApi(_project, false);

    public async Task InitializeAsync()
    {
        _scope = _root.CreateAsyncScope();
        var name = "unreadable-" + Guid.NewGuid().ToString("N")[..8];
        var projectsFolder = Get<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(projectsFolder);
        _project = new FwDataProject(name, projectsFolder);
        Get<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
        await FwData.CreateEntry(_entry);
        FwData.Save();

        Directory.CreateDirectory(Get<IOptions<LcmCrdtConfig>>().Value.ProjectPath);
        var crdtProject = await Get<CrdtProjectsService>().CreateProject(new(name, name, FwProjectId: FwData.ProjectId));
        _crdt = (CrdtMiniLcmApi)await _scope.ServiceProvider.OpenCrdtProject(crdtProject);
        await Get<CrdtFwdataProjectSyncService>().Import(_crdt, FwData);
        await Get<ProjectSnapshotService>().RegenerateProjectSnapshot(_crdt, _project, keepBackup: false);
        await Get<FwDataFactory>().CloseProjectAsync(_project);
    }

    public async Task DisposeAsync()
    {
        await Get<FwDataFactory>().CloseProjectAsync(_project);
        Directory.Delete(_project.ProjectFolder, true);
        await _scope.DisposeAsync();
        await _root.DisposeAsync();
    }

    private async Task<SyncResult> Sync() =>
        await Get<CrdtFwdataProjectSyncService>().Sync(_crdt, FwData, (await Get<ProjectSnapshotService>().GetProjectSnapshot(_project))!);

    [Fact]
    public async Task AMeaningThatOnlyAnotherWordLists_IsNotLost()
    {
        var other = await FwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "other" } });
        FwData.Save();
        await Get<FwDataFactory>().CloseProjectAsync(_project);
        var file = XDocument.Load(_project.FilePath);
        XElement Object(Guid id) => file.Descendants("rt").Single(rt => rt.Attribute("guid")!.Value == id.ToString());
        var senses = Object(_entry.Id).Element("Senses")!;
        senses.Remove();
        Object(other.Id).Add(senses);
        file.Save(_project.FilePath);

        await Sync();

        foreach (var api in new IMiniLcmApi[] { _crdt, FwData })
            (await api.GetEntry(other.Id))!.Senses.Should().ContainSingle().Which.Id.Should().Be(_entry.Senses[0].Id);
    }

    [Fact]
    public async Task AMeaningThatCannotBeRead_KeepsItsTextsOnBothSides_AndSyncsAgainOnceRepaired()
    {
        // Something that a sync brings to FW Lite before it reads the words
        var noun = await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        FwData.Save();
        await Get<FwDataFactory>().CloseProjectAsync(_project);
        var file = XDocument.Load(_project.FilePath);
        var run = file.Descendants("rt").Single(rt => rt.Attribute("guid")!.Value == _entry.Senses[0].Id.ToString()).Descendants("Run").Single();
        run.SetAttributeValue("bold", "yes");
        file.Save(_project.FilePath);
        var before = await File.ReadAllTextAsync(_project.FilePath);
        // An edit that waits for the sync
        await _crdt.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LiteralMeaning["en"], new RichString("typed in FW Lite", "en")));

        for (var i = 0; i < 2; i++)
        {
            var sync = Sync;
            await sync.Should().ThrowAsync<UnreadableFwDataException>();
            await Get<FwDataFactory>().CloseProjectAsync(_project);
        }

        (await File.ReadAllTextAsync(_project.FilePath)).Should().Be(before);
        (await _crdt.GetPartsOfSpeech().ToArrayAsync()).Should().NotContain(p => p.Id == noun.Id, "a sync that stops must not have started");
        (await _crdt.GetEntry(_entry.Id))!.Senses.Single().Definition["en"].GetPlainText().Should().Be("the definition");

        run.SetAttributeValue("bold", "on");
        file.Save(_project.FilePath);
        await Sync();

        (await _crdt.GetPartsOfSpeech().ToArrayAsync()).Should().ContainSingle(p => p.Id == noun.Id);
        foreach (IMiniLcmApi api in new IMiniLcmApi[] { _crdt, FwData })
        {
            var entry = (await api.GetEntry(_entry.Id))!;
            entry.Senses.Single().Definition["en"].GetPlainText().Should().Be("the definition");
            entry.LiteralMeaning["en"].GetPlainText().Should().Be("typed in FW Lite");
        }
    }

    /// <summary>A merge follows the links from words in texts, and nothing else reads those</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task AWordInATextThatCannotBeRead_StopsTheSyncBeforeItChangesFwLite(bool deletes)
    {
        var other = await FwData.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "other" }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "other gloss" } }] });
        var wordInText = Guid.Empty;
        NonUndoableUnitOfWorkHelper.Do(FwData.Cache.ActionHandlerAccessor, () =>
        {
            var services = FwData.Cache.ServiceLocator;
            var word = services.GetInstance<IWfiWordformFactory>().Create();
            var analysis = services.GetInstance<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            var bundle = services.GetInstance<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.SenseRA = services.GetInstance<ILexSenseRepository>().GetObject(_entry.Senses[0].Id);
            bundle.MsaRA = bundle.SenseRA.MorphoSyntaxAnalysisRA;
            wordInText = bundle.Guid;
        });
        FwData.Save();
        await Sync();
        await Get<ProjectSnapshotService>().RegenerateProjectSnapshot(_crdt, _project, keepBackup: false);
        var noun = await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        FwData.Save();
        await Get<FwDataFactory>().CloseProjectAsync(_project);
        var file = XDocument.Load(_project.FilePath);
        var record = file.Descendants("rt").Single(rt => rt.Attribute("guid")!.Value == wordInText.ToString());
        var text = XElement.Parse("""<Form><AStr ws="en"><Run ws="en" bold="yes">text</Run></AStr></Form>""");
        record.Add(text);
        file.Save(_project.FilePath);
        var before = await File.ReadAllTextAsync(_project.FilePath);
        if (deletes) await _crdt.DeleteEntry(_entry.Id);
        else await _crdt.MergeEntries((await _crdt.GetEntry(_entry.Id))!, (await _crdt.GetEntry(other.Id))!, (await _crdt.GetEntry(other.Id))!);

        var sync = Sync;
        await sync.Should().ThrowAsync<UnreadableFwDataException>();
        await Get<FwDataFactory>().CloseProjectAsync(_project);

        (await File.ReadAllTextAsync(_project.FilePath)).Should().Be(before);
        (await _crdt.GetPartsOfSpeech().ToArrayAsync()).Should().NotContain(p => p.Id == noun.Id, "a sync that stops must not have started");
    }
}
