using LcmCrdt.Changes;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Lab;

/// <summary>Experiment, never to be merged. Two copies of one project that are edited offline and then synced</summary>
public sealed class LabDevices(MiniLcmApiFixture first, MiniLcmApiFixture second) : IAsyncDisposable
{
    public MiniLcmApiFixture First { get; } = first;
    public MiniLcmApiFixture Second { get; } = second;

    public static async Task<LabDevices> Create()
    {
        var first = MiniLcmApiFixture.Create();
        await first.InitializeAsync();
        var second = MiniLcmApiFixture.Create(seedWs: false, projectId: first.GetService<CurrentProjectService>().ProjectData.Id);
        await second.InitializeAsync();
        return new LabDevices(first, second);
    }

    public async Task Sync(bool firstDeviceSyncsFirst = true)
    {
        var (from, to) = firstDeviceSyncsFirst ? (First, Second) : (Second, First);
        await from.DataModel.SyncWith(to.DataModel);
    }

    /// <summary>Checks both devices, and again after each has replayed its whole history</summary>
    public async Task ShouldBothHave(Func<MiniLcmApiFixture, Task<string>> read, string expected)
    {
        foreach (var device in new[] { First, Second })
        {
            (await read(device)).Should().Be(expected);
            await device.DataModel.RegenerateSnapshots();
            (await read(device)).Should().Be(expected, "replaying everything changes nothing");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await First.DisposeAsync();
        await Second.DisposeAsync();
    }
}

public static class LabDeviceExtensions
{
    public static Guid ClientId(this MiniLcmApiFixture device) => device.GetService<CurrentProjectService>().ProjectData.ClientId;

    public static Task Add(this MiniLcmApiFixture device, params IChange[] changes) =>
        device.DataModel.AddChanges(device.ClientId(), changes);

    public static async Task<Entry> SeedEntry(this MiniLcmApiFixture device, string word = "word")
    {
        return await device.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = word },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" } }]
        });
    }

    /// <summary>As the restore on claude/restore-entry does: undelete the entry and its senses, content untouched</summary>
    public static Task RestoreEntry(this MiniLcmApiFixture device, Entry entry) =>
        device.Add([new LabUndeleteEntryChange(entry.Id), .. entry.Senses.Select(s => new LabUndeleteSenseChange(s.Id))]);
}
