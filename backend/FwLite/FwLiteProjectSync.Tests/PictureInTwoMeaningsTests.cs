using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>A picture comes back in FW Lite with what it was in, while FieldWorks had moved it. FieldWorks can only have it once.</summary>
[Trait("Category", "Integration")]
public class PictureInTwoMeaningsTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1"));
        await CreateEntry(FwData, "B", Sense("b1"));
        await AddPicture(FwData, "b1", "p");
        await Import();
    }

    public static IEnumerable<object[]> Cases() =>
        from restored in new[] { "word, where the picture was", "older version, and then the word with the picture", "older version" }
        from isSynced in new[] { true, false }
        from merge in new[] { "", "A>B", "B>A", "A>B a1>b1" }
        select new object[] { restored, isSynced, merge };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task APictureThatComesBack_DoesNotStopTheSync(string restored, bool isSynced, string merge)
    {
        if (restored.StartsWith("word"))
        {
            await Crdt.DeleteEntry(Id("B"));
            await FwData.MovePicture(Id("A"), Id("a1"), Id("p"), new(null, null), MoveKind.Reparent);
            await Sync();
            await Sync();
            await Restore("B");
        }
        else
        {
            await FwData.MovePicture(Id("A"), Id("a1"), Id("p"), new(null, null), MoveKind.Reparent);
            await Sync();
            await Crdt.DeleteEntry(Id("A"));
            if (isSynced) await Sync();
            await RestoreOlderVersion("b1");
            if (restored != "older version") await Restore("A");
        }
        if (isSynced) await Sync();
        if (merge != "" && await FwData.GetEntry(Id("A")) is not null && await FwData.GetEntry(Id("B")) is not null)
        {
            MergeInFieldWorks(merge[..1], merge[2..3], merge.Length > 3 ? [("a1", "b1")] : []);
        }

        await Sync();
        await SyncTwice();
        var pictures = (await Crdt.GetAllEntries().ToArrayAsync()).SelectMany(e => e.Senses).SelectMany(s => s.Pictures).ToArray();
        pictures.Should().NotBeEmpty();
        pictures.Should().OnlyHaveUniqueItems(p => p.Id);
    }

    /// <summary>However it got there</summary>
    [Theory]
    [InlineData("A", "B", true)]
    [InlineData("A", "B", false)]
    [InlineData("B", "A", true)]
    [InlineData("B", "A", false)]
    public async Task APictureThatIsInTwoMeanings_DoesNotStopTheSync_WhenFieldWorksMergesTheirWords(string source, string into, bool repeatsMerges)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = repeatsMerges;
        var picture = (await Crdt.GetSense(Id("B"), Id("b1")))!.Pictures.Single();
        await LateMoveSyncTests.Receive(Fixture, DateTimeOffset.UtcNow, (Id("a1"), new LcmCrdt.Changes.CreateSensePictureChange(picture, Id("a1"))));
        MergeInFieldWorks(source, into);

        await Sync();
        await Sync();

        (await Show(FwData)).Should().BeOneOf(into == "A" ? ["A(a1 b1+p)", "A(a1+p b1)"] : ["B(b1+p a1)", "B(b1 a1+p)"]);
    }

    private Task Restore(string entry) => CrdtServices.GetRequiredService<EntryRestoreService>().RestoreEntry(Id(entry));

    private async Task RestoreOlderVersion(string sense)
    {
        var service = CrdtServices.GetRequiredService<VersionRestoreService>();
        foreach (var commitId in (await CrdtServices.GetRequiredService<HistoryService>().GetHistory(Id(sense))).Select(h => h.CommitId).Distinct())
        {
            if ((await service.GetVersionRestores(commitId, Id(sense))).Restore is not { Restored: Sense { Pictures.Count: > 0 } } shown) continue;
            (await service.RestoreVersion(commitId, Id(sense), shown.Undo, shown.CurrentSnapshotId)).Should().BeTrue();
            (await Crdt.GetSense(Id("B"), Id(sense)))!.Pictures.Should().ContainSingle();
            return;
        }
        throw new InvalidOperationException("no version with the picture");
    }
}
