using System.Collections.Concurrent;
using System.Xml.Linq;
using FwDataMiniLcmBridge.Api;
using FwHeadless.Services;
using FwLiteProjectSync;
using FwLiteProjectSync.Tests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.Validators;
using SIL.LCModel.Core.Cellar;
using SyncChecks.Projects;
using Testing.FwHeadless.Services;
using Xunit.Abstractions;

namespace SyncChecks.Simulator;

/// <summary>
/// The histories of <see cref="RandomMergeSyncTests"/>, but FwHeadless' own SyncWorker syncs them. It is interrupted at any point,
/// and its next syncs have to recover: they finish a merge that was saved to FieldWorks, and forget any other.
/// Only Send/Receive, the connection to Lexbox and media are fake, see <see cref="SyncSimulation"/>.
/// Seeds 1 to 7 noticed seven planted faults in the recovery, such as an old snapshot. The rarest needs seed 7: a merge that was never saved, taken for sent.
/// To run other seeds, set MERGE_RECOVERY_SEEDS, for example to 100-199.
/// </summary>
public class RandomMergeRecoveryTests(SyncFixture fixture, SyncSimulationTemplate template, ITestOutputHelper output)
    : RandomMergeSyncTestsBase(fixture, output), IClassFixture<SyncSimulationTemplate>
{
    private SyncSimulation _simulation = null!;
    private AsyncServiceScope _lexbox;
    private CrdtMiniLcmApi? _crdt;
    private FwDataMiniLcmApi? _fwData;
    /// <summary>Until the sync in progress is killed. Null if it isn't.</summary>
    private int? _writesLeft;
    /// <summary>What the merge in progress, or the last one, has read of what FieldWorks users wrote</summary>
    private HashSet<string> _readByMerge = [];
    /// <summary>The same of all merges that were saved to FieldWorks since Lexbox last got one</summary>
    private readonly HashSet<string> _notInLexbox = [];
    private bool _isMerging;
    /// <summary>What FieldWorks users can't edit now without a conflict that the real Send/Receive has to solve</summary>
    private HashSet<Guid> _changedByUnsentMerge = [];
    /// <summary>
    /// Words that FieldWorks has merged or deleted, or whose meanings it has, while Lite can't know it. What Lite adds to them then goes with them,
    /// as if another Lite device had merged them. That has nothing to do with interrupted syncs.
    /// </summary>
    private HashSet<Guid> _goneWithoutLiteKnowing = [];

    [Fact]
    public Task NothingIsLost() => RunSeeds(withDeletes: false);

    [Fact]
    public Task WithDeletes_BothSidesAreTheSame() => RunSeeds(withDeletes: true);

    public static IEnumerable<object[]> Interruptions() =>
        from interruption in Enum.GetNames<Testing.FwHeadless.Services.CrashPoint>().Concat(Enum.GetNames<SendReceiveFault>())
        from repeatsMerges in new[] { false, true }
        select new object[] { interruption, repeatsMerges };

    /// <summary>
    /// Seed 5, history 7 of <see cref="RandomMergeSyncTests"/> before it finished killed syncs, in short: FieldWorks merged B on into C while Lite merged A into it,
    /// and that sync is stopped. If the next one took the merges in FwData for new ones, it would delete A and its meanings again.
    /// </summary>
    [Theory]
    [MemberData(nameof(Interruptions))]
    public async Task BothSidesMerged_AndLiteUndoesItsMergeAfterAStoppedSync(string interruption, bool repeatsMerges)
    {
        IsOff = !repeatsMerges;
        Random = new Random(1);
        await StartHistory();
        await CreateEntry(FwData, "A", Sense("a1", "ea1"), Sense("a2", "ea2"), Sense("a3", "ea3"));
        await CreateEntry(FwData, "B", Sense("b1", "eb1"), Sense("b2", "eb2"));
        await CreateEntry(FwData, "C", Sense("c1", "ec1"));
        await Import();
        await MergeInLite("A", "B", ("a1", "b1"), ("a2", "b2"), ("a3", "b1"));
        MergeInFieldWorks("B", "C");
        if (Enum.TryParse<SendReceiveFault>(interruption, out var fault)) _simulation.Hub.NextFault = fault;
        else _simulation.NextCrash = Enum.Parse<Testing.FwHeadless.Services.CrashPoint>(interruption);
        // Without it there is nothing for hg to merge
        if (fault is SendReceiveFault.MergeFails) _simulation.Hub.BeforeNextSend = () => _simulation.Hub.EditInFieldWorks(fwdata => fwdata);

        (await TrySync())?.Status.Should().NotBe(SyncJobStatusEnum.Success);

        _simulation.Hub.NextFault.Should().BeNull("the fault should have happened");
        _simulation.NextCrash.Should().BeNull("the crash should have happened");
        await Crdt.UndoMergeEntries(Id("A"));
        // The second one settles what FieldWorks makes of a word that is new again
        await Sync();
        await Sync();
        var words = await ShouldBeInSync();
        // Where Lite merged into a word that is merged on, the word is kept and created again. After the undo nothing is in it
        if (IsOff) words = words.Replace(" B()", "");
        words.Should().Be("A(a1:ea1 a2:ea2 a3:ea3) C(c1:ec1 b1:eb1 b2:eb2)");
    }

    /// <summary>
    /// What the server has from FieldWorks and couldn't send to Lexbox is older than what somebody types in Lite before the next sync. So that is the newer text,
    /// whether merges are repeated or not.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATextFromFieldWorksThatLexboxDoesntHaveYet_LosesToANewerOneInLite(bool repeatsMerges)
    {
        IsOff = !repeatsMerges;
        Random = new Random(1);
        await StartHistory();
        CreateCustomFields(CellarPropertyType.String);
        await CreateEntry(FwData, "A", Sense("a1", "ea1"));
        await Import();
        var field = Field(CellarPropertyType.String, ofASense: false);
        await FwData.SetCustomFieldTexts<Entry>(Id("A"), Id("A"), [new(field, "en", new RichString("from FieldWorks", "en"))]);
        _simulation.DuringNextMerge = () =>
        {
            _simulation.LexboxIsDown = true;
            return Task.CompletedTask;
        };
        (await TrySync())!.Status.Should().Be(SyncJobStatusEnum.CrdtSyncFailed);
        PendingMergeService.Exists(_simulation.FwDataProject).Should().BeFalse("the merge itself is done");
        (await Crdt.GetEntry(Id("A")))!.CustomFields!.Texts.Should().NotContainKey(field, "Lexbox doesn't have it");

        await Crdt.SetCustomFieldTexts<Entry>(Id("A"), Id("A"), [new(field, "en", new RichString("from Lite", "en"))]);
        await Sync();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
            (await api.GetEntry(Id("A")))!.CustomFields!.Texts[field]["en"].GetPlainText().Should().Be("from Lite");
    }

    /// <summary>
    /// An undo puts back only what nobody has changed since, as far as its author knows. If the server has a text that Lite doesn't have yet, the undo is newer,
    /// so that text is gone on both sides, and only the history has it.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ATextFromFieldWorks_StaysWhenAMergeIsUndone_IfLiteHadIt(bool repeatsMerges, bool liteHadIt)
    {
        IsOff = !repeatsMerges;
        Random = new Random(1);
        await StartHistory();
        CreateCustomFields(CellarPropertyType.String);
        await CreateEntry(FwData, "A", Sense("a1", "ea1"));
        await CreateEntry(FwData, "B", Sense("b1", "eb1"));
        var field = Field(CellarPropertyType.String, ofASense: false);
        await FwData.SetCustomFieldTexts<Entry>(Id("B"), Id("B"), [new(field, "en", new RichString("of B", "en"))]);
        await Import();
        await MergeInLite("B", "A");
        await FwData.SetCustomFieldTexts<Entry>(Id("A"), Id("A"), [new(field, "en", new RichString("from FieldWorks", "en"))]);
        if (!liteHadIt) _simulation.DuringNextMerge = () => Crdt.UndoMergeEntries(Id("B"));

        await TrySync();
        if (liteHadIt) await Crdt.UndoMergeEntries(Id("B"));
        await Sync();
        await Sync();

        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
            (await api.GetEntry(Id("A")))!.CustomFields!.Texts.GetValueOrDefault(field)?["en"].GetPlainText().Should().Be(liteHadIt ? "from FieldWorks; of B" : null);
    }

    /// <summary>
    /// Several at once, each in projects of its own. Every seed runs without repeating FieldWorks' merges in Lite, as FwHeadless does until that is turned on,
    /// and every second one also with it. Those are other histories, because what somebody does depends on what they see.
    /// </summary>
    private async Task RunSeeds(bool withDeletes)
    {
        var range = (Environment.GetEnvironmentVariable("MERGE_RECOVERY_SEEDS") ?? "4-7").Split('-').Select(int.Parse).ToArray();
        var failures = new ConcurrentBag<string>();
        var runs = Enumerable.Range(range[0], range[^1] - range[0] + 1).SelectMany(seed => seed % 2 == 0 && !RepeatedMerges.ByDefault ? new[] { (seed, true) } : [(seed, true), (seed, false)]);
        await Parallel.ForEachAsync(runs, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, async (run, _) =>
        {
            var (seed, isOff) = run;
            var history = new RandomMergeRecoveryTests(Fixture, template, output) { IsOff = isOff };
            var name = $"Seed {seed}{(isOff ? "" : ", merges are repeated")}";
            try
            {
                await history.RunHistory(seed, withKills: true, withDeletes);
                output.WriteLine($"{name} passed:\n{history.History}\n");
            }
            catch (Exception e)
            {
                failures.Add($"{name}:\n{history.History}\n{e}\n");
            }
            await history.DisposeAsync();
        });
        output.WriteLine(string.Join('\n', failures));
        failures.Should().BeEmpty();
    }

    // A history starts its own simulation
    public override Task InitializeAsync() => Task.CompletedTask;

    public override async Task DisposeAsync()
    {
        if (_simulation is null) return;
        await CloseLexbox();
        _fwData = null;
        await _simulation.DisposeAsync();
        _simulation = null!;
    }

    protected override FwDataMiniLcmApi FwData => _fwData ??= OpenFieldWorks();
    protected override CrdtMiniLcmApi Crdt => _crdt ?? throw new InvalidOperationException("Lexbox isn't open");
    protected override IServiceProvider CrdtServices => _lexbox.ServiceProvider;

    private FwDataMiniLcmApi OpenFieldWorks()
    {
        var api = _simulation.OpenInFieldWorks();
        api.ReadCustomFieldValues = true;
        return api;
    }

    private async Task OpenLexbox()
    {
        (_lexbox, _crdt) = await _simulation.OpenInLexbox();
        // Comments need an author
        await CrdtServices.GetRequiredService<CurrentProjectService>().UpdateLastUser("Test", "test");
    }

    private async Task CloseLexbox()
    {
        if (_crdt is null) return;
        _crdt = null;
        await _lexbox.DisposeAsync();
    }

    protected override async Task StartHistory()
    {
        _simulation = await template.StartSimulation(services => services.Configure<FwLiteProjectSyncConfig>(c => c.RepeatFieldWorksMergesInCrdt = !IsOff).AddScoped<MiniLcmApiValidationWrapperFactory>(sp =>
            new KillingFactory(sp.GetRequiredService<MiniLcmValidators>(), () => _writesLeft-- <= 0 ? throw _simulation.Kill() : false)));
        _writesLeft = null;
        _changedByUnsentMerge = [];
        _goneWithoutLiteKnowing = [];
        _readByMerge = [];
        _notInLexbox.Clear();
        await OpenLexbox();
        foreach (var word in new[] { _simulation.LiteWord, _simulation.FieldWorksWord }) await FwData.DeleteEntry(word.EntryId);
    }

    protected override async Task Import() => await Sync();

    protected override bool RecoversKilledSyncs => true;
    protected override bool IsOnlyInAMerge(string fieldWorksText) => _notInLexbox.Contains(fieldWorksText) || (_isMerging && _readByMerge.Contains(fieldWorksText));

    protected override MediaUri NewMediaUri()
    {
        var id = NewId();
        _simulation.MediaFiles[id] = $"LinkedFiles/Pictures/{id}.png";
        return new(id, _simulation.Config.MediaFileAuthority);
    }

    private async Task FieldWorksSends()
    {
        if (_fwData is null) return;
        await _simulation.SendFromFieldWorks(_fwData);
        _fwData = null;
    }

    /// <summary>Returns null if the sync was killed</summary>
    private async Task<SyncJobResult?> TrySync(bool onlyHarmony = false)
    {
        await FieldWorksSends();
        _readByMerge = [];
        try
        {
            var result = await _simulation.SyncUnlessKilled(onlyHarmony);
            var isPending = PendingMergeService.Exists(_simulation.FwDataProject);
            // One that was killed and isn't pending was never saved
            if (isPending || result?.Status is SyncJobStatusEnum.CrdtSyncFailed) _notInLexbox.UnionWith(_readByMerge);
            else if (result?.Status is SyncJobStatusEnum.Success or SyncJobStatusEnum.SuccessHarmonyOnly) _notInLexbox.Clear();
            return result;
        }
        finally
        {
            _writesLeft = null;
            await CloseLexbox();
            await OpenLexbox();
        }
    }

    protected override async Task<SyncResult> Sync()
    {
        _simulation.LexboxIsDown = false;
        _simulation.Hub.NextFault = null;
        _simulation.NextCrash = null;
        _simulation.Hub.BeforeNextSend = null;
        _simulation.DuringNextMerge = null;
        var result = await TrySync();
        result!.Status.Should().Be(SyncJobStatusEnum.Success, result.Error);
        _changedByUnsentMerge = [];
        _goneWithoutLiteKnowing = [];
        return result.SyncResult!;
    }

    protected override async Task NextSyncShouldDoNothing()
    {
        (await Sync()).Should().Be(new SyncResult(0, 0));
        PendingMergeService.Exists(_simulation.FwDataProject).Should().BeFalse();
    }

    protected override async Task KilledSync(bool withDeletes)
    {
        for (var i = Random.Next(1, 4); i > 0; i--)
        {
            // What an unfinished merge can undo: a word that is edited before and after it, and the undo of a merge that it has
            var edited = await Entries(Crdt) is { Length: > 0 } words ? Names[Pick(words).Id] : null;
            if (edited is not null) await EditTexts(Crdt, "Lite", edited);
            var merged = Random.Next(3) == 0 ? await MergeAnyInLite() : null;
            await InterruptedSync(withDeletes);
            if (edited is not null && (await Entries(Crdt)).Any(e => e.Id == Id(edited))) await EditTexts(Crdt, "Lite", edited);
            if (merged is not null) await UndoMerge(merged);
            for (var edits = Random.Next(3); edits > 0; edits--)
            {
                if (Random.Next(2) == 0) await LiteDoesSomething(withDeletes);
                else await FieldWorksDoesSomething(withDeletes);
            }
            switch (Random.Next(8))
            {
                case 0:
                    Log("FwHeadless starts");
                    if (!PendingMergeService.Exists(_simulation.FwDataProject)) await _simulation.StartFwHeadless();
                    break;
                case 1:
                    Log($"Harmony sync: {(await TrySync(onlyHarmony: true))?.Status}");
                    break;
                case 2 or 3:
                    Log("FwHeadless has a file that isn't committed");
                    _simulation.Hub.HasOtherUncommittedFile = true;
                    break;
                case 4 when Directory.Exists(_simulation.FwDataProject.ProjectFolder):
                    Log("FwHeadless loses its repository");
                    // The merge is gone from FwData then, or everybody has it
                    await FieldWorksSends();
                    _simulation.DeleteRepo();
                    _simulation.Hub.HasOtherUncommittedFile = false;
                    _changedByUnsentMerge = [];
                    break;
            }
        }
    }

    private async Task InterruptedSync(bool withDeletes)
    {
        string interruption;
        var losesLexbox = false;
        switch (Random.Next(4))
        {
            case 0:
                _writesLeft = Random.Next(1, 30);
                interruption = $"killed after {_writesLeft} writes";
                break;
            case 1:
                _simulation.NextCrash = Pick(Enum.GetValues<Testing.FwHeadless.Services.CrashPoint>());
                interruption = $"killed {_simulation.NextCrash}";
                break;
            case 2:
                _simulation.Hub.NextFault = Pick(Enum.GetValues<SendReceiveFault>());
                interruption = $"Send/Receive: {_simulation.Hub.NextFault}";
                break;
            default:
                _simulation.LoseLexboxAfterUpload = Random.Next(2) == 0;
                losesLexbox = !_simulation.LoseLexboxAfterUpload;
                interruption = $"Lexbox is down {(losesLexbox ? "before" : "after")} the upload";
                break;
        }
        Log($"sync, {interruption}");
        var liteEdits = Random.Next(3) == 0;
        _simulation.DuringNextMerge = async () =>
        {
            _simulation.LexboxIsDown = losesLexbox;
            _readByMerge = [.. FieldWorksTexts];
            await NoteWhatIsGone();
            if (!liteEdits) return;
            Log("  during the merge:");
            _isMerging = true;
            await LiteDoesSomething(withDeletes);
            _isMerging = false;
        };
        if (Random.Next(3) == 0)
        {
            _simulation.Hub.BeforeNextSend = () => Task.Run(async () =>
            {
                Log("  during the Send/Receive:");
                NoteUnsentMerge();
                await FieldWorksDoesSomething(withDeletes);
                await FieldWorksSends();
            }).GetAwaiter().GetResult();
        }
        SyncJobResult? result;
        try
        {
            result = await TrySync();
        }
        finally
        {
            _simulation.LexboxIsDown = _simulation.LoseLexboxAfterUpload = false;
        }
        Log($"  {result?.Status.ToString() ?? "killed"}{(PendingMergeService.Exists(_simulation.FwDataProject) ? ", a merge is pending" : "")}");
        NoteUnsentMerge();
        if (!PendingMergeService.Exists(_simulation.FwDataProject)) _goneWithoutLiteKnowing = [];
    }

    protected override bool MayEdit(IMiniLcmApi api, Entry entry) => api == _fwData
        ? !_changedByUnsentMerge.Contains(entry.Id)
        : !_goneWithoutLiteKnowing.Contains(entry.Id) && !entry.Senses.Any(s => _goneWithoutLiteKnowing.Contains(s.Id));

    private async Task NoteWhatIsGone()
    {
        var before = await _simulation.Snapshot();
        var ids = Objects(await File.ReadAllTextAsync(_simulation.FwDataProject.FilePath)).Keys.ToHashSet();
        _goneWithoutLiteKnowing = [.. before.Entries.SelectMany(e => e.Senses.Select(s => s.Id).Append(e.Id)).Where(id => !ids.Contains(id))];
    }

    /// <summary>
    /// Every word that a merge has changed which only FwHeadless' own FwData has, and every word that is linked to one.
    /// Whether such edits survive depends on how Chorus merges, which <see cref="FakeHgHub"/> doesn't do like the real one.
    /// </summary>
    private void NoteUnsentMerge()
    {
        _changedByUnsentMerge = [];
        var file = _simulation.FwDataProject.FilePath;
        if (!File.Exists(file)) file = Path.ChangeExtension(file, "tmp");
        if (!File.Exists(file)) return;
        var (ours, theirs) = (Objects(File.ReadAllText(file)), Objects(_simulation.Hub.ServerFwData));
        var links = new[] { ours, theirs }.SelectMany(objects => objects)
            .Where(o => (string)o.Value.Attribute("class")! is "LexEntry" or "LexSense" or "LexEntryRef" or "LexExampleSentence" or "CmPicture" or "MoStemAllomorph" or "MoStemMsa")
            .SelectMany(o => o.Value.Descendants("objsur").Select(link => (From: o.Key, To: (Guid)link.Attribute("guid")!)))
            .Where(link => ClassOf(link.To) is "LexEntry" or "LexSense" or "LexEntryRef" or "LexExampleSentence" or "CmPicture" or "MoStemAllomorph" or "MoStemMsa")
            .SelectMany(link => new[] { link, (From: link.To, To: link.From) })
            .ToLookup(link => link.From, link => link.To);
        var toVisit = new Stack<Guid>(ours.Keys.Union(theirs.Keys).Where(id =>
            ours.GetValueOrDefault(id)?.ToString(SaveOptions.DisableFormatting) != theirs.GetValueOrDefault(id)?.ToString(SaveOptions.DisableFormatting)));
        while (toVisit.TryPop(out var id))
        {
            if (!_changedByUnsentMerge.Add(id)) continue;
            foreach (var linked in links[id]) toVisit.Push(linked);
        }

        string? ClassOf(Guid id) => (string?)(ours.GetValueOrDefault(id) ?? theirs.GetValueOrDefault(id))?.Attribute("class");
    }

    private static Dictionary<Guid, XElement> Objects(string fwdata) => XDocument.Parse(fwdata).Root!.Elements("rt").ToDictionary(rt => (Guid)rt.Attribute("guid")!);
}
