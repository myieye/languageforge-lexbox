using System.Text.Json;
using LcmCrdt.Lab;
using LcmCrdt.Tests.LocalSync;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Lab;

/// <summary>
/// Experiment, never to be merged. Can waiting work live beside the dictionary without losing anything?
/// "Finding" tests pin behaviour that is a problem, so the experiment's doc can point at them.
/// </summary>
public class LabReviewTests : IAsyncLifetime
{
    private const string Ana = "ana";
    private const string Ben = "ben";
    private const string Manager = "manager";
    private static readonly Guid ProjectId = Guid.NewGuid();

    // the manager's device, a contributor's, and what Lexbox stores
    private readonly MiniLcmApiFixture _manager = LocalSyncTestHelpers.CreateFixture(ProjectId);
    private readonly MiniLcmApiFixture _contributor = LocalSyncTestHelpers.CreateFixture(ProjectId, seedWs: false);
    private readonly MiniLcmApiFixture _server = LocalSyncTestHelpers.CreateFixture(ProjectId, seedWs: false);
    private LabReview _managerReview = null!;
    private LabReview _contributorReview = null!;

    public async Task InitializeAsync()
    {
        foreach (var fixture in (MiniLcmApiFixture[])[_manager, _contributor, _server]) await fixture.InitializeAsync();
        _managerReview = Review(_manager);
        _contributorReview = Review(_contributor);
        await SyncBoth();
    }

    public async Task DisposeAsync()
    {
        foreach (var fixture in (MiniLcmApiFixture[])[_manager, _contributor, _server]) await fixture.DisposeAsync();
    }

    private static LabReview Review(MiniLcmApiFixture fixture) =>
        new(fixture.Api, fixture.DataModel, ClientId(fixture));

    private static Guid ClientId(MiniLcmApiFixture fixture) =>
        fixture.GetService<CurrentProjectService>().ProjectData.ClientId;

    private Task Sync(MiniLcmApiFixture device, Func<ServerCommit, ServerCommit?>? rule = null) =>
        device.DataModel.SyncWith(new Lexbox(_server.DataModel, _server.HarmonyConfig.JsonSerializerOptions, rule));

    private async Task SyncBoth()
    {
        await Sync(_manager);
        await Sync(_contributor);
        await Sync(_manager);
    }

    /// <summary>Lexbox: commits cross as JSON, and it reads them without knowing any change type.</summary>
    private class Lexbox(DataModel store, JsonSerializerOptions options, Func<ServerCommit, ServerCommit?>? rule) : ISyncable
    {
        public async Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits)
        {
            var sent = commits.ToArray();
            var received = JsonSerializer.Deserialize<ServerCommit[]>(JsonSerializer.Serialize(sent, options))!;
            // the real endpoint takes a push whole or not at all
            var kept = received.Select(c => rule is null ? c : rule(c) ?? throw new UnauthorizedAccessException()).ToArray();
            await ((ISyncable)store).AddRangeFromSync(JsonSerializer.Deserialize<Commit[]>(JsonSerializer.Serialize(kept), options)!);
            return sent;
        }

        public Task<SyncState> GetSyncState() => store.GetSyncState();
        public async Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads) =>
            LocalSyncTestHelpers.JsonRoundTrip(await store.GetChanges(otherHeads), options);
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => remoteModel.SyncWith(this);
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => ValueTask.FromResult(true);
    }

    private static Entry Word(string word, params string[] glosses) => new()
    {
        Id = Guid.NewGuid(),
        LexemeForm = { { "en", word } },
        Senses = [.. glosses.Select(gloss => new Sense { Id = Guid.NewGuid(), Gloss = { { "en", gloss } } })]
    };

    private async Task<Entry> LiveWord(string word, params string[] glosses)
    {
        var entry = await _manager.Api.CreateEntry(Word(word, glosses));
        await SyncBoth();
        return entry;
    }

    private static Entry Change(Entry entry, Action<Entry> change)
    {
        var copy = entry.Copy();
        change(copy);
        return copy;
    }

    private static void AddSense(Entry entry, string gloss) =>
        entry.Senses.Add(new Sense { Id = Guid.NewGuid(), EntryId = entry.Id, Gloss = { { "en", gloss } } });

    private static string[] Glosses(Entry? entry) => entry!.Senses.Select(s => s.Gloss["en"]).ToArray();

    private async Task<Entry?> EverywhereTheSame(Guid entryId)
    {
        await SyncBoth();
        await SyncBoth();
        var onManager = await _manager.Api.GetEntry(entryId);
        (await _contributor.Api.GetEntry(entryId)).Should().BeEquivalentTo(onManager);
        await _manager.DataModel.RegenerateSnapshots();
        (await _manager.Api.GetEntry(entryId)).Should().BeEquivalentTo(onManager, "a replay must give the same result");
        return onManager;
    }

    // ---- work that depends on waiting work

    [Fact]
    public async Task WaitingWorkIsNotLive()
    {
        var live = await LiveWord("cat", "animal");
        var newWord = Word("dog", "animal");
        await _contributorReview.Suggest(live, Change(live, e => e.LexemeForm["en"] = "kat"), Ana);
        await _contributorReview.Suggest(null, newWord, Ana);

        (await EverywhereTheSame(live.Id))!.LexemeForm["en"].Should().Be("cat");
        (await EverywhereTheSame(newWord.Id)).Should().BeNull();
    }

    [Fact]
    public async Task SenseAddedToOwnWaitingWord_ComesAlongOnApproval()
    {
        var word = Word("dog", "animal");
        var id = await _contributorReview.Suggest(null, word, Ana);
        await _contributorReview.Revise(id, Change(word, e => AddSense(e, "to follow")));
        await SyncBoth();

        (await _managerReview.Approve(id, Manager)).Outcome.Should().Be(LabApproveOutcome.Applied);

        Glosses(await EverywhereTheSame(word.Id)).Should().Equal("animal", "to follow");
    }

    [Fact]
    public async Task SenseAddedToSomeoneElsesWaitingWord_WaitsForThatWord()
    {
        var word = Word("dog", "animal");
        var first = await _contributorReview.Suggest(null, word, Ana);
        var second = await _contributorReview.Suggest(word, Change(word, e => AddSense(e, "to follow")), Ben);
        await SyncBoth();

        (await _managerReview.Approve(second, Manager)).Outcome.Should().Be(LabApproveOutcome.EntryNotLive);
        (await _managerReview.Get(second)).Status.Should().Be(LabSuggestionStatus.Waiting);
        await _managerReview.Approve(first, Manager);
        (await _managerReview.Approve(second, Manager)).Outcome.Should().Be(LabApproveOutcome.Applied);

        Glosses(await EverywhereTheSame(word.Id)).Should().Equal("animal", "to follow");
    }

    [Fact]
    public async Task EditOnTopOfSomeoneElsesWaitingEdit_IsAConflictUntilTheFirstIsApproved()
    {
        var live = await LiveWord("cat", "animal");
        var step1 = Change(live, e => e.Senses[0].Gloss["en"] = "small animal");
        var step2 = Change(step1, e => e.Senses[0].Gloss["en"] = "small furry animal");
        var first = await _contributorReview.Suggest(live, step1, Ana);
        var second = await _contributorReview.Suggest(step1, step2, Ben);
        await SyncBoth();

        (await _managerReview.Approve(second, Manager)).Outcome.Should().Be(LabApproveOutcome.Conflict);
        await _managerReview.Approve(first, Manager);
        (await _managerReview.Approve(second, Manager)).Outcome.Should().Be(LabApproveOutcome.Applied);

        Glosses(await EverywhereTheSame(live.Id)).Should().Equal("small furry animal");
    }

    [Fact]
    public async Task ExampleBelowADeletedMeaning_IsAConflict()
    {
        var live = await LiveWord("cat", "animal", "whip");
        var id = await _contributorReview.Suggest(live, Change(live, e => e.Senses[1].ExampleSentences.Add(
            new ExampleSentence { Id = Guid.NewGuid(), SenseId = e.Senses[1].Id, Sentence = { { "en", new RichString("the cat hurt") } } })), Ana);
        await SyncBoth();
        await _manager.Api.DeleteSense(live.Id, live.Senses[1].Id);

        (await _managerReview.Approve(id, Manager)).Outcome.Should().Be(LabApproveOutcome.Conflict);
    }

    [Fact]
    public async Task LinkToAWaitingWord_WaitsForThatWord()
    {
        var live = await LiveWord("catfish", "fish");
        var waiting = Word("cat", "animal");
        var first = await _contributorReview.Suggest(null, waiting, Ana);
        var second = await _contributorReview.Suggest(live,
            Change(live, e => e.Components.Add(ComplexFormComponent.FromEntries(e, waiting))), Ana);
        await SyncBoth();

        (await _managerReview.Approve(second, Manager)).Outcome.Should().Be(LabApproveOutcome.NeedsOtherEntry);
        await _managerReview.Approve(first, Manager);
        (await _managerReview.Approve(second, Manager)).Outcome.Should().Be(LabApproveOutcome.Applied);

        (await EverywhereTheSame(live.Id))!.Components.Should().ContainSingle(c => c.ComponentEntryId == waiting.Id);
    }

    // ---- approval after later edits

    [Fact]
    public async Task LateApproval_KeepsLaterEditsToOtherFields()
    {
        var live = await LiveWord("cat", "animal");
        var id = await _contributorReview.Suggest(live, Change(live, e => AddSense(e, "whip")), Ana);
        await SyncBoth();
        await _manager.Api.UpdateEntry(live, Change(live, e => e.Senses[0].Gloss["en"] = "small animal"));

        (await _managerReview.Approve(id, Manager)).Outcome.Should().Be(LabApproveOutcome.Applied);

        Glosses(await EverywhereTheSame(live.Id)).Should().Equal("small animal", "whip");
    }

    [Fact]
    public async Task LateApproval_NoticesALaterEditToTheSameField()
    {
        var live = await LiveWord("cat", "animal");
        var id = await _contributorReview.Suggest(live, Change(live, e => e.Senses[0].Gloss["en"] = "pet"), Ana);
        await SyncBoth();
        await _manager.Api.UpdateEntry(live, Change(live, e => e.Senses[0].Gloss["en"] = "small animal"));

        var result = await _managerReview.Approve(id, Manager);
        result.Outcome.Should().Be(LabApproveOutcome.Conflict);
        result.Paths.Should().ContainSingle().Which.Should().Contain("Gloss");
        Glosses(await EverywhereTheSame(live.Id)).Should().Equal("small animal");

        await _managerReview.Approve(id, Manager, useSuggestion: true);
        Glosses(await EverywhereTheSame(live.Id)).Should().Equal("pet");
    }

    [Fact]
    public async Task Finding_AnOfflineEditOlderThanTheApproval_LosesWithoutAWarning()
    {
        var live = await LiveWord("cat", "animal");
        var id = await _contributorReview.Suggest(live, Change(live, e => e.Senses[0].Gloss["en"] = "pet"), Ana);
        await SyncBoth();
        // written before the approval, arrives after it
        await _contributor.Api.UpdateEntry(live, Change(live, e => e.Senses[0].Gloss["en"] = "small animal"));

        (await _managerReview.Approve(id, Manager)).Outcome.Should().Be(LabApproveOutcome.Applied);

        // the same as any two edits today: the later commit wins, and here that is the approval
        Glosses(await EverywhereTheSame(live.Id)).Should().Equal("pet");
    }

    [Fact]
    public async Task TwoManagersApproveTheSameNewWordOffline_GivesOneWord()
    {
        var word = Word("dog", "animal", "to follow");
        var id = await _managerReview.Suggest(null, word, Ana);
        await SyncBoth();

        await _managerReview.Approve(id, Manager);
        await _contributorReview.Approve(id, "manager 2");

        Glosses(await EverywhereTheSame(word.Id)).Should().Equal("animal", "to follow");
        (await _manager.Api.GetAllEntries().ToArrayAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task Finding_ApprovedAndDeclinedOffline_CanSayDeclinedWhileTheWorkIsLive()
    {
        var word = Word("dog", "animal");
        var id = await _managerReview.Suggest(null, word, Ana);
        await SyncBoth();

        await _managerReview.Approve(id, Manager);
        await _contributorReview.Decline(id, "manager 2");

        (await EverywhereTheSame(word.Id)).Should().NotBeNull();
        (await _managerReview.Get(id)).Status.Should().Be(LabSuggestionStatus.Declined);
    }

    [Fact]
    public async Task Finding_RevisingOneSuggestionOnTwoDevices_LosesOneOfThem()
    {
        var live = await LiveWord("cat", "animal");
        var id = await _managerReview.Suggest(live, live, Ana);
        await SyncBoth();

        await _managerReview.Revise(id, Change(live, e => e.LexemeForm["en"] = "kat"));
        await _contributorReview.Revise(id, Change(live, e => e.Senses[0].Gloss["en"] = "pet"));
        await SyncBoth();
        await _managerReview.Approve(id, Manager);

        var result = await EverywhereTheSame(live.Id);
        Glosses(result).Should().Equal("pet");
        result!.LexemeForm["en"].Should().Be("cat", "the other device's work was replaced as a whole");
    }

    [Fact]
    public async Task OneSuggestionPerDevice_KeepsBoth()
    {
        var live = await LiveWord("cat", "animal");
        var first = await _managerReview.Suggest(live, Change(live, e => e.LexemeForm["en"] = "kat"), Ana);
        var second = await _contributorReview.Suggest(live, Change(live, e => e.Senses[0].Gloss["en"] = "pet"), Ana);
        await SyncBoth();

        await _managerReview.Approve(first, Manager);
        (await _managerReview.Approve(second, Manager)).Outcome.Should().Be(LabApproveOutcome.Applied);

        var result = await EverywhereTheSame(live.Id);
        Glosses(result).Should().Equal("pet");
        result!.LexemeForm["en"].Should().Be("kat");
    }

    // ---- older apps

    /// <summary>Renaming the type is what an app without it sees: a type it can't find.</summary>
    private async Task SyncToOlderApp(Commit[] commits)
    {
        var options = _contributor.HarmonyConfig.JsonSerializerOptions;
        var json = JsonSerializer.Serialize(commits, options).Replace("\"Lab", "\"FromTheFutureLab");
        await ((ISyncable)_contributor.DataModel).AddRangeFromSync(JsonSerializer.Deserialize<Commit[]>(json, options)!);
    }

    [Fact]
    public async Task OlderApp_KeepsSuggestionsUnreadAndShowsTheApprovedWork()
    {
        var word = Word("dog", "animal");
        var before = await _contributor.DataModel.GetSyncState();
        var id = await _managerReview.Suggest(null, word, Ana);
        await SyncToOlderApp((await _manager.DataModel.GetChanges(before)).MissingFromClient);
        (await _contributor.Api.GetEntry(word.Id)).Should().BeNull();
        (await _contributor.DbContext.Set<ChangeEntity<IChange>>().AsNoTracking().ToArrayAsync())
            .Should().ContainSingle(c => c.Change is OpaqueChange);

        before = await _contributor.DataModel.GetSyncState();
        await _managerReview.Approve(id, Manager);
        await SyncToOlderApp((await _manager.DataModel.GetChanges(before)).MissingFromClient);
        Glosses(await _contributor.Api.GetEntry(word.Id)).Should().Equal("animal");
    }

    [Fact]
    public async Task Finding_AHoldFlagOnNormalCommits_IsLiveInTodaysApp()
    {
        var word = Word("dog", "animal");
        // variant C or drafts stored as ordinary changes plus "hold this": today's code knows no such flag
        await _manager.DataModel.AddChange(ClientId(_manager), new LcmCrdt.Changes.CreateEntryChange(word),
            new CommitMetadata { ExtraMetadata = { ["hold"] = "true" } });

        (await EverywhereTheSame(word.Id)).Should().NotBeNull();
    }

    // ---- what the server can check

    private static ServerCommit? RefuseLiveEdits(ServerCommit commit) =>
        LabServerRule.Accepts(commit, Ana, needsApproval: true) ? commit : null;

    [Fact]
    public async Task Server_TakesASuggestion()
    {
        var word = Word("dog", "animal");
        await _contributorReview.Suggest(null, word, Ana);
        await Sync(_contributor, RefuseLiveEdits);
        await Sync(_manager);
        (await _manager.DataModel.QueryLatest<LabSuggestion>().ToArrayAsync()).Should().ContainSingle(s => s.EntryId == word.Id);
    }

    [Theory]
    [InlineData("live edit")]
    [InlineData("own approval")]
    [InlineData("someone else's name")]
    public async Task Server_RefusesWhatNeedsAManager(string what)
    {
        var live = await LiveWord("cat", "animal");
        var id = await _managerReview.Suggest(live, live, Ana);
        await SyncBoth();
        if (what == "live edit") await _contributor.Api.UpdateEntry(live, Change(live, e => e.LexemeForm["en"] = "kat"));
        if (what == "own approval") await _contributorReview.Decline(id, Manager);
        if (what == "someone else's name") await _contributorReview.Suggest(live, live, Ben);

        await FluentActions.Awaiting(() => Sync(_contributor, RefuseLiveEdits)).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task Finding_ServerHidingSuggestions_SendsTheHistoryAgainOnEverySync()
    {
        await LiveWord("cat", "animal");
        await _managerReview.Suggest(null, Word("dog", "animal"), Ana);
        await _manager.Api.CreateEntry(Word("cow", "animal"));
        await Sync(_manager);
        var hiding = new HidingLexbox(_server.DataModel);

        await _contributor.DataModel.SyncWith(hiding);
        await _contributor.DataModel.SyncWith(hiding);
        await _contributor.DataModel.SyncWith(hiding);

        (await _contributor.DataModel.QueryLatest<LabSuggestion>().ToArrayAsync()).Should().BeEmpty();
        hiding.Sent[1].Should().BeGreaterThan(1, "nothing is new, but the counts never match");
        hiding.Sent[2].Should().Be(hiding.Sent[1]);
    }

    /// <summary>Keeps suggestions from everyone but managers and their author.</summary>
    private class HidingLexbox(DataModel store) : ISyncable
    {
        public List<int> Sent { get; } = [];
        public Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits) => ((ISyncable)store).AddRangeFromSync(commits);
        public Task<SyncState> GetSyncState() => store.GetSyncState();
        public async Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads)
        {
            var result = await store.GetChanges(otherHeads);
            var visible = result.MissingFromClient.Where(c => !c.ChangeEntities.Any(e => e.Change is LabSuggestChange)).ToArray();
            Sent.Add(visible.Length);
            return result with { MissingFromClient = visible };
        }
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => remoteModel.SyncWith(this);
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => ValueTask.FromResult(true);
    }

    // ---- moved to "needs approval" while offline

    [Fact]
    public async Task Finding_MovedWhileOffline_ARefusedEditBlocksEverythingAfterIt()
    {
        var live = await LiveWord("cat", "animal");
        await _contributor.Api.UpdateEntry(live, Change(live, e => e.LexemeForm["en"] = "kat"));
        await FluentActions.Awaiting(() => Sync(_contributor, RefuseLiveEdits)).Should().ThrowAsync<UnauthorizedAccessException>();

        // the app has learned of the move and now writes suggestions, but the old edit still goes first
        var word = Word("dog", "animal");
        await _contributorReview.Suggest(null, word, Ana);
        await FluentActions.Awaiting(() => Sync(_contributor, RefuseLiveEdits)).Should().ThrowAsync<UnauthorizedAccessException>();
        await Sync(_manager);

        (await _manager.DataModel.QueryLatest<LabSuggestion>().ToArrayAsync()).Should().BeEmpty();
        (await _contributor.Api.GetEntry(live.Id))!.LexemeForm["en"].Should().Be("kat");
        (await _manager.Api.GetEntry(live.Id))!.LexemeForm["en"].Should().Be("cat");
    }

    [Fact]
    public async Task Finding_MovedWhileOffline_ServerRewritingTheCommit_LeavesDevicesDifferentForGood()
    {
        var live = await LiveWord("cat", "animal");
        await _contributor.Api.UpdateEntry(live, Change(live, e => e.LexemeForm["en"] = "kat"));

        await Sync(_contributor, commit =>
        {
            foreach (var entity in commit.ChangeEntities)
            {
                if (entity.Change is { } change) change.Type = "WaitingWork:" + change.Type;
            }
            return commit;
        });
        await SyncBoth();
        await SyncBoth();

        // same commit id, so nothing ever fetches the server's version
        (await _contributor.Api.GetEntry(live.Id))!.LexemeForm["en"].Should().Be("kat");
        (await _manager.Api.GetEntry(live.Id))!.LexemeForm["en"].Should().Be("cat");
    }

    [Fact]
    public async Task MovedWhileOffline_TheAppTurnsUnsentEditsIntoSuggestions()
    {
        var live = await LiveWord("cat", "animal");
        await _contributor.Api.UpdateEntry(live, Change(live, e => e.LexemeForm["en"] = "kat"));
        var word = await _contributor.Api.CreateEntry(Word("dog", "animal"));

        await TurnUnsentEditsIntoSuggestions();
        await Sync(_contributor, RefuseLiveEdits);
        await SyncBoth();

        (await EverywhereTheSame(live.Id))!.LexemeForm["en"].Should().Be("cat");
        (await EverywhereTheSame(word.Id)).Should().BeNull();
        var waiting = await _manager.DataModel.QueryLatest<LabSuggestion>().ToArrayAsync();
        waiting.Should().HaveCount(2);
        foreach (var suggestion in waiting)
        {
            (await _managerReview.Approve(suggestion.Id, Manager)).Outcome.Should().Be(LabApproveOutcome.Applied);
        }
        (await EverywhereTheSame(live.Id))!.LexemeForm["en"].Should().Be("kat");
        Glosses(await EverywhereTheSame(word.Id)).Should().Equal("animal");
    }

    private async Task TurnUnsentEditsIntoSuggestions()
    {
        var wanted = (await _contributor.Api.GetAllEntries().ToArrayAsync()).ToDictionary(e => e.Id);
        var unsent = (await _contributor.DataModel.GetChanges(await _server.DataModel.GetSyncState())).MissingFromClient
            .Select(c => c.Id).ToArray();
        await _contributor.DbContext.Set<Commit>().Where(c => unsent.Contains(c.Id)).ExecuteDeleteAsync();
        await _contributor.DataModel.RegenerateSnapshots();

        var were = (await _contributor.Api.GetAllEntries().ToArrayAsync()).ToDictionary(e => e.Id);
        foreach (var id in were.Keys.Union(wanted.Keys))
        {
            var (before, after) = (were.GetValueOrDefault(id), wanted.GetValueOrDefault(id));
            if (JsonSerializer.Serialize(before) != JsonSerializer.Serialize(after))
                await _contributorReview.Suggest(before, after, Ana);
        }
    }
}
