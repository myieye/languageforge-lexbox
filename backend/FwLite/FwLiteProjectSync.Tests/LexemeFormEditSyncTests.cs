using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Harmony;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SIL.Harmony;

namespace FwLiteProjectSync.Tests;

public class LexemeFormEditSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>
{
    /// <summary>A stamp on the sync's own write would look like somebody typed FieldWorks' text</summary>
    [Fact]
    public async Task ASyncThatChangesTheLexemeForm_LeavesNoStamp()
    {
        var entry = await fixture.FwDataApi.CreateEntry(new Entry { LexemeForm = { ["en"] = "sing" } });
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var lastSync = await fixture.RegenerateAndGetSnapshot();
        var after = entry.Copy();
        after.LexemeForm["en"] = "sang";
        await fixture.FwDataApi.UpdateEntry(entry, after);

        await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, lastSync);

        (await fixture.CrdtApi.GetEntry(entry.Id))!.LexemeForm["en"].Should().Be("sang");
        await using var dbContext = await fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        (await dbContext.Set<Commit>().AsNoTracking().ToArrayAsync())
            .Should().NotBeEmpty().And.OnlyContain(c => c.Metadata[LexemeFormEdit.MetadataKey] == null);
    }
}
