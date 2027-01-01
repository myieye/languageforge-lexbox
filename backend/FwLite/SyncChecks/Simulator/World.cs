using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Simulator;

/// <summary>
/// People who work on one project, a log of what they did, and the judgement of what became of it.
/// Everything the oracle knows comes from the log. It is never told what a sync said.
/// </summary>
public sealed class World : IAsyncDisposable
{
    private const string Lexbox = "Lexbox";
    private const string HgHub = "the hg hub";
    private const string ServerFlex = "the server's FLEx project";
    private const string ServerFwLite = "the server's FwLite project";
    private const int MaxRounds = 6;
    /// <summary>Marks what was wrong before anybody else synced. Later syncs may bring a lost edit back, and hide the bug.</summary>
    public const string RightAfterMerge = " (right after a merge)";

    public const string PendingCommitsSubject = "SyncRepository.CountPendingCommits";

    private const string BeforeMerge = " (before a merge)";

    private readonly Dictionary<string, FwLiteUser> _fwLiteUsers = [];
    private readonly Dictionary<string, FlexUser> _flexUsers = [];
    private readonly List<Finding> _findings = [];
    private readonly RawProject _startFiles;
    private readonly PlaceState _start;
    private int _newDevices;
    private (int Commits, FwLiteUser Device, PlaceState State)? _lastNewDevice;

    private World(Simulation simulation, RawProject startFiles)
    {
        Simulation = simulation;
        _startFiles = startFiles;
        _start = FinalState.Read(startFiles);
    }

    public Simulation Simulation { get; }
    public EditLog Log { get; } = new();

    /// <param name="serverClock">Whose times decide which edit is later when FLEx edits arrive in FwLite</param>
    public static async Task<World> Start(StartProject project = StartProject.Small, DeviceClock? serverClock = null)
    {
        var simulation = await Simulation.Start(project, serverClock);
        var world = new World(simulation, simulation.ReadHub().Files);
        // Otherwise every finding could come from the two ways of reading
        await world.CheckHubs("");
        world._findings.Should().BeEmpty("both hubs have to start with the same data");
        return world;
    }

    public async Task AddFwLiteUser(string name, DeviceClock? clock = null)
    {
        _fwLiteUsers.Add(name, await Simulation.AddFwLiteUser(name, clock));
        Log.Synced(name, Lexbox);
    }

    public async Task AddFlexUser(string name)
    {
        _flexUsers.Add(name, await Simulation.AddFlexUser(name));
        Log.Synced(name, HgHub);
    }

    /// <summary>The parts of speech of the project</summary>
    public IReadOnlyList<Guid> PartsOfSpeech => [.. _startFiles.All("PartOfSpeech").Select(partOfSpeech => partOfSpeech.Guid)];

    public Task<string> EditGloss(string user, int entry, int sense, string writingSystem = "en") =>
        EnterText(user, new(SenseName(entry, sense), FinalState.Gloss, writingSystem), (fwLite, text) => fwLite.SetGloss(entry, sense, text, writingSystem),
            (cache, text) => cache.SetGloss(entry, sense, text, writingSystem));

    public Task<string> EditDefinition(string user, int entry, int sense) =>
        EnterText(user, new(SenseName(entry, sense), FinalState.Definition, "en"),
            (fwLite, text) => fwLite.EditSense(entry, sense, s => s.Definition["en"] = new RichString(text, "en")),
            (cache, text) => cache.SetPlainDefinition(entry, sense, text));

    public Task<string> EditCitationForm(string user, int entry) =>
        EnterText(user, new(EntryName(entry), FinalState.CitationForm, "seh"), (fwLite, text) => fwLite.Edit(entry, e => e.CitationForm["seh"] = text),
            (cache, text) => cache.SetCitationForm(entry, text));

    /// <summary>Only FwLite users can do this so far.</summary>
    public async Task SetPartOfSpeech(string fwLiteUser, int entry, int sense, Guid partOfSpeech)
    {
        var field = new Field(SenseName(entry, sense), FinalState.PartOfSpeech);
        await Edit(fwLiteUser, field, () => _fwLiteUsers[fwLiteUser].Api.SetSensePartOfSpeech(SimulatedProject.SenseId(entry, sense), partOfSpeech));
        Log.SetValue(fwLiteUser, App.FwLite, field, partOfSpeech.ToString());
        await ShouldBeStored(fwLiteUser, field, partOfSpeech.ToString());
    }

    /// <summary>Adds a sense with a gloss. Its name in the log is as good as an id, so a copy of it is found too.</summary>
    public async Task AddSense(string user, int entry)
    {
        var id = Guid.NewGuid();
        var name = SimulatedProject.NameOf("LexSense", id);
        var text = Log.NextText(user);
        if (_fwLiteUsers.TryGetValue(user, out var fwLite)) await fwLite.Edit(entry, e => e.Senses.Add(new Sense { Id = id, Gloss = { ["en"] = text } }));
        else _flexUsers[user].Edit(cache => cache.AddSense(entry, text, id));
        Log.EnterText(user, AppOf(user), new(name, FinalState.Gloss, "en"));
        Log.Create(user, AppOf(user), name);
        Log.SetValue(user, AppOf(user), new(name, Field.Owner), EntryName(entry));
        await ShouldBeStored(user, new(name, FinalState.Gloss, "en"), text);
    }

    /// <summary>Moves a sense to the end of another entry.</summary>
    public async Task MoveSense(string user, int entry, int sense, int targetEntry)
    {
        var field = new Field(SenseName(entry, sense), Field.Owner);
        await Edit(user, field, async () =>
        {
            if (_fwLiteUsers.TryGetValue(user, out var fwLite)) await fwLite.MoveSense(entry, sense, targetEntry);
            else _flexUsers[user].Edit(cache => cache.Entry(targetEntry).SensesOS.Add(cache.Sense(entry, sense)));
        });
        Log.SetValue(user, AppOf(user), field, EntryName(targetEntry));
        await ShouldBeStored(user, field, EntryName(targetEntry));
    }

    public async Task Delete(string user, int entry)
    {
        var name = EntryName(entry);
        var before = await Read(user);
        before.Objects.Should().Contain(name, "it can't be deleted otherwise");
        var senses = before.Lists[name];
        if (_fwLiteUsers.TryGetValue(user, out var fwLite)) await fwLite.Delete(entry);
        else _flexUsers[user].Edit(cache => cache.Entry(entry).Delete());
        Log.Delete(user, AppOf(user), name, [.. senses, .. senses.SelectMany(sense => before.Lists[sense])]);
        (await Read(user)).Objects.Should().NotContain(name, "a delete that didn't happen proves nothing");
    }

    private async Task<string> EnterText(string user, Field field, Func<FwLiteUser, string, Task> inFwLite, Action<LcmCache, string> inFlex)
    {
        // Names the next edit without logging it, because it isn't one until it is made
        var text = Log.NextText(user);
        await Edit(user, field, async () =>
        {
            if (_fwLiteUsers.TryGetValue(user, out var fwLite)) await inFwLite(fwLite, text);
            else _flexUsers[user].Edit(cache => inFlex(cache, text));
        });
        Log.EnterText(user, AppOf(user), field).Should().Be(text);
        await ShouldBeStored(user, field, text);
        return text;
    }

    // If the log were wrong about what the author knew, it would call a lost edit a conflict, or the other way round
    private async Task Edit(string user, Field field, Func<Task> edit)
    {
        var wrong = Judge(user, await Read(user)).Where(finding => finding.Subject == field.Subject).ToArray();
        if (wrong.Length > 0) Assert.Fail($"{user} doesn't have what they should know before they edit it: {string.Join(", ", wrong.Concat(_findings))}");
        await edit();
    }

    private async Task ShouldBeStored(string user, Field field, string? value) =>
        (await Read(user)).Values.GetValueOrDefault(field).Should().Be(value, "an edit that didn't happen proves nothing");

    /// <summary>An FwLite user syncs with Lexbox, and a FLEx user does Send/Receive.</summary>
    public async Task Sync(string user)
    {
        if (_fwLiteUsers.TryGetValue(user, out var fwLite)) await fwLite.Sync();
        else await _flexUsers[user].SendReceive();
        Log.Synced(user, HubOf(user));
    }

    /// <summary>Lexbox stores what the user sends, but they never hear of it.</summary>
    public async Task SyncAndLoseTheAnswer(string fwLiteUser)
    {
        var stored = Simulation.Lexbox.Commits.Count;
        Simulation.Lexbox.LoseNextAnswer();
        await _fwLiteUsers[fwLiteUser].Invoking(user => user.Sync()).Should().ThrowAsync<HttpRequestException>("the user has to notice that something went wrong");
        Simulation.Lexbox.Commits.Count.Should().BeGreaterThan(stored, "Lexbox has to have stored it");
        Log.Synced(fwLiteUser, Lexbox);
    }

    /// <summary>The user edits a gloss when everything is sent, and the app hasn't noted that yet.</summary>
    public async Task SyncAndEditBeforeItIsNoted(string fwLiteUser, int entry, int sense)
    {
        var user = _fwLiteUsers[fwLiteUser];
        var text = Log.NextText(fwLiteUser);
        user.BeforeNoting = () => user.SetGloss(entry, sense, text);
        await user.Sync();
        user.BeforeNoting.Should().BeNull("the edit has to come during the sync");
        Log.Synced(fwLiteUser, Lexbox);
        Log.EnterText(fwLiteUser, App.FwLite, new(SenseName(entry, sense), FinalState.Gloss, "en")).Should().Be(text);
        await ShouldBeStored(fwLiteUser, new(SenseName(entry, sense), FinalState.Gloss, "en"), text);
    }

    /// <summary>Checks what the app tells the user about the edits that Lexbox doesn't have yet.</summary>
    public async Task CheckPendingCommits(string fwLiteUser, int expected)
    {
        var difference = await _fwLiteUsers[fwLiteUser].CountPendingCommits() - expected;
        if (difference > 0) _findings.Add(new Finding(FindingKind.WrongReport, PendingCommitsSubject + " (too many)", difference));
        if (difference < 0) _findings.Add(new Finding(FindingKind.WrongReport, PendingCommitsSubject + " (too few)", -difference));
    }

    /// <summary>
    /// Merges, and checks both hubs before and after it: first that what was sent has arrived, so that the merge has something to do,
    /// and then that everything the server had is everywhere.
    /// </summary>
    /// <param name="meanwhile">What others do when the server has changed its own FLEx project and not yet sent it</param>
    public async Task Merge(Func<Task>? meanwhile = null)
    {
        await CheckHubs(BeforeMerge);
        var steps = Simulation.Server.Steps;
        if (meanwhile is not null) steps.At(MergeStep.Synced, meanwhile);
        await MergeUnchecked();
        steps.NotReached.Should().BeEmpty("the others have to act in the middle of the merge");
        await CheckHubs(RightAfterMerge);
    }

    // In the order of SyncWorker, because someone who sends during the merge doesn't get what the server has yet
    private void LogPulledAndSynced()
    {
        Log.Synced(ServerFlex, HgHub);
        Log.Synced(ServerFwLite, Lexbox);
        Log.Synced(ServerFlex, ServerFwLite);
    }

    private async Task MergeUnchecked()
    {
        LogPulledAndSynced();
        await Simulation.Server.Merge();
        Log.Synced(ServerFlex, HgHub);
        Log.Synced(ServerFwLite, Lexbox);
    }

    /// <summary>The server puts everything in its own two projects, and then can't send it to FLEx users. It has to do that the next time.</summary>
    /// <param name="meanwhile">What others do when the server has changed its own FLEx project and not yet sent it</param>
    /// <param name="cause">Makes the server's Send/Receive fail until it is disposed</param>
    /// <param name="arrived">Whether the hub has everything in spite of that</param>
    public async Task FailToSend(Func<Task> meanwhile, Func<IDisposable> cause, bool arrived = false)
    {
        await CheckHubs(BeforeMerge);
        IDisposable? broken = null;
        Simulation.Server.Steps.At(MergeStep.Synced, async () =>
        {
            await meanwhile();
            broken = cause();
        });
        LogPulledAndSynced();
        var result = await Simulation.Server.Merge();
        broken.Should().NotBeNull("the merge has to come to sending");
        broken!.Dispose();
        // That nothing was sent is checked below, because the log doesn't say that the hub has it
        result.Error.Should().NotBeNull("the server has to notice that sending failed");
        Simulation.Server.TakeLoggedErrors().Should().NotBeEmpty();
        if (arrived) Log.Synced(ServerFlex, HgHub);
        await CheckHubs(" (after a failed merge)");
        if (await Simulation.Server.IsBlocked()) await Simulation.Server.Unblock();
    }

    /// <summary>Something writes the server's .fwdata file while the server has it open, so the server can't save the merge, and mustn't go on.</summary>
    public async Task FailToSaveBecauseTheFlexFileChanged()
    {
        await CheckHubs(BeforeMerge);
        Simulation.Server.Steps.At(MergeStep.Pulled, () =>
        {
            Simulation.Server.TouchFlexFile();
            return Task.CompletedTask;
        });
        LogPulledAndSynced();
        await Simulation.Server.Merge();
        Simulation.Server.TakeLoggedErrors().Should().NotBeEmpty("the server has to notice that it can't save the project");
        await CheckHubs(" (after a failed merge)");
    }

    /// <summary>The server can't open its FLEx project, and has to leave everything as it is.</summary>
    public async Task FailToOpenFlexProject()
    {
        await CheckHubs(BeforeMerge);
        using (Simulation.Server.OpenInAnotherProgram()) await Simulation.Server.Merge();
        Simulation.Server.TakeLoggedErrors().Should().NotBeEmpty("the server has to notice that it can't open the project");
        await CheckHubs(" (after a failed merge)");
    }

    /// <summary>A merge after a kill that the log doesn't know the outcome of: what the hubs hold is only judged after it.</summary>
    public async Task MergeAfterUnknownCrash()
    {
        LogPulledAndSynced();
        await Simulation.Server.Merge();
        Log.Synced(ServerFlex, HgHub);
        Log.Synced(ServerFwLite, Lexbox);
        await CheckHubs(RightAfterMerge);
    }

    public async Task CrashDuringMerge(CrashPoint point)
    {
        await CheckHubs(BeforeMerge);
        LogPulledAndSynced();
        await Simulation.CrashDuringMerge(point);
        if (point >= CrashPoint.Sent) Log.Synced(ServerFlex, HgHub);
        if (point is CrashPoint.HalfNoted or CrashPoint.Published or CrashPoint.Noted) Log.Synced(ServerFwLite, Lexbox);
        await CheckHubs(" (after a crash)");
    }

    /// <summary>
    /// Someone edits in FwLite when the server has synced and sent, but not yet noted what is synced. That edit reaches the server's project
    /// before the note, because the server also syncs with Lexbox on its own.
    /// </summary>
    public async Task MergeWithLateEdit(string fwLiteUser, Func<Task> edit)
    {
        await CheckHubs(BeforeMerge);
        LogPulledAndSynced();
        Simulation.Server.Steps.At(MergeStep.Sent, async () =>
        {
            await edit();
            await Sync(fwLiteUser);
            await Simulation.Server.SyncWithLexboxOnly();
        });
        await Simulation.Server.Merge();
        Simulation.Server.Steps.NotReached.Should().BeEmpty("the edit has to come in the middle of the merge");
        Log.Synced(ServerFlex, HgHub);
        Log.Synced(ServerFwLite, Lexbox);
        await CheckHubs(RightAfterMerge);
    }

    private async Task CheckHubs(string when)
    {
        var files = Simulation.ReadHub().Files;
        AddFindings(HgHub, FinalState.Read(files));
        _findings.AddRange(FindDamage(files, Log.KnownTo(HgHub)).Select(AddWhen));
        AddFindings(Lexbox, (await ReadNewDevice()).State);

        void AddFindings(string hub, PlaceState state) => _findings.AddRange(Judge(hub, state).Select(AddWhen));
        Finding AddWhen(Finding finding) => finding with { Subject = finding.Subject + when };
    }

    private IEnumerable<Finding> FindDamage(RawProject files, EditLog log) => UntouchedData.FindDamage(_startFiles, files, log)
        .Concat(Ownership.FindNewBreaks(_startFiles, files).Select(id => new Finding(FindingKind.BrokenOwnership, files.Objects.GetValueOrDefault(id)?.Class ?? "(missing object)")));

    /// <summary>What is wrong in one place, given what has reached it. That one of two edits had to lose is only reported at the end.</summary>
    private IEnumerable<Finding> Judge(string place, PlaceState state) => new Oracle(Log.KnownTo(place), _start).Judge(state).Where(finding => !IsConflict(finding));

    private static bool IsConflict(Finding finding) => finding.Kind is FindingKind.OverwrittenByConflict or FindingKind.OverwrittenByDelete;

    /// <summary>Everybody syncs until there is nothing left to sync, and then every place is judged.</summary>
    /// <param name="conflicts">The edits that have to lose because others were made at the same time</param>
    public async Task<PlaceState> SettleAndJudge(string scenario, params Finding[] conflicts)
    {
        await Settle();
        List<PlaceState> places = [];
        var files = Simulation.ReadHub().Files;
        places.Add(FinalState.Read(files));
        _findings.AddRange(FindDamage(files, Log));
        foreach (var user in _flexUsers.Values)
        {
            places.Add(FinalState.Read(user.ReadFiles()));
            _findings.AddRange(RawComparison.FindDamage(files, user.ReadFiles()));
        }
        foreach (var user in _fwLiteUsers.Values) places.Add(await Read(user));
        var (device, state) = await ReadNewDevice();
        places.Add(state);
        _lastNewDevice = null;
        await device.ReplayHistory();
        places.Add(await Read(device));

        foreach (var user in _fwLiteUsers.Values) _findings.AddRange(user.TakeLoggedErrors());
        _findings.AddRange(Simulation.Server.TakeLoggedErrors());
        // The same finding in several places, or at several times, is one
        var all = _findings.Concat(new Oracle(Log, _start).Judge([.. places]))
            .GroupBy(finding => (finding.Kind, finding.Subject)).Select(same => same.MaxBy(finding => finding.Count)!).ToList();
        // What the last merge left behind is still wrong when the next one starts
        all.RemoveAll(finding => finding.Subject.EndsWith(BeforeMerge)
            && all.Contains(finding with { Subject = finding.Subject.Replace(BeforeMerge, RightAfterMerge) }));
        Verdict.AssertOnlyKnownFailures(scenario, [.. all.Where(finding => !IsConflict(finding))], SimulatorKnownFailures.All);
        all.Where(IsConflict).Should().BeEquivalentTo(conflicts, "the scenario has to say which edits lose");
        return places[0];
    }

    private async Task Settle()
    {
        for (var round = 0; round < MaxRounds; round++)
        {
            var before = CountCommits();
            foreach (var user in _fwLiteUsers.Keys) await Sync(user);
            foreach (var user in _flexUsers.Keys) await Sync(user);
            await MergeUnchecked();
            if (CountCommits() == before) return;
        }
        _findings.Add(new Finding(FindingKind.NeverSettles, "(project)"));
    }

    private (int, int) CountCommits() => (Simulation.Lexbox.Commits.Count, Simulation.HgHub.CountCommits(SimulatedProject.Code));

    public async Task<PlaceState> Read(string user) =>
        _fwLiteUsers.TryGetValue(user, out var fwLite) ? await Read(fwLite) : FinalState.Read(_flexUsers[user].ReadFiles());

    private async Task<PlaceState> Read(FwLiteUser user)
    {
        // Only what is stored counts
        await user.Restart();
        var entries = await user.Entries();
        _findings.AddRange(FinalState.FindEqualOrder(entries));
        return FinalState.Read(entries);
    }

    private async Task<(FwLiteUser Device, PlaceState State)> ReadNewDevice()
    {
        // Lexbox only ever adds commits, so another new device would get the same
        if (_lastNewDevice is not { } last || last.Commits != Simulation.Lexbox.Commits.Count)
        {
            var device = await Simulation.AddFwLiteUser($"new device {++_newDevices}");
            last = (Simulation.Lexbox.Commits.Count, device, await Read(device));
            _lastNewDevice = last;
        }
        return (last.Device, last.State);
    }

    private App AppOf(string user) => _fwLiteUsers.ContainsKey(user) ? App.FwLite : App.Flex;

    private string HubOf(string user) => AppOf(user) == App.FwLite ? Lexbox : HgHub;

    public static string EntryName(int entry) => SimulatedProject.NameOf("LexEntry", SimulatedProject.EntryId(entry));

    public static string SenseName(int entry, int sense) => SimulatedProject.NameOf("LexSense", SimulatedProject.SenseId(entry, sense));

    public ValueTask DisposeAsync() => Simulation.DisposeAsync();
}
