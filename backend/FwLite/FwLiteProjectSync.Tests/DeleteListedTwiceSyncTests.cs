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

    public enum Edit { Gloss, Example, PartOfSpeech, AddSense, Reorder, ReorderNext, MoveAway, Delete, DeleteListingWord, DeleteOwningWord, DeleteOwningMeaning }

    public static IEnumerable<object[]> EditsOfAMeaningListedElsewhere() =>
        from edit in Enum.GetValues<Edit>() from listed in new[] { Item.Meaning, Item.Subsense } select new object[] { edit, listed };

    /// <summary>The file lists the sense only in an entry or sense that isn't its owner</summary>
    [Theory]
    [MemberData(nameof(EditsOfAMeaningListedElsewhere))]
    public async Task EditingAMeaningThatOnlyAnotherOneLists(Edit edit, Item listed)
    {
        var id = Id(listed);
        var noun = new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } };
        await FwData.CreatePartOfSpeech(noun);
        IList<Sense> nouns = (listed, edit) switch
        {
            (Item.Subsense, _) or (_, Edit.PartOfSpeech or Edit.MoveAway) => [_word.Senses.Single(s => s.Id == id)],
            (_, Edit.Reorder) => [_word.Senses[1], _word.Senses[2]],
            _ => _word.Senses, // also shared with senses that stay
        };
        foreach (var sense in nouns) await FwData.SetSensePartOfSpeech(sense.Id, noun.Id);
        FwData.Save();
        await Get<FwDataFactory>().CloseProjectAsync(_project);
        ListOnlyIn(id, _other.Id);
        var before = await File.ReadAllTextAsync(_project.FilePath);
        var unedited = await Sync();
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Be(before);
        unedited.FwdataChanges.Should().Be(0);
        var read = (await _crdt.GetEntry(_other.Id))!.Senses;
        read.Select(s => s.Id).Should().StartWith([_other.Senses[0].Id, id]);

        var current = read.Single(s => s.Id == id);
        switch (edit)
        {
            case Edit.Gloss:
                var changed = current.Copy();
                changed.Gloss["en"] = "changed";
                await _crdt.UpdateSense(_other.Id, current, changed);
                break;
            case Edit.Example: await _crdt.CreateExampleSentence(_other.Id, id, new() { Sentence = { ["en"] = new("example") } }); break;
            case Edit.PartOfSpeech: await _crdt.SetSensePartOfSpeech(id, null); break;
            case Edit.AddSense: await _crdt.CreateSense(_other.Id, NewSense("new"), new(read[^1].Id, null)); break;
            case Edit.Reorder: await _crdt.MoveSense(_other.Id, id, new(null, _other.Senses[0].Id)); break;
            case Edit.ReorderNext: await _crdt.MoveSense(_other.Id, _other.Senses[0].Id, new(read[^1].Id, null)); break;
            case Edit.MoveAway:
                await _crdt.MoveSense(_word.Id, id, new(_word.Senses[0].Id, null), MoveKind.Reparent);
                if (listed == Item.Meaning) await _crdt.MoveSense(_word.Id, Id(Item.Subsense), new(id, null), MoveKind.Reparent);
                break;
            case Edit.Delete: await _crdt.DeleteSense(_other.Id, id); break;
            case Edit.DeleteListingWord: await _crdt.DeleteEntry(_other.Id); break;
            case Edit.DeleteOwningWord: await _crdt.DeleteEntry(_word.Id); break;
            case Edit.DeleteOwningMeaning: await _crdt.DeleteSense(listed == Item.Meaning ? _other.Id : _word.Id, _word.Senses[1].Id); break;
        }
        var expected = await Dump(_crdt);

        await Sync();

        (await Dump(_crdt)).Should().Be(expected);
        (await Dump(FwData)).Should().Be(expected);
        await Get<FwDataFactory>().CloseProjectAsync(_project);
        var again = await Sync();
        (again.CrdtChanges, again.FwdataChanges).Should().Be((0, 0));
        // a changed text leaves the file's listing as it was
        AssertConsistent(edit is Edit.Gloss or Edit.Example or Edit.PartOfSpeech ? id : null);
    }

    private void ListOnlyIn(Guid sense, Guid owner)
    {
        var file = XDocument.Load(_project.FilePath);
        var listing = file.Descendants("Senses").Elements("objsur").Single(o => o.Attribute("guid")!.Value == sense.ToString());
        if (listing.Parent!.Elements().Count() == 1) listing.Parent.Remove();
        else listing.Remove();
        file.Save(_project.FilePath);
        ListAgain(sense, owner);
    }

    /// <summary>Every link leads somewhere, and every owned object is listed once, by its owner</summary>
    private void AssertConsistent(Guid? exceptOwnerOf)
    {
        var objects = XDocument.Load(_project.FilePath).Descendants("rt").ToDictionary(rt => rt.Attribute("guid")!.Value);
        var links = objects.Values.SelectMany(rt => rt.Descendants("objsur").Select(o => (From: rt.Attribute("guid")!.Value, To: o.Attribute("guid")!.Value, Type: o.Attribute("t")!.Value))).ToArray();
        links.Select(link => link.To).Should().OnlyContain(id => objects.ContainsKey(id));
        var except = exceptOwnerOf?.ToString();
        var listed = links.Where(link => link.Type == "o" && link.To != except).Select(link => (link.To, link.From));
        var owned = objects.Values.Where(rt => rt.Attribute("ownerguid") is not null && rt.Attribute("guid")!.Value != except)
            .Select(rt => (rt.Attribute("guid")!.Value, rt.Attribute("ownerguid")!.Value));
        listed.Order().Should().Equal(owned.Order());
    }

    private static async Task<string> Dump(IMiniLcmApi api)
    {
        var entries = await api.GetEntries().ToArrayAsync();
        return string.Join("\n", entries.OrderBy(e => e.LexemeForm["en"]).Select(e => e.LexemeForm["en"] + ": " + string.Join(", ", e.Senses.Select(s => "*" + s.Gloss["en"] + " " + s.PartOfSpeech?.Name["en"] + " " + string.Join("+", s.ExampleSentences.Select(x => x.Sentence["en"].GetPlainText()))))));
    }
}
