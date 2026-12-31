using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;
using static LcmCrdt.Tests.StoredFormats.ForkFormats;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>LAB ONLY. The same cases as RealReversalTests on claude/lab-stored-formats-real</summary>
public class ForkReversalCasesTests
{
    private sealed class Project(TwoDevices devices, Entry word) : IAsyncDisposable
    {
        public TwoDevices Devices => devices;
        public Entry Word => word;
        public Guid Sense(int i) => word.Senses[i - 1].Id;
        private string Name(Guid sense) => word.Senses.FindIndex(s => s.Id == sense) is >= 0 and var i ? $"s{i + 1}" : "?";
        public ReversalEntry Entry(string form, params Guid[] senses) => new() { Id = Guid.NewGuid(), WritingSystem = "en", Form = Plain(("en", form)), SenseIds = [.. senses] };

        private Task Has(string expected, Func<MiniLcmApiFixture, Guid, Task<ReversalEntry?>> get, ReversalEntry[] entries) => devices.ShouldBothHave(async d =>
        {
            List<string> read = [];
            foreach (var entry in entries)
            {
                var e = await get(d, entry.Id);
                var parent = entries.FirstOrDefault(p => p.Id == e?.ParentId)?.Form["en"];
                read.Add(e is null ? "-" : $"{Show(e.Form)}{(e.ParentId is null ? "" : $" under {parent}")} [{string.Join(",", e.SenseIds.Select(Name))}]");
            }
            return [string.Join(" | ", read)];
        }, expected);

        /// <summary>What the API returns</summary>
        public Task Reads(string expected, params ReversalEntry[] entries) => Has(expected, (d, id) => d.Api.GetReversalEntry(id), entries);
        /// <summary>What is stored</summary>
        public Task Stores(string expected, params ReversalEntry[] entries) =>
            Has(expected, async (d, id) => await d.DataModel.GetLatest<ReversalEntry>(id) is { DeletedAt: null } e ? e : null, entries);

        public static async Task<Project> Create()
        {
            var devices = await TwoDevices.Create();
            return new Project(devices, await devices.First.Word("word", senses: 3));
        }

        public async Task Start(params ReversalEntry[] entries)
        {
            await devices.First.Add([.. entries.Select(e => new CreateReversalEntryChange(e))]);
            await devices.Sync();
        }

        public ValueTask DisposeAsync() => devices.DisposeAsync();
    }

    private static IChange SetForm(ReversalEntry e, string ws, string text) =>
        new JsonPatchChange<ReversalEntry>(e.Id, new JsonPatchDocument<ReversalEntry>().Add(r => r.Form[ws], text));

    /// <summary>The index has no name, description or list here</summary>
    [Fact]
    public async Task RoundTrip_IndexEntrySubentryPartOfSpeechAndSensesInOrder()
    {
        await using var p = await Project.Create();
        var top = p.Entry("top", p.Sense(3), p.Sense(1)) with { Form = Plain(("en", "top"), ("fr", "haut")), PartOfSpeechId = Guid.NewGuid() };
        var sub = p.Entry("sub", p.Sense(2)) with { ParentId = top.Id };
        await p.Start(top, sub);
        await p.Reads("en=top,fr=haut [s3,s1] | en=sub under top [s2]", top, sub);
        foreach (var device in new[] { p.Devices.First, p.Devices.Second })
        {
            (await device.Api.GetReversalEntry(top.Id))!.PartOfSpeechId.Should().Be(top.PartOfSpeechId);
            (await device.Api.GetReversalIndexes()).Should().Equal(new ReversalIndex("en", 2));
        }
    }

    private static async Task TwoEdits(bool firstIsEarlier, Func<Project, ReversalEntry, IChange> onFirst, Func<Project, ReversalEntry, IChange> onSecond, string expected)
    {
        await using var p = await Project.Create();
        var start = p.Entry("old", p.Sense(1));
        await p.Start(start);
        await p.Devices.AtOnce(firstIsEarlier, [onFirst(p, start)], [onSecond(p, start)]);
        await p.Reads(expected, start);
        await p.Stores(expected, start);
    }

    [Theory, InlineData(true, "en=two [s1]"), InlineData(false, "en=one [s1]")]
    public Task TwoPeople_TheSameLanguage_TheLaterWins(bool firstIsEarlier, string expected) =>
        TwoEdits(firstIsEarlier, (_, e) => SetForm(e, "en", "one"), (_, e) => SetForm(e, "en", "two"), expected);

    [Theory, InlineData(true), InlineData(false)]
    public Task TwoPeople_TwoLanguages(bool firstIsEarlier) =>
        TwoEdits(firstIsEarlier, (_, e) => SetForm(e, "fr", "one"), (_, e) => SetForm(e, "en", "two"), "en=two,fr=one [s1]");

    /// <summary>Each was put after s1, so the later one is right behind it</summary>
    [Theory, InlineData(true, "en=old [s1,s3,s2]"), InlineData(false, "en=old [s1,s2,s3]")]
    public Task TwoPeople_LinkTwoSenses(bool firstIsEarlier, string expected) => TwoEdits(firstIsEarlier,
        (p, e) => new AddReversalSenseChange(e.Id, p.Sense(2), p.Sense(1)), (p, e) => new AddReversalSenseChange(e.Id, p.Sense(3), p.Sense(1)), expected);

    [Theory, InlineData(true), InlineData(false)]
    public async Task AnEntryDeletedByOneAndEditedByAnother_IsDeleted(bool deleteIsEarlier)
    {
        await using var p = await Project.Create();
        var start = p.Entry("old", p.Sense(1));
        await p.Start(start);
        await p.Devices.AtOnce(deleteIsEarlier, [new DeleteChange<ReversalEntry>(start.Id)], [SetForm(start, "en", "new")]);
        await p.Reads("-", start);
        await p.Stores("-", start);
    }

    [Fact]
    public async Task ASenseDeletedAndRestored()
    {
        await using var p = await Project.Create();
        var start = p.Entry("old", p.Sense(1), p.Sense(2));
        await p.Start(start);
        await p.Devices.First.Add(new DeleteChange<Sense>(p.Sense(1)));
        await p.Devices.Sync();
        await p.Reads("en=old [s2]", start);
        await p.Stores("en=old [s1,s2]", start);
        await p.Devices.First.Add(Undelete<Sense>(p.Sense(1)));
        await p.Devices.Sync();
        await p.Reads("en=old [s1,s2]", start);
    }

    [Fact]
    public async Task AWordDeleted()
    {
        await using var p = await Project.Create();
        var start = p.Entry("old", p.Sense(1), p.Sense(2));
        await p.Start(start);
        await p.Devices.First.Add(new DeleteChange<Entry>(p.Word.Id));
        await p.Devices.Sync();
        await p.Reads("en=old []", start);
        await p.Stores("en=old [s1,s2]", start);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ASenseDeletedByOneAndLinkedByAnother(bool deleteIsEarlier)
    {
        await using var p = await Project.Create();
        var start = p.Entry("old", p.Sense(1));
        await p.Start(start);
        await p.Devices.AtOnce(deleteIsEarlier, [new DeleteChange<Sense>(p.Sense(2))], [new AddReversalSenseChange(start.Id, p.Sense(2), p.Sense(1))]);
        await p.Reads("en=old [s1]", start);
        await p.Stores("en=old [s1,s2]", start);
    }

    [Theory, InlineData(true, "en=x under y [] | en=y []"), InlineData(false, "en=x [] | en=y under x []")]
    public async Task TwoEntriesMovedIntoEachOther_KeepTheEarlierMove(bool firstIsEarlier, string expected)
    {
        await using var p = await Project.Create();
        var (x, y) = (p.Entry("x"), p.Entry("y"));
        await p.Start(x, y);
        await p.Devices.AtOnce(firstIsEarlier, [new SetReversalEntryParentChange(x.Id, y.Id)], [new SetReversalEntryParentChange(y.Id, x.Id)]);
        await p.Reads(expected, x, y);
        await p.Stores(expected, x, y);
    }

    [Fact]
    public async Task AParentDeleted()
    {
        await using var p = await Project.Create();
        var top = p.Entry("top");
        var sub = p.Entry("sub", p.Sense(1)) with { ParentId = top.Id };
        await p.Start(top, sub);
        await p.Devices.First.Add(new DeleteChange<ReversalEntry>(top.Id));
        await p.Devices.Sync();
        await p.Reads("- | en=sub [s1]", top, sub);
        await p.Stores("- | en=sub under top [s1]", top, sub);
    }

    /// <summary>
    /// The merge doesn't change reversal entries. The entries keep the id of the merged sense, and GetReversalEntry leaves it out;
    /// GetReversalIndexRows, for the reversal index screen, follows the merge.
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ASenseMergedByOneAndLinkedByAnother(bool mergeIsEarlier)
    {
        await using var p = await Project.Create();
        var (linked, other) = (p.Entry("linked", p.Sense(1)), p.Entry("other"));
        await p.Start(linked, other);
        await p.Devices.AtOnce(mergeIsEarlier, [new MergeChange<Sense>(p.Sense(1), p.Sense(2))], [new AddReversalSenseChange(other.Id, p.Sense(1), null)]);
        await p.Reads("en=linked [] | en=other []", linked, other);
        await p.Stores("en=linked [s1] | en=other [s1]", linked, other);
        foreach (var device in new[] { p.Devices.First, p.Devices.Second })
        {
            (await device.Api.GetReversalIndexRows("en", [linked.Id, other.Id])).SelectMany(r => r.Words).Select(w => w.SenseId).Should().Equal(p.Sense(2), p.Sense(2));
        }
    }
}
