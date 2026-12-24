namespace SyncChecks.Simulator;

/// <summary>
/// One FwLite user and two FLEx users edit at the same time. The first FLEx user sends before the merge, and the second one during it,
/// when the server has already put the FwLite edits in its own FLEx project. So the server has to merge with that user's work itself.
/// </summary>
public class ThreeUserMerge : IAsyncLifetime
{
    public const string FwLite = "FwLite";
    public const string FlexBefore = "before";
    public const string FlexDuring = "during";
    public const string Server = "FieldWorks Lite";

    public enum Entry
    {
        DifferentFields, SameFieldBefore, SameFieldDuring, FwLiteDeletesBefore, FlexDeletesBefore, FwLiteDeletesDuring, FlexDeletesDuring,
    }

    public const int EntryCount = 7;

    public Simulation Simulation { get; private set; } = null!;
    public FwLiteUser FwLiteUser { get; private set; } = null!;
    public NewClone HubAfterFirstMerge { get; private set; } = null!;
    public int FilesTheServerMerged { get; private set; }
    public string?[][] InHub { get; private set; } = null!;
    public string?[][] InFwLite { get; private set; } = null!;
    public string?[][] OnNewDevice { get; private set; } = null!;
    public string?[][] InFlex { get; private set; } = null!;
    public string[] Merges { get; private set; } = [];
    public int CommitsByAnotherMerge { get; private set; }

    public async Task InitializeAsync()
    {
        Simulation = await Simulation.Start();
        FwLiteUser = await Simulation.AddFwLiteUser(FwLite);
        var before = await Simulation.AddFlexUser(FlexBefore);
        var during = await Simulation.AddFlexUser(FlexDuring);

        await FwLiteUser.SetGloss((int)Entry.DifferentFields, 0, FwLite);
        await FwLiteUser.SetGloss((int)Entry.SameFieldBefore, 0, FwLite);
        await FwLiteUser.SetGloss((int)Entry.SameFieldDuring, 0, FwLite);
        await FwLiteUser.Delete((int)Entry.FwLiteDeletesBefore);
        await FwLiteUser.SetGloss((int)Entry.FlexDeletesBefore, 0, FwLite);
        await FwLiteUser.Delete((int)Entry.FwLiteDeletesDuring);
        await FwLiteUser.SetGloss((int)Entry.FlexDeletesDuring, 0, FwLite);
        before.Edit(cache =>
        {
            cache.SetGloss((int)Entry.DifferentFields, 1, FlexBefore);
            cache.SetGloss((int)Entry.SameFieldBefore, 0, FlexBefore);
            cache.SetGloss((int)Entry.FwLiteDeletesBefore, 0, FlexBefore);
            cache.Entry((int)Entry.FlexDeletesBefore).Delete();
        });
        during.Edit(cache =>
        {
            cache.SetGloss((int)Entry.DifferentFields, 2, FlexDuring);
            cache.SetGloss((int)Entry.SameFieldDuring, 0, FlexDuring);
            cache.SetGloss((int)Entry.FwLiteDeletesDuring, 0, FlexDuring);
            cache.Entry((int)Entry.FlexDeletesDuring).Delete();
        });

        await FwLiteUser.Sync();
        await before.SendReceive();
        var mergedFiles = 0;
        // The server starts with a Send/Receive too, because there is something new on the hub
        Simulation.Server.SendReceives.BeforeNextSendReceive(() => Task.CompletedTask);
        Simulation.Server.SendReceives.BeforeNextSendReceive(async () =>
        {
            await during.SendReceive();
            mergedFiles = PrivateRuntime.CountMergedFiles();
        });
        await Simulation.Server.Merge();
        FilesTheServerMerged = PrivateRuntime.CountMergedFiles() - mergedFiles;
        HubAfterFirstMerge = Simulation.ReadHub();

        // Brings what was sent during the first merge to FwLite
        await Simulation.Server.Merge();
        await FwLiteUser.Sync();
        await during.SendReceive();
        var commits = Simulation.Lexbox.Commits.Count + Simulation.HgHub.CountCommits(SimulatedProject.Code);
        await Simulation.Server.Merge();
        CommitsByAnotherMerge = Simulation.Lexbox.Commits.Count + Simulation.HgHub.CountCommits(SimulatedProject.Code) - commits;

        Merges = Simulation.HgHub.Merges(SimulatedProject.Code);
        var hub = Simulation.ReadHub().Files;
        InHub = Read(entry => hub.HasEntry(entry) ? hub.Glosses(entry) : []);
        var flex = during.ReadFiles();
        InFlex = Read(entry => flex.HasEntry(entry) ? flex.Glosses(entry) : []);
        InFwLite = await Read(FwLiteUser);
        OnNewDevice = await Read(await Simulation.AddFwLiteUser("new device"));
    }

    private static string?[][] Read(Func<int, string?[]> glosses) => [.. Enumerable.Range(0, EntryCount).Select(glosses)];

    private static async Task<string?[][]> Read(FwLiteUser user)
    {
        var entries = new List<string?[]>();
        for (var entry = 0; entry < EntryCount; entry++) entries.Add(await user.Glosses(entry) ?? []);
        return [.. entries];
    }

    public async Task DisposeAsync() => await Simulation.DisposeAsync();
}
