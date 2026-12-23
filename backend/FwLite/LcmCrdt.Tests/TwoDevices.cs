namespace LcmCrdt.Tests;

/// <summary>Two copies of one project that can be edited offline and synced</summary>
public sealed class TwoDevices(MiniLcmApiFixture first, MiniLcmApiFixture second) : IAsyncDisposable
{
    public MiniLcmApiFixture First { get; } = first;
    public MiniLcmApiFixture Second { get; } = second;

    public static async Task<TwoDevices> Create()
    {
        var first = MiniLcmApiFixture.Create();
        await first.InitializeAsync();
        var second = MiniLcmApiFixture.Create(seedWs: false, projectId: first.GetService<CurrentProjectService>().ProjectData.Id);
        await second.InitializeAsync();
        return new TwoDevices(first, second);
    }

    public async Task Sync(bool firstDeviceSyncsFirst = true)
    {
        var (from, to) = firstDeviceSyncsFirst ? (First, Second) : (Second, First);
        await from.DataModel.SyncWith(to.DataModel);
    }

    public async Task ShouldBothHave<T>(Func<MiniLcmApiFixture, Task<T[]>> read, params T[] expected)
    {
        foreach (var device in new[] { First, Second })
        {
            (await read(device)).Should().BeEquivalentTo(expected);
            await device.DataModel.RegenerateSnapshots();
            (await read(device)).Should().BeEquivalentTo(expected, "replaying everything changes nothing");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await First.DisposeAsync();
        await Second.DisposeAsync();
    }
}
