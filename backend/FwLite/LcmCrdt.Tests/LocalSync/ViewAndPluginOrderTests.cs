using MiniLcm.Media;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

/// <summary>Rows are stored in the order they arrived in, which differs between devices that hold the same commits.</summary>
public class ViewAndPluginOrderTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.Parse("8f0a3c52-71d6-4b0e-9a35-5d2be1c47f60");
    private readonly MiniLcmApiFixture _first = CreateFixture(ProjectId);
    private readonly MiniLcmApiFixture _second = CreateFixture(ProjectId, seedWs: false);

    public async Task InitializeAsync()
    {
        foreach (var device in (MiniLcmApiFixture[])[_first, _second])
        {
            await device.InitializeAsync();
            await device.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Manager);
        }
    }

    public async Task DisposeAsync()
    {
        await _first.DisposeAsync();
        await _second.DisposeAsync();
    }

    [Fact]
    public async Task ViewsAndPluginsThatTwoDevicesAddedOffline_HaveTheSameOrder()
    {
        await _second.DataModel.SyncWith(_first.DataModel);
        // Random ids, so that several of each make it all but certain that the order of arrival isn't the order of the ids
        for (var i = 0; i < 4; i++)
        {
            await AddOneOfEach(_first.Api);
            await AddOneOfEach(_second.Api);
        }

        await _first.DataModel.SyncWith(_second.DataModel);

        var views = await _first.Api.GetCustomViews().Select(v => v.Id).ToArrayAsync();
        var plugins = await _first.Api.GetPlugins().Select(p => p.Id).ToArrayAsync();
        views.Should().HaveCount(8);
        plugins.Should().HaveCount(8);
        (await _second.Api.GetCustomViews().Select(v => v.Id).ToArrayAsync()).Should().Equal(views);
        (await _second.Api.GetPlugins().Select(p => p.Id).ToArrayAsync()).Should().Equal(plugins);
    }

    private static async Task AddOneOfEach(IMiniLcmApi api)
    {
        await api.CreateCustomView(new CustomView { Id = Guid.NewGuid(), Name = "same", Base = ViewBase.FwLite, EntryFields = [], SenseFields = [], ExampleFields = [] });
        await api.CreatePlugin(new Plugin { Id = Guid.NewGuid(), Name = "same", MediaUri = new MediaUri(Guid.NewGuid(), "test.lexbox.org") });
    }
}
