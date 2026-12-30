using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Merging;
using LcmCrdt.Tests.Merging;
using LcmCrdt.Tests.Utils;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Homographs;

/// <summary>
/// Which numbers homographs get, on every device and also after replaying everything. A state such as <c>a1 b2</c> has the entries that aren't deleted.
/// That FieldWorks agrees is tested in FwLiteProjectSync.Tests.
/// </summary>
public class HomographReactionTests(MergeDevices devices) : IClassFixture<MergeDevices>, IAsyncLifetime
{
    private const int OldApp = LcmCrdtKernel.HomographsModelVersion - 1;
    private readonly Dictionary<string, Guid> _ids = [];
    // The tests share the devices, so each has its own headwords
    private readonly string _prefix = Guid.NewGuid().ToString("N");

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => Task.CompletedTask;

    private Guid Id(string name) => _ids.TryGetValue(name, out var id) ? id : _ids[name] = Guid.NewGuid();
    private string Form(string form) => form.Length == 0 ? "" : _prefix + form;

    private IChange Create(string name, string form = "x", MorphTypeKind type = MorphTypeKind.Stem, string? citation = null, int number = 0) =>
        new CreateEntryChange(new Entry
        {
            Id = Id(name),
            LexemeForm = { { "en", Form(form) } },
            CitationForm = citation is null ? new() : new() { { "en", Form(citation) } },
            MorphType = type
        }) { HomographNumber = number };

    private IChange Patch(string name, Action<JsonPatchDocument<Entry>> edit)
    {
        var patch = new JsonPatchDocument<Entry>();
        edit(patch);
        return new JsonPatchChange<Entry>(Id(name), patch);
    }

    private IChange Rename(string name, string form) => Patch(name, p => p.Replace(e => e.LexemeForm["en"], Form(form)));
    private IChange Number(string name, int number) => Patch(name, p => p.Replace(e => e.HomographNumber, number));
    private IChange Delete(string name) => new DeleteChange<Entry>(Id(name));

    private Task Write(params IChange[] changes) => devices.Server.Commit(devices.Now(), changes);
    private Task WriteWithOldApp(params IChange[] changes) => CommitAs(OldApp, devices.Now(), changes);

    private Task CommitAs(int version, DateTimeOffset time, params IChange[] changes)
    {
        var commit = SyncedCommit.Create(new HybridDateTime(time, 0), changes);
        foreach (var change in commit.ChangeEntities) change.AuthoredModelVersion = version;
        return ((ISyncable)devices.Server.Fixture.DataModel).AddRangeFromSync([commit]);
    }

    /// <summary>
    /// What an older app has in its database. It stores a missing number as 0, and those before December 2026 lose every member they don't know.
    /// </summary>
    private static IChange StoredByOldApp(IChange change)
    {
        string[] known = ["$type", nameof(CreateEntryChange.LexemeForm), nameof(CreateEntryChange.CitationForm), nameof(CreateEntryChange.LiteralMeaning),
            nameof(CreateEntryChange.Note), nameof(CreateEntryChange.MorphType), nameof(CreateEntryChange.HomographNumber), nameof(CreateEntryChange.EntityId)];
        var options = TestJsonOptions.Harmony();
        var json = JsonSerializer.SerializeToNode(change, options)!.AsObject();
        foreach (var unknown in json.Select(p => p.Key).Except(known).ToArray()) json.Remove(unknown);
        json.TryAdd(nameof(CreateEntryChange.HomographNumber), 0);
        return json.Deserialize<IChange>(options)!;
    }

    private async Task ShouldBe(string expected)
    {
        await devices.SyncAll();
        (await devices.ShouldAgree(async device =>
        {
            var numbers = (await device.Words()).Entries.ToDictionary(e => e.Id, e => e.HomographNumber);
            foreach (var id in _ids.Values.Where(numbers.ContainsKey)) ((Entry)(await device.Latest(id))!).HomographNumber.Should().Be(numbers[id]);
            return string.Join(' ', _ids.Where(i => numbers.ContainsKey(i.Value)).OrderBy(i => i.Key, StringComparer.Ordinal).Select(i => i.Key + numbers[i.Value]));
        })).Should().Be(expected);
    }

    [Fact]
    public async Task AWordThatAnOlderAppReceivedIsNumberedAfterItsUpdate()
    {
        await Write(StoredByOldApp(Create("a")));
        await Write(StoredByOldApp(Create("b")));
        await ShouldBe("a1 b2");
    }

    [Fact]
    public async Task TheFirstOneGetsItsNumberWithTheSecond()
    {
        await Write(Create("a"));
        await ShouldBe("a0");
        await Write(Create("b"));
        await ShouldBe("a1 b2");
        await Write(Create("c"));
        await ShouldBe("a1 b2 c3");
    }

    [Theory]
    [InlineData("a", "b1 c2")]
    [InlineData("b", "a1 c2")]
    [InlineData("c", "a1 b2")]
    public async Task WhenOneOfThreeGoes_TheOthersMoveUp(string deleted, string expected)
    {
        await Write(Create("a"), Create("b"), Create("c"));
        await Write(Delete(deleted));
        await ShouldBe(expected);
    }

    [Fact]
    public async Task TheLastOneHasNoNumber()
    {
        await Write(Create("a"), Create("b"));
        await Write(Delete("a"));
        await ShouldBe("b0");
    }

    [Fact]
    public async Task ANewHeadwordLeavesOneGroupAndJoinsAnother()
    {
        await Write(Create("a"), Create("b"), Create("c"), Create("d", "y"));
        await Write(Rename("a", "y"));
        await ShouldBe("a2 b1 c2 d1");
        await Write(Patch("b", p => p.Replace(e => e.CitationForm["en"], Form("y"))));
        await ShouldBe("a2 b3 c0 d1");
        await Write(Patch("b", p => p.Remove(e => e.CitationForm["en"])));
        await ShouldBe("a2 b2 c1 d1");
    }

    [Fact]
    public async Task ALexemeFormUnderACitationFormDoesNotCount()
    {
        await Write(Create("a"), Create("b", "y", citation: "x"), Create("c", "y"));
        await ShouldBe("a1 b2 c0");
        await Write(Rename("b", "z"));
        await ShouldBe("a1 b2 c0");
    }

    [Fact]
    public async Task OnlyMorphTypesOfTheSameOrderAreHomographs()
    {
        await Write(Create("stem"), Create("root", type: MorphTypeKind.Root), Create("suffix", type: MorphTypeKind.Suffix), Create("unknown", type: MorphTypeKind.Unknown));
        await ShouldBe("root2 stem1 suffix0 unknown3");
        await Write(Patch("root", p => p.Replace(e => e.MorphType, MorphTypeKind.Suffix)));
        await ShouldBe("root2 stem1 suffix1 unknown2");
        await Write(Patch("stem", p => p.Replace(e => e.MorphType, MorphTypeKind.Root)));
        await ShouldBe("root2 stem1 suffix1 unknown2");
    }

    [Fact]
    public async Task EntriesWithoutAHeadwordAreNoHomographs()
    {
        await Write(Create("a", ""), Create("b", ""), Create("c"), Create("d"));
        await ShouldBe("a0 b0 c1 d2");
        await Write(Rename("d", ""));
        await ShouldBe("a0 b0 c0 d0");
    }

    /// <summary>LibLCM compares exactly</summary>
    [Fact]
    public async Task CaseAndSpacesMakeADifference()
    {
        await Write(Create("a", "x"), Create("b", "X"), Create("c", "x "));
        await ShouldBe("a0 b0 c0");
    }

    [Fact]
    public async Task TwoPeopleAddTheSameWordOffline()
    {
        await devices.SyncAll();
        var (first, second) = (devices.Now(), devices.Now());
        await devices.Ann.Commit(second, Create("ann"));
        await devices.Ben.Commit(first, Create("ben"));
        await ShouldBe("ann2 ben1");
    }

    [Fact]
    public async Task ACommitThatArrivesLateComesBetweenTheOthers()
    {
        await Write(Create("a"));
        var (late, later) = (devices.Now(), devices.Now());
        await Write(Create("b"));
        await Write(Create("c"));
        await ShouldBe("a1 b2 c3");
        await devices.Ann.Commit(late, Create("late"));
        await ShouldBe("a1 b3 c4 late2");
        await devices.Ben.Commit(later, Delete("a"));
        await ShouldBe("b2 c3 late1");
    }

    [Theory]
    [InlineData("a")]
    [InlineData("b")]
    [InlineData("d")]
    public async Task ARestoredOneGetsItsPlaceBack(string deleted)
    {
        await Write(Create("a"), Create("b"), Create("c"), Create("d"));
        await Write(Delete(deleted));
        await Write(Patch(deleted, p => p.Replace(e => e.DeletedAt, null)));
        await ShouldBe("a1 b2 c3 d4");
    }

    [Fact]
    public async Task ARestoredPairGetsItsNumbersBack()
    {
        await Write(Create("a"), Create("b"));
        await Write(Delete("a"));
        await ShouldBe("b0");
        await Write(Patch("a", p => p.Replace(e => e.DeletedAt, null)));
        await ShouldBe("a1 b2");
    }

    [Fact]
    public async Task OneThatIsCreatedAgainJoinsTheOthers()
    {
        await Write(Create("a"), Create("b"), Create("c"));
        await Write(Delete("a"));
        await Write(Create("a"));
        await ShouldBe("a3 b1 c2");
    }

    [Fact]
    public async Task AMergeAndItsUndo()
    {
        await Write(Create("a"), Create("b"), Create("c"));
        await Write(EntryMerge.MergeEntries(Id("a"), Id("c")));
        await ShouldBe("b1 c2");
        await Write(await MergeWriter.Undo(devices.Server, Id("a")));
        await ShouldBe("a1 b2 c3");
    }

    /// <summary>The app that deletes the word doesn't know that another one was merged into it, so that one comes back, in the same commit</summary>
    [Fact]
    public async Task AWordThatComesBackWhenTheOtherIsDeleted_GetsItsPlaceBack()
    {
        await Write(Create("a"), Create("b"), Create("c"));
        await Write(EntryMerge.MergeEntries(Id("a"), Id("b")));
        await ShouldBe("b1 c2");
        await WriteWithOldApp(Delete("b"));
        await ShouldBe("a1 c2");
    }

    /// <summary>What somebody ordered in FieldWorks comes as a number for each word that changed, in any order</summary>
    [Fact]
    public async Task ANewOrderArrives()
    {
        string[] names = ["a", "b", "c", "d"];
        foreach (var target in new int[][] { [2, 1, 3, 4], [1, 3, 2, 4], [3, 1, 2, 4], [2, 3, 4, 1], [4, 3, 2, 1], [1, 4, 2, 3] })
        {
            foreach (var reverse in new[] { false, true })
            {
                _ids.Clear();
                await Write([.. names.Select(n => Create(n, target.Aggregate("", (s, t) => s + t) + reverse))]);
                var changes = names.Index().Where(n => target[n.Index] != n.Index + 1).Select(n => Number(n.Item, target[n.Index]));
                foreach (var change in reverse ? changes.Reverse() : changes) await Write(change);
                await ShouldBe(string.Join(' ', names.Index().Select(n => n.Item + target[n.Index])));
            }
        }
        await Write(Delete("a"));
        await ShouldBe("b3 c1 d2");
        await Write(Create("e", "1423True"));
        await ShouldBe("b3 c1 d2 e4");
    }

    [Fact]
    public async Task ANumberThatComesWithANewHeadwordIsKept()
    {
        await Write(Create("a"), Create("b", "y"), Create("c", "y"));
        await Write(Patch("c", p =>
        {
            p.Replace(e => e.LexemeForm["en"], Form("x"));
            p.Replace(e => e.HomographNumber, 5);
        }));
        await ShouldBe("a0 b0 c5");
        await Write(Create("d"));
        await ShouldBe("a1 b0 c3 d2");
    }

    /// <summary>FieldWorks can have the same number twice where the CRDT sees one group. If one of them had to give way, the sync would never settle</summary>
    [Fact]
    public async Task WrittenNumbersDontPushOthersAway()
    {
        await Write(Create("a"), Create("b"), Create("c"), Create("d"));
        await Write(Number("c", 1));
        await Write(Number("d", 2));
        await ShouldBe("a1 b2 c1 d2");
    }

    /// <summary>FieldWorks can number by another writing system, or have wrong numbers. Changing them here would only bring them back at every sync</summary>
    [Fact]
    public async Task ImportedNumbersStay()
    {
        await Write(Create("a"), Create("b"), Create("c", "y", number: 4), Create("d", "z", number: 2), Create("e", "z", number: 2));
        await ShouldBe("a1 b2 c4 d2 e2");
        // What an import adds when a 0 in FieldWorks is wrong, see BulkCreateEntries
        await Write(Number("a", 0), Number("b", 0));
        await ShouldBe("a0 b0 c4 d2 e2");
    }

    [Fact]
    public async Task WrongNumbersAreCorrectedWhenTheGroupChanges()
    {
        await Write(Create("a"), Create("b", number: 7), Create("c", number: 7));
        await Write(Create("d"));
        await ShouldBe(_ids["b"] < _ids["c"] ? "a1 b3 c4 d2" : "a1 b4 c3 d2");
    }

    /// <summary>Or an upgrade would change numbers that were synced with FieldWorks</summary>
    [Fact]
    public async Task WhatOldAppsDidStaysAsItWas()
    {
        await WriteWithOldApp(Create("a"), Create("b", number: 2), Number("a", 1), Create("c", number: 3));
        await WriteWithOldApp(Delete("a"));
        await ShouldBe("b2 c3");
        await WriteWithOldApp(Rename("c", "y"));
        await ShouldBe("b2 c3");
        await Write(Create("d"));
        await ShouldBe("b2 c3 d1");
        await Write(Create("e", "y"));
        await ShouldBe("b2 c2 d1 e1");
    }

    /// <summary>A 0 only leaves it to the replay in a change of a new app. Before, it was the number, also a wrong one that an import took over</summary>
    [Fact]
    public async Task ZerosFromBeforeStay()
    {
        await WriteWithOldApp(Create("a"), Create("b"));
        await WriteWithOldApp(Create("c", number: 1));
        await ShouldBe("a0 b0 c1");
    }

    [Fact]
    public async Task AnotherDefaultVernacularChangesNothingByItself()
    {
        await using var fixture = MiniLcmApiFixture.Create();
        await fixture.InitializeAsync();
        var fr = await fixture.Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "fr", Name = "French", Abbreviation = "fr", Font = "Arial" });
        var a = await fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "x", ["fr"] = "one" } });
        var b = await fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "x", ["fr"] = "two" } });
        await fixture.Api.MoveWritingSystem(fr.WsId, WritingSystemType.Vernacular, new(null, "en"));
        (await fixture.Api.GetWritingSystems()).Vernacular[0].WsId.Code.Should().Be("fr");

        var c = await fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "x", ["fr"] = "one" } });

        async Task<int> NumberOf(Entry entry) => (await fixture.Api.GetEntry(entry.Id))!.HomographNumber;
        (await NumberOf(b)).Should().Be(2);
        new[] { await NumberOf(a), await NumberOf(c) }.Should().Equal(1, 2);
        await fixture.DataModel.RegenerateSnapshots();
        new[] { await NumberOf(a), await NumberOf(b), await NumberOf(c) }.Should().Equal(1, 2, 2);
    }
}
