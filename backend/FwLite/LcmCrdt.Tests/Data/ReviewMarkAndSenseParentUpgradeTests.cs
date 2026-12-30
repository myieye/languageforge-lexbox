using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;

namespace LcmCrdt.Tests.Data;

public class ReviewMarkAndSenseParentUpgradeTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>
    /// An app from before the reviewed mark or before subsenses stores their changes without applying them, and goes on editing the same word.
    /// After its update it has what a device has that always knew them.
    /// </summary>
    [Theory]
    [InlineData(LcmCrdtKernel.ReviewedMarkModelVersion - 1, "SetReviewMarkChange", "SetParentChange:Sense")]
    [InlineData(LcmCrdtKernel.SubsensesModelVersion - 1, "SetParentChange:Sense")]
    public async Task ChangesStoredByAnAppOneVersionOlder_AreAppliedAfterTheUpgrade(int version, params string[] unknown)
    {
        var (parent, subsense) = (Guid.NewGuid(), Guid.NewGuid());
        var entry = await _fixture.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", "word" } },
            Senses = [new Sense { Id = parent, Gloss = { { "en", "parent" } } }, new Sense { Id = subsense, Gloss = { { "en", "subsense" } } }]
        });
        var seen = (await _fixture.DbContext.Set<SIL.Harmony.Commit>().Select(c => c.Id).ToArrayAsync());
        var markId = ReviewMark.IdFor(entry.Id);
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new SetReviewMarkChange(markId, entry.Id, seen));
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new SetSenseParentChange(subsense, parent));
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new SetReviewMarkChange(markId, entry.Id, null, removed: true));
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new SetReviewMarkChange(markId, entry.Id, seen));
        await _fixture.Api.UpdateSense(entry.Id, subsense, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        string[] types = ["Entry", "Sense", "ReviewMark"];
        async Task<string[]> Stored() => [.. (await Task.WhenAll(types.Select(SnapshotRows))).SelectMany(r => r)];
        var expected = await Stored();
        expected.Should().Contain(row => row.Contains("\"ParentSenseId\"")).And.Contain(row => row.Contains("\"Seen\""));

        // What the old app has: every commit, but nothing of what it can't apply
        if (unknown.Contains("SetReviewMarkChange"))
        {
            await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"ReviewMark\"");
            await _fixture.DbContext.Database.ExecuteSqlAsync($"DELETE FROM \"Snapshots\" WHERE \"TypeName\" = 'ReviewMark'");
        }
        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE \"Snapshots\" SET \"Entity\" = json_remove(\"Entity\", '$.Obj.ParentSenseId') WHERE \"TypeName\" = 'Sense'");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE \"Sense\" SET \"ParentSenseId\" = NULL");
        (await OlderApp.StoreChanges(_fixture, version)).Should().BeEquivalentTo(unknown);
        await OlderApp.StoreModelVersion(_fixture.DataModel, version);
        (await _fixture.Api.GetSense(entry.Id, subsense))!.ParentSenseId.Should().BeNull();

        var result = await _fixture.DataModel.ReconcileModelVersions();

        result.StoredVersion.Should().Be(version);
        result.FullRegeneration.Should().BeFalse();
        var upgraded = (await _fixture.Api.GetSense(entry.Id, subsense))!;
        upgraded.ParentSenseId.Should().Be(parent);
        upgraded.Gloss["en"].Should().Be("edited");
        (await _fixture.DbContext.Set<ReviewMark>().SingleAsync()).Seen.Should().Equal(seen);
        (await Stored()).Should().BeEquivalentTo(expected);
        await _fixture.DataModel.RegenerateSnapshots();
        (await Stored()).Should().BeEquivalentTo(expected);
    }

    private async Task<string[]> SnapshotRows(string typeName)
    {
        return await _fixture.DbContext.Database.SqlQuery<string>($"""
            SELECT "EntityId" || ' ' || "CommitId" || ' ' || "EntityIsDeleted" || ' ' || "References" || ' ' || "Entity" AS "Value"
            FROM (
                SELECT s.*, row_number() OVER (PARTITION BY s."EntityId" ORDER BY c."DateTime" DESC, c."Counter" DESC, c."Id" DESC) AS "Rank"
                FROM "Snapshots" s JOIN "Commits" c ON c."Id" = s."CommitId"
                WHERE s."TypeName" = {typeName}
            )
            WHERE "Rank" = 1
            """).ToArrayAsync();
    }
}
