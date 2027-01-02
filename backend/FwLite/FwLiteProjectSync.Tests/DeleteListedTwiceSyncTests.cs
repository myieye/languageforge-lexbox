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

/// <summary>A FLEx file can list a sense twice, in its own entry or also in one that it was moved out of</summary>
public sealed class DeleteListedTwiceSyncTests : IAsyncLifetime
{
    private readonly ServiceProvider _root = new ServiceCollection()
        .AddSyncServices(nameof(DeleteListedTwiceSyncTests), mockFwProjectLoader: false).BuildServiceProvider();
    private AsyncServiceScope _scope;
    private FwDataProject _project = null!;
    private CrdtMiniLcmApi _crdt = null!;
    private readonly Entry _word = new()
    {
        Id = Guid.NewGuid(),
        LexemeForm = { ["en"] = "word" },
        Senses = [NewSense("first"), NewSense("meaning"), NewSense("subsense"), NewSense("last")],
    };
    private readonly Entry _other = new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "other" }, Senses = [NewSense("its own")] };

    private static Sense NewSense(string gloss) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss } };
    private Guid Id(Item item) => item switch
    {
        Item.Word => _word.Id,
        Item.Meaning => _word.Senses[1].Id,
        Item.Subsense => _word.Senses[2].Id,
        Item.Other => _other.Id,
        _ => _other.Senses[0].Id,
    };

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();
    private FwDataMiniLcmApi FwData => Get<FwDataFactory>().GetFwDataMiniLcmApi(_project, false);

    public async Task InitializeAsync()
    {
        _scope = _root.CreateAsyncScope();
        var name = "listed-twice-" + Guid.NewGuid().ToString("N")[..8];
        var projectsFolder = Get<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(projectsFolder);
        _project = new FwDataProject(name, projectsFolder);
        Get<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
        await FwData.CreateEntry(_word);
        await FwData.CreateEntry(_other);
        NonUndoableUnitOfWorkHelper.Do(FwData.Cache.ActionHandlerAccessor, () =>
        {
            var senses = FwData.Cache.ServiceLocator.GetInstance<ILexSenseRepository>();
            senses.GetObject(Id(Item.Meaning)).SensesOS.Insert(0, senses.GetObject(Id(Item.Subsense)));
        });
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

    private async Task<SyncResult> Sync()
    {
        var result = await Get<CrdtFwdataProjectSyncService>().Sync(_crdt, FwData, (await Get<ProjectSnapshotService>().GetProjectSnapshot(_project))!);
        await Get<ProjectSnapshotService>().RegenerateProjectSnapshot(_crdt, _project, keepBackup: false);
        await Get<FwDataFactory>().CloseProjectAsync(_project);
        return result;
    }

    private void ListAgain(Guid sense, Guid owner)
    {
        var file = XDocument.Load(_project.FilePath);
        var record = file.Descendants("rt").Single(rt => rt.Attribute("guid")!.Value == owner.ToString());
        if (record.Element("Senses") is not { } senses) record.Add(senses = new XElement("Senses"));
        senses.Add(new XElement("objsur", new XAttribute("guid", sense), new XAttribute("t", "o")));
        file.Save(_project.FilePath);
    }

    public enum Item { Word, Meaning, Subsense, Other, OthersMeaning }

    [Theory]
    [InlineData(Item.Meaning, Item.Word, Item.Meaning)]
    [InlineData(Item.Meaning, Item.Word, Item.Word)]
    [InlineData(Item.Meaning, Item.Other, Item.Meaning)]
    [InlineData(Item.Meaning, Item.Other, Item.Word)]
    [InlineData(Item.Meaning, Item.Other, Item.Other)]
    [InlineData(Item.Meaning, Item.OthersMeaning, Item.OthersMeaning)]
    [InlineData(Item.Meaning, Item.OthersMeaning, Item.Other)]
    [InlineData(Item.Subsense, Item.Meaning, Item.Subsense)]
    [InlineData(Item.Subsense, Item.Meaning, Item.Meaning)]
    [InlineData(Item.Subsense, Item.Meaning, Item.Word)]
    [InlineData(Item.Subsense, Item.Word, Item.Subsense)]
    [InlineData(Item.Subsense, Item.Word, Item.Meaning)]
    [InlineData(Item.Subsense, Item.Word, Item.Word)]
    [InlineData(Item.Subsense, Item.OthersMeaning, Item.OthersMeaning)]
    public async Task Deleting(Item listed, Item alsoIn, Item deleted)
    {
        ListAgain(Id(listed), Id(alsoIn));
        var before = await File.ReadAllTextAsync(_project.FilePath);
        var unedited = await Sync();
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Be(before);
        unedited.FwdataChanges.Should().Be(0);

        await (deleted switch
        {
            Item.Word or Item.Other => _crdt.DeleteEntry(Id(deleted)),
            Item.OthersMeaning => _crdt.DeleteSense(_other.Id, Id(deleted)),
            _ => _crdt.DeleteSense(_word.Id, Id(deleted)),
        });
        await BothSidesAgreeAfterOneSync();
    }

    [Theory]
    [InlineData(Item.Meaning, Item.Word, Item.Word)]
    [InlineData(Item.Meaning, Item.Word, Item.Other)]
    [InlineData(Item.Meaning, Item.Other, Item.Word)]
    [InlineData(Item.Meaning, Item.Other, Item.Other)]
    [InlineData(Item.Subsense, Item.Word, Item.Word)]
    [InlineData(Item.Subsense, Item.OthersMeaning, Item.Word)]
    [InlineData(Item.Subsense, Item.OthersMeaning, Item.Other)]
    public async Task Merging(Item listed, Item alsoIn, Item source)
    {
        ListAgain(Id(listed), Id(alsoIn));
        await Sync();

        var target = (await _crdt.GetEntry(Id(source == Item.Word ? Item.Other : Item.Word)))!;
        await _crdt.MergeEntries((await _crdt.GetEntry(Id(source)))!, target, target.Copy());
        await BothSidesAgreeAfterOneSync();
    }

    private async Task BothSidesAgreeAfterOneSync()
    {
        var expected = await Dump(_crdt);

        await Sync();

        (await Dump(_crdt)).Should().Be(expected);
        (await Dump(FwData)).Should().Be(expected);
        var again = await Sync();
        (again.CrdtChanges, again.FwdataChanges).Should().Be((0, 0));
        // Nothing points to something deleted, and no sense is left that nothing lists
        var file = XDocument.Load(_project.FilePath);
        var ids = file.Descendants("rt").Select(rt => rt.Attribute("guid")!.Value).ToHashSet();
        file.Descendants("objsur").Select(o => o.Attribute("guid")!.Value).Should().OnlyContain(id => ids.Contains(id));
        file.Descendants("rt").Where(rt => rt.Attribute("class")!.Value == "LexSense").Should().HaveCount(expected.Count(c => c == '*'));
    }

    private static async Task<string> Dump(IMiniLcmApi api)
    {
        var entries = await api.GetEntries().ToArrayAsync();
        return string.Join("\n", entries.OrderBy(e => e.LexemeForm["en"]).Select(e => e.LexemeForm["en"] + ": " + string.Join(", ", e.Senses.Select(s => "*" + s.Gloss["en"]))));
    }
}
