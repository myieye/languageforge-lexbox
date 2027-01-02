using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>FieldWorks has nothing like a default view. A sync with it leaves the view alone</summary>
public class DefaultViewSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>
{
    [Fact]
    public async Task TheDefaultView_IsNoDifference_AndStays()
    {
        await fixture.FwDataApi.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        await fixture.RegenerateAndGetSnapshot();
        await fixture.Services.GetRequiredService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Manager);
        await fixture.CrdtApi.SetDefaultView(nameof(ViewBase.FieldWorks));

        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(fixture.FwDataApi.Project);
        (await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot!)).Should().BeEquivalentTo(new SyncResult(0, 0));

        (await fixture.CrdtApi.GetDefaultView()).Should().Be(nameof(ViewBase.FieldWorks));
        await fixture.Awaiting(f => ((IMiniLcmApi)f.FwDataApi).GetDefaultView()).Should().ThrowAsync<NotSupportedException>();
    }
}
