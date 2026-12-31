using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// FieldWorks owns the tree of senses and FW Lite has a copy of it. Trees are written like "p(a,b),x": p has the subsenses a and b.
/// </summary>
[Trait("Category", "Integration")]
public class SenseParentSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private readonly Dictionary<string, Guid> _ids = [];
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;

    public Task InitializeAsync()
    {
        return _fixture.InitializeAsync();
    }
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task Import_CopiesTheTree()
    {
        var entryId = await CreateEntry("p(a(b),c),x");

        await _fixture.SyncService.Import(CrdtApi, FwDataApi);

        (await CrdtTree(entryId)).Should().Be("p(a(b),c),x");
        (await FwTree(entryId)).Should().Be("p(a(b),c),x");
        (await Numbers(entryId)).Should().Equal("1 p", "1.1 a", "1.1.1 b", "1.2 c", "2 x");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task ImportFromTheHomePage_CopiesTheTree()
    {
        var entryId = await CreateEntry("p(a(b),c),x");
        FwDataApi.Save();
        // the import makes a project with the same code
        var projects = _fixture.Services.GetRequiredService<CrdtProjectsService>();
        await projects.DeleteProject(CrdtApi.Project.Name);

        var imported = (CrdtProject)await _fixture.Services.GetRequiredService<MiniLcmImport>().Import(FwDataApi.Project);

        await using var scope = _fixture.Services.CreateAsyncScope();
        var importedApi = await scope.ServiceProvider.OpenCrdtProject(imported);
        Describe((await importedApi.GetEntry(entryId))!.Senses).Should().Be("p(a(b),c),x");
    }

    [Fact]
    public async Task ProjectWithoutParents_GetsThemFromASync()
    {
        var entryId = await CreateEntry("p(a(b),c),x");
        var snapshot = await ImportWithoutParents();
        (await CrdtTree(entryId)).Should().Be("p,a,b,c,x");

        (await Sync(snapshot)).Should().Be(new SyncResult(CrdtChanges: 3, FwdataChanges: 0));

        (await CrdtTree(entryId)).Should().Be("p(a(b),c),x");
        (await FwTree(entryId)).Should().Be("p(a(b),c),x");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData("move to another entry", "p(b),q", "t,a")]
    [InlineData("reorder", "p(b,a),q", "t")]
    [InlineData("move out", "p(b,a),q", "t")]
    [InlineData("delete a subsense", "p(b),q", "t")]
    [InlineData("delete the parent", "a,b,q", "t")]
    [InlineData("edit and add", "p(a,b),q,new", "t")]
    public async Task ProjectWithoutParents_KeepsEditsThatWereNotSyncedYet(string edit, string expected, string expectedTarget)
    {
        var entryId = await CreateEntry("p(a,b),q");
        var targetId = await CreateEntry("t");
        var snapshot = await ImportWithoutParents();

        await (edit switch
        {
            "move to another entry" => CrdtApi.MoveSense(targetId, _ids["a"], new BetweenPosition(_ids["t"], null), MoveKind.Reparent),
            "reorder" => CrdtApi.MoveSense(entryId, _ids["a"], new BetweenPosition(_ids["b"], _ids["q"])),
            "move out" => CrdtApi.MoveSense(entryId, _ids["a"], new BetweenPosition(_ids["q"], null)),
            "delete a subsense" => CrdtApi.DeleteSense(entryId, _ids["a"]),
            "delete the parent" => CrdtApi.DeleteSense(entryId, _ids["p"]),
            "edit and add" => CrdtApi.CreateSense(entryId, new Sense { Gloss = { { "en", "new" } } }),
            _ => throw new ArgumentOutOfRangeException(nameof(edit)),
        });
        await Sync(snapshot);

        (await FwTree(entryId)).Should().Be(expected);
        (await CrdtTree(entryId)).Should().Be(expected);
        (await FwTree(targetId)).Should().Be(expectedTarget);
        (await CrdtTree(targetId)).Should().Be(expectedTarget);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData("x", "p", "p(a,b,x)")]
    [InlineData("a", null, "p(b),x,a")]
    [InlineData("b", "a", "p(a(b)),x")]
    [InlineData("p", "x", "x(p(a,b))")]
    public async Task SenseMovedInTheTreeInFieldWorks_IsMovedInTheCopy(string moved, string? newParent, string expected)
    {
        var entryId = await CreateEntry("p(a,b),x");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        EditInFieldWorks(() => (newParent is null ? FwDataApi.EntriesRepository.GetObject(entryId).SensesOS : FwSense(newParent).SensesOS).Add(FwSense(moved)));
        var result = await Sync(snapshot);

        result.CrdtChanges.Should().BePositive("the server only sends what is counted");
        result.FwdataChanges.Should().Be(0);
        (await CrdtTree(entryId)).Should().Be(expected);
        (await FwTree(entryId)).Should().Be(expected);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData("delete the new parent")]
    [InlineData("move the new parent to another entry")]
    [InlineData("move the sense to another entry")]
    [InlineData("move the sense to the top")]
    [InlineData("delete the sense")]
    public async Task TreeChangedInFieldWorksAndSensesInFwLite_GiveTheSameTree(string edit)
    {
        var entryId = await CreateEntry("p(a,b),x(y)");
        var targetId = await CreateEntry("t");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        EditInFieldWorks(() => FwSense("p").SensesOS.Insert(1, FwSense("x")));
        await (edit switch
        {
            "delete the new parent" => CrdtApi.DeleteSense(entryId, _ids["p"]),
            "move the new parent to another entry" => CrdtApi.MoveSense(targetId, _ids["p"], new BetweenPosition(_ids["t"], null), MoveKind.Reparent),
            "move the sense to another entry" => CrdtApi.MoveSense(targetId, _ids["x"], new BetweenPosition(_ids["t"], null), MoveKind.Reparent),
            "move the sense to the top" => CrdtApi.MoveSense(entryId, _ids["x"], new BetweenPosition(null, _ids["p"])),
            "delete the sense" => CrdtApi.DeleteSense(entryId, _ids["x"]),
            _ => throw new ArgumentOutOfRangeException(nameof(edit)),
        });
        await Sync(snapshot);
        // a parent that moved away gets its subsenses back in a second sync
        await Sync(await _fixture.RegenerateAndGetSnapshot());

        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
        foreach (var id in new[] { entryId, targetId }) (await CrdtTree(id)).Should().Be(await FwTree(id));
        var senses = (await CrdtApi.GetEntry(entryId))!.Senses.Concat((await CrdtApi.GetEntry(targetId))!.Senses);
        senses.Should().HaveCount(edit.StartsWith("delete", StringComparison.Ordinal) ? 5 : 6);
    }

    /// <summary>FW Lite's user doesn't know yet that there is a subsense. FieldWorks' tree wins, and both sides have its order after one sync.</summary>
    [Theory]
    [InlineData("a,b", "a", null, "a(b)")]
    [InlineData("a,b", "b", "a", "a(b)")]
    [InlineData("a,b,c", "a", null, "c,a(b)")]
    [InlineData("a,b,c", "c", "a", "c,a(b)")]
    [InlineData("a,b,c", "c", "b", "a(b),c")]
    public async Task SubsenseMadeInFieldWorks_WhileFwLiteReorders(string senses, string moved, string? before, string expected)
    {
        var entryId = await CreateEntry(senses);
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        EditInFieldWorks(() => FwSense("a").SensesOS.Insert(0, FwSense("b")));
        var others = senses.Split(',').Where(s => s != moved).ToList();
        var index = before is null ? others.Count : others.IndexOf(before);
        await CrdtApi.MoveSense(entryId, _ids[moved], new BetweenPosition(index == 0 ? null : _ids[others[index - 1]], before is null ? null : _ids[before]));
        await Sync(snapshot);

        (await FwTree(entryId)).Should().Be(expected);
        (await CrdtTree(entryId)).Should().Be(expected);
        (await CrdtApi.GetEntry(entryId))!.Senses.Select(s => s.Id).Should().Equal((await FwDataApi.GetEntry(entryId))!.Senses.Select(s => s.Id));
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData("a", "p(a,b),x")]
    [InlineData("b", "p(a,b),x")]
    [InlineData("x", "p(a,b),x")]
    public async Task SenseRestoredAfterASync_ComesBackUnderItsParent(string deleted, string expected)
    {
        var entryId = await CreateEntry("p(a,b),x");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var senses = (await CrdtApi.GetEntry(entryId))!.Senses;
        var index = senses.FindIndex(s => s.Id == _ids[deleted]);
        await CrdtApi.DeleteSense(entryId, senses[index].Id);
        await Sync(snapshot);
        (await FwTree(entryId)).Should().NotContain(deleted);

        snapshot = await _fixture.RegenerateAndGetSnapshot();
        await _fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(), new CreateSenseChange(senses[index], entryId));
        // restoring a whole word brings the parents back as well
        await CrdtApi.CopySenseParents(new Dictionary<Guid, Guid> { [_ids["a"]] = _ids["p"], [_ids["b"]] = _ids["p"] });
        await Sync(snapshot);

        (await FwTree(entryId)).Should().Be(expected);
        (await CrdtTree(entryId)).Should().Be(expected);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task SenseRestoredWhileFieldWorksMovedItsParentBehindIt_ComesBackUnderIt()
    {
        var entryId = await CreateEntry("p(a),x(y)");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var restored = (await CrdtApi.GetSense(entryId, _ids["a"]))!;
        await CrdtApi.DeleteSense(entryId, restored.Id);
        await Sync(snapshot);

        snapshot = await _fixture.RegenerateAndGetSnapshot();
        EditInFieldWorks(() => FwDataApi.EntriesRepository.GetObject(entryId).SensesOS.Insert(2, FwSense("p")));
        await _fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(), new CreateSenseChange(restored, entryId));
        await CrdtApi.CopySenseParents(new Dictionary<Guid, Guid> { [restored.Id] = _ids["p"] });
        await Sync(snapshot);

        (await FwTree(entryId)).Should().Be("x(y),p(a)");
        (await CrdtTree(entryId)).Should().Be("x(y),p(a)");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData(true, "pab", "p(a,b)")]
    [InlineData(false, "pab", "p(a,b),t")]
    [InlineData(true, "apb", "a,p(b)")]
    [InlineData(false, "apb", "a,p(b),t")]
    public async Task SubsensesRestoredWhereTheirParentWasMoved_ComeBackUnderIt(bool toNewEntry, string order, string expected)
    {
        var entryId = await CreateEntry("p(a,b),x");
        var otherId = await CreateEntry("t");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var senses = (await CrdtApi.GetEntry(entryId))!.Senses.ToDictionary(s => s.Gloss["en"]);
        await CrdtApi.DeleteSense(entryId, _ids["a"]);
        await CrdtApi.DeleteSense(entryId, _ids["b"]);
        await Sync(snapshot);

        snapshot = await _fixture.RegenerateAndGetSnapshot();
        if (toNewEntry) otherId = (await CrdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "new entry" } } })).Id;
        Guid? previous = null;
        Guid? next = toNewEntry ? null : _ids["t"];
        foreach (var name in order.Select(c => c.ToString()))
        {
            var between = new BetweenPosition(previous, next);
            if (name != "p") await _fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(), new CreateSenseChange(senses[name], otherId));
            await CrdtApi.MoveSense(otherId, _ids[name], between, MoveKind.Reparent);
            previous = _ids[name];
        }
        await CrdtApi.CopySenseParents(new Dictionary<Guid, Guid> { [_ids["a"]] = _ids["p"], [_ids["b"]] = _ids["p"] });
        await Sync(snapshot);

        (await FwTree(otherId)).Should().Be(expected);
        (await CrdtTree(otherId)).Should().Be(expected);
        (await FwTree(entryId)).Should().Be("x");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    /// <summary>
    /// The new entry gets the restored senses first, in their order, and then the others move in. One whose parent was deleted while it stayed
    /// is at the top level in FieldWorks since then.
    /// </summary>
    [Theory]
    [InlineData("", "p(a(c,d),b)")]
    [InlineData("p", "p(a(c,d),b)")]
    [InlineData("pa", "p(a(c,d),b)")]
    [InlineData("pb", "p(a(c,d),b)")]
    [InlineData("a", "p(b),a(c,d)")]
    [InlineData("pc", "p(a(d),c,b)")]
    [InlineData("cb", "p(a(d)),c,b")]
    public async Task ATreeOfThreeLevels_ComesIntoANewEntry(string moved, string expected)
    {
        var entryId = await CreateEntry("p(a(c,d),b),x");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var senses = (await CrdtApi.GetEntry(entryId))!.Senses.ToDictionary(s => s.Gloss["en"]);
        var names = "pacdb".Select(c => c.ToString()).ToArray();
        foreach (var name in names.Where(n => !moved.Contains(n))) await CrdtApi.DeleteSense(entryId, _ids[name]);
        await Sync(snapshot);

        snapshot = await _fixture.RegenerateAndGetSnapshot();
        var newId = (await CrdtApi.CreateEntry(new Entry { LexemeForm = { { "en", "new entry" } } })).Id;
        Guid? previous = null;
        foreach (var name in names)
        {
            var between = new BetweenPosition(previous, null);
            if (!moved.Contains(name)) await _fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(), new CreateSenseChange(senses[name], newId));
            await CrdtApi.MoveSense(newId, _ids[name], between, MoveKind.Reparent);
            previous = _ids[name];
        }
        await CrdtApi.CopySenseParents(new Dictionary<Guid, Guid> { [_ids["a"]] = _ids["p"], [_ids["b"]] = _ids["p"], [_ids["c"]] = _ids["a"], [_ids["d"]] = _ids["a"] });
        await Sync(snapshot);

        (await FwTree(newId)).Should().Be(expected);
        (await CrdtTree(newId)).Should().Be(expected);
        (await FwTree(entryId)).Should().Be("x");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task ParentDeletedAndItsSubsenseMovedInFwLite_GoesWhereItWasPut()
    {
        var entryId = await CreateEntry("p(a,b),x");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await CrdtApi.DeleteSense(entryId, _ids["p"]);
        await CrdtApi.MoveSense(entryId, _ids["a"], new BetweenPosition(_ids["x"], null));
        await Sync(snapshot);

        (await FwTree(entryId)).Should().Be("b,x,a");
        (await CrdtTree(entryId)).Should().Be("b,x,a");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task ParentAndSubsenseSwappedInFieldWorks_AreSwappedInTheCopy()
    {
        var entryId = await CreateEntry("p(a),x");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        EditInFieldWorks(() =>
        {
            FwDataApi.EntriesRepository.GetObject(entryId).SensesOS.Insert(0, FwSense("a"));
            FwSense("a").SensesOS.Add(FwSense("p"));
        });
        await Sync(snapshot);

        (await CrdtTree(entryId)).Should().Be("a(p),x");
        (await FwTree(entryId)).Should().Be("a(p),x");
    }

    [Fact]
    public async Task RestoredParent_HasItsSubsensesAgain()
    {
        var entryId = await CreateEntry("p(a,b),x");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var parent = (await CrdtApi.GetSense(entryId, _ids["p"]))!;

        await CrdtApi.DeleteSense(entryId, parent.Id);
        (await CrdtTree(entryId)).Should().Be("a,b,x");
        // the API refuses an id that was used, so this is how a restore writes it
        await _fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(), new CreateSenseChange(parent, entryId));

        (await CrdtTree(entryId)).Should().Be("p(a,b),x");
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task ARestoredWord_HasItsTreeAgain(bool deletedInFieldWorksToo)
    {
        var entryId = await CreateEntry("p(a(b),c),x");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        await CrdtApi.DeleteEntry(entryId);
        if (deletedInFieldWorksToo)
        {
            await Sync(snapshot);
            snapshot = await _fixture.RegenerateAndGetSnapshot();
        }
        await _fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(entryId);
        await Sync(snapshot);

        // FieldWorks deletes its tree with the word, but FW Lite still has the parents
        (await CrdtTree(entryId)).Should().Be("p(a(b),c),x");
        (await FwTree(entryId)).Should().Be("p(a(b),c),x");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    /// <summary>Merges "p(a,b),x" into "t(c(d)),u". Until the sync, a subsense whose parent was merged away is at the top level</summary>
    [Theory]
    [InlineData("", "p(a,b),x", "p(a,b),x")]
    [InlineData("p>t", "a,b,x", "a,b")]
    [InlineData("a>c", "p(b),x", "p(b),x")]
    [InlineData("a>t", "p(b),x", "p(b),x")]
    [InlineData("p>c", "a,b,x", "a,b")]
    [InlineData("p>d a>t", "b,x", "b")]
    [InlineData("a>t p>t", "b,x", "b")]
    public async Task WordsMergedInFwLite_HaveOneTree(string combined, string leftInFwLite, string mustStay)
    {
        var sourceId = await CreateEntry("p(a,b),x");
        var targetId = await CreateEntry("t(c(d)),u");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        var (source, target) = ((await CrdtApi.GetEntry(sourceId))!, (await CrdtApi.GetEntry(targetId))!);

        var into = combined.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToDictionary(c => _ids[c[..1]], c => _ids[c[2..]]);
        await CrdtApi.MergeEntries(source, target, target.Copy(), into);

        (await CrdtTree(targetId)).Should().Contain("t(c(d))").And.ContainAll(leftInFwLite.Split(','));
        await Sync(snapshot);
        var tree = await FwTree(targetId);
        (await CrdtTree(targetId)).Should().Be(tree);
        foreach (var sense in mustStay.Where(char.IsLetter)) tree.Should().Contain($"{sense}");
        var kept = (await CrdtApi.GetEntry(targetId))!.Senses;
        kept.Should().HaveCount(source.Senses.Count + target.Senses.Count - into.Count);
        kept.Select(s => s.Id).Should().BeEquivalentTo((await FwDataApi.GetEntry(targetId))!.Senses.Select(s => s.Id), options => options.WithStrictOrdering());
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));

        snapshot = await _fixture.RegenerateAndGetSnapshot();
        await CrdtApi.UndoMergeEntries(sourceId);
        await Sync(snapshot);
        await Sync(await _fixture.RegenerateAndGetSnapshot());
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
        foreach (var id in new[] { sourceId, targetId }) (await CrdtTree(id)).Should().Be(await FwTree(id));
        (await CrdtApi.GetEntry(sourceId))!.Senses.Select(s => s.Gloss["en"]).Should().BeEquivalentTo("p", "a", "b", "x");
        (await CrdtApi.GetEntry(targetId))!.Senses.Select(s => s.Gloss["en"]).Should().BeEquivalentTo("t", "c", "d", "u");
    }

    [Fact]
    public async Task WordsMergedInFieldWorks_HaveOneTree()
    {
        var sourceId = await CreateEntry("p(a,b),x");
        var targetId = await CreateEntry("t(c),u");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        EditInFieldWorks(() => FwDataApi.EntriesRepository.GetObject(targetId).MergeObject(FwDataApi.EntriesRepository.GetObject(sourceId), true));
        EditInFieldWorks(() => FwSense("t").MergeObject(FwSense("p"), true));
        await Sync(snapshot);

        (await CrdtTree(targetId)).Should().Be(await FwTree(targetId)).And.Contain("a").And.Contain("b");
        (await CrdtApi.GetEntry(targetId))!.Senses.Should().HaveCount(6);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    /// <summary>These have only a text, which is all that tells a merge from a delete</summary>
    [Theory]
    [InlineData("a", "b", "p(b; a),x")]
    [InlineData("a", "p", "p; a(b),x")]
    [InlineData("x", "a", "p(a; x,b)")]
    [InlineData("p", "x", "x; p(a,b)")]
    public async Task WhatFwLiteAddedToASenseThatFieldWorksMergedInTheTree_IsKept(string merged, string into, string expected)
    {
        var entryId = await CreateEntry("p(a,b),x");
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();

        var example = await CrdtApi.CreateExampleSentence(entryId, _ids[merged], new() { Id = Guid.NewGuid(), Sentence = { { "en", new RichString("late", "en") } } });
        EditInFieldWorks(() => FwSense(into).MergeObject(FwSense(merged), true));
        await Sync(snapshot);

        foreach (var api in new IMiniLcmApi[] { CrdtApi, FwDataApi })
        {
            var senses = (await api.GetEntry(entryId))!.Senses;
            Describe(senses).Should().Be(expected);
            senses.Single(s => s.Id == _ids[into]).ExampleSentences.Select(e => e.Id).Should().Equal(example.Id);
        }
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task DryRun_ReportsParentsWithoutStoringThem()
    {
        var entryId = await CreateEntry("p(a,b)");
        var snapshot = await ImportWithoutParents();

        var result = await _fixture.SyncService.SyncDryRun(CrdtApi, FwDataApi, snapshot);

        result.CrdtChanges.Should().Be(2);
        result.CrdtDryRunRecords.Should().HaveCount(2);
        result.FwdataChanges.Should().Be(0);
        (await CrdtTree(entryId)).Should().Be("p,a,b");
    }

    /// <summary>What is under a sense that FieldWorks puts elsewhere keeps FW Lite's order, and a new subsense is where FieldWorks has it</summary>
    [Theory]
    [InlineData("a(b,c),d", "a", "d", 0, "acbd", "d(a(c,b))")]
    [InlineData("a(b,c),d", "a", "d", 0, "acbd", "d(a(c,b))", true)]
    [InlineData("a(b(c,d))", "b", null, 0, "abdc", "b(d,c),a")]
    [InlineData("a(b(c,d,e))", "b", null, 1, "abced", "a,b(c,e,d)")]
    [InlineData("a(b),c", "c", "a", 1, "cab", "a(b,c)")]
    [InlineData("a(b),c,d", "d", "a", 0, "cabd", "c,a(d,b)")]
    // the tree is the same, only the order isn't
    [InlineData("a(b,c,d),e,f", "a", null, 2, "acbdef", "e,f,a(c,b,d)")]
    [InlineData("a(b,c,d),e,f", "a", null, 2, "acbdef", "e,f,a(c,b,d)", true)]
    public async Task SenseMovedInTheTreeInFieldWorks_WhileFwLiteReorders(
        string senses, string moved, string? parent, int index, string order, string expected, bool fromAnOldVersion = false)
    {
        var entryId = await CreateEntry(senses);
        var snapshot = fromAnOldVersion ? await ImportWithoutParents() : await ImportAndGetSnapshot();

        EditInFieldWorks(() =>
        {
            var siblings = parent is null ? FwDataApi.EntriesRepository.GetObject(entryId).SensesOS : FwSense(parent).SensesOS;
            var others = siblings.Where(s => s != FwSense(moved)).ToList();
            siblings.Insert(index < others.Count ? siblings.IndexOf(others[index]) : siblings.Count, FwSense(moved));
        });
        var before = (await CrdtApi.GetEntry(entryId))!;
        await CrdtApi.UpdateEntry(before, before with { Senses = [.. order.Select(name => before.Senses.Single(s => s.Id == _ids[$"{name}"]))] });
        await Sync(snapshot);

        (await FwTree(entryId)).Should().Be(expected);
        (await CrdtTree(entryId)).Should().Be(expected);
        (await CrdtApi.GetEntry(entryId))!.Senses.Select(s => s.Id).Should().Equal((await FwDataApi.GetEntry(entryId))!.Senses.Select(s => s.Id));
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task SenseMovedInFieldWorksAndDeletedInFwLite_LeavesItsSubsensesInItsNewPlace()
    {
        var entryId = await CreateEntry("a(b(c,d)),e");
        var snapshot = await ImportAndGetSnapshot();

        EditInFieldWorks(() => FwDataApi.EntriesRepository.GetObject(entryId).SensesOS.Insert(0, FwSense("b")));
        await CrdtApi.DeleteSense(entryId, _ids["b"]);
        await Sync(snapshot);

        (await FwTree(entryId)).Should().Be("c,d,a,e");
        (await CrdtTree(entryId)).Should().Be("c,d,a,e");
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task ParentMergedIntoItsParentInFieldWorks_KeepsTheOrderOfItsSubsensesFromFwLite()
    {
        var entryId = await CreateEntry("a(b(c,d)),e");
        var snapshot = await ImportAndGetSnapshot();

        EditInFieldWorks(() => FwSense("a").MergeObject(FwSense("b"), true));
        await CrdtApi.MoveSense(entryId, _ids["d"], new BetweenPosition(_ids["b"], _ids["c"]));
        await Sync(snapshot);

        Guid[] expected = [_ids["a"], _ids["d"], _ids["c"], _ids["e"]];
        (await FwDataApi.GetEntry(entryId))!.Senses.Select(s => s.Id).Should().Equal(expected);
        (await CrdtApi.GetEntry(entryId))!.Senses.Select(s => s.Id).Should().Equal(expected);
        (await Sync(await _fixture.RegenerateAndGetSnapshot())).Should().Be(new SyncResult(0, 0));
    }

    private async Task<ProjectSnapshot> ImportAndGetSnapshot()
    {
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        return await _fixture.RegenerateAndGetSnapshot();
    }

    private async Task<ProjectSnapshot> ImportWithoutParents()
    {
        await _fixture.SyncService.Import(CrdtApi, FwDataApi);
        await CrdtApi.CopySenseParents(new Dictionary<Guid, Guid>());
        return await _fixture.RegenerateAndGetSnapshot();
    }

    // a sense inside itself makes LCM loop forever without ever awaiting, so xunit's own timeout wouldn't fire
    private Task<SyncResult> Sync(ProjectSnapshot snapshot)
    {
        return Task.Run(() => _fixture.SyncService.Sync(CrdtApi, FwDataApi, snapshot)).WaitAsync(TimeSpan.FromMinutes(1));
    }

    private ILexSense FwSense(string name) => FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(_ids[name]);

    private void EditInFieldWorks(Action edit)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit", "Undo edit", FwDataApi.Cache.ServiceLocator.ActionHandler, edit);
    }

    private async Task<Guid> CreateEntry(string tree)
    {
        var entry = await FwDataApi.CreateEntry(new Entry { LexemeForm = { { "en", $"entry {Guid.NewGuid()}" } } });
        EditInFieldWorks(() =>
        {
            var lexEntry = FwDataApi.EntriesRepository.GetObject(entry.Id);
            var owners = new Stack<ILcmOwningSequence<ILexSense>>([lexEntry.SensesOS]);
            foreach (var c in tree)
            {
                switch (c)
                {
                    case '(': owners.Push(owners.Peek()[^1].SensesOS); break;
                    case ')': owners.Pop(); break;
                    case ',': break;
                    default:
                        var sense = FwDataApi.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(Guid.NewGuid());
                        owners.Peek().Add(sense);
                        sense.Gloss.set_String(FwDataApi.Cache.DefaultAnalWs, c.ToString());
                        _ids.Add(c.ToString(), sense.Guid);
                        break;
                }
            }
        });
        return entry.Id;
    }

    private async Task<string> CrdtTree(Guid entryId) => Describe((await CrdtApi.GetEntry(entryId))!.Senses);
    private async Task<string> FwTree(Guid entryId) => Describe((await FwDataApi.GetEntry(entryId))!.Senses);

    private async Task<IEnumerable<string>> Numbers(Guid entryId)
    {
        var senses = (await CrdtApi.GetEntry(entryId))!.Senses;
        var numbers = SenseNumbers.Of(senses);
        return senses.Select(s => $"{numbers[s.Id]} {s.Gloss["en"]}");
    }

    private static string Describe(List<Sense> senses)
    {
        var ids = senses.Select(s => s.Id).ToHashSet();
        var children = senses.ToLookup(s => s.ParentSenseId is { } id && ids.Contains(id) ? id : (Guid?)null);
        return DescribeChildren(null);

        string DescribeChildren(Guid? parentId) => string.Join(",", children[parentId].Select(s =>
            children.Contains(s.Id) ? $"{s.Gloss["en"]}({DescribeChildren(s.Id)})" : s.Gloss["en"]));
    }
}
