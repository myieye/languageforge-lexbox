using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt.Tests;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using SIL.Harmony;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

public class RandomLateFwTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Histories()
    {
        var fixture = new SyncFixture();
        await fixture.InitializeAsync();
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        var snapshot = await fixture.RegenerateAndGetSnapshot();
        async Task<int> Sync()
        {
            var result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot);
            snapshot = await fixture.RegenerateAndGetSnapshot();
            return result.CrdtChanges + result.FwdataChanges;
        }
        var tests = new RandomLateTests(output)
        {
            Server = new Node(fixture.Services.GetRequiredService<DataModel>(), fixture.CrdtApi, fixture.Services),
            Fw = new FieldWorks(fixture.FwDataApi, Sync),
        };
        await tests.Histories();
        await fixture.DisposeAsync();
    }
}
