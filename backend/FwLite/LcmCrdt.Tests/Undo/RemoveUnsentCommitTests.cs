using LcmCrdt.Data;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Undo;

/// <summary>
/// Experiment, model B: undo by taking the unsent commit out of the history. Harmony has no method for it, so
/// <see cref="RemoveCommits"/> does it by hand. Each test states what happens, also where that is bad.
/// </summary>
public class RemoveUnsentCommitTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly MiniLcmApiFixture _server = MiniLcmApiFixture.Create(seedWs: false);
    private Entry _entry = null!;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _server.InitializeAsync();
        _entry = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [new Sense { Gloss = { ["en"] = "before" } }] });
        await _fixture.DataModel.SyncWith(_server.DataModel);
        await _fixture.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow);
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    private async Task<Guid[]> Unsent()
    {
        var commits = await _fixture.DbContext.Set<SIL.Harmony.Commit>().AsNoTracking().ToArrayAsync();
        return [.. commits.Where(c => c.SyncDate() is null).Select(c => c.Id)];
    }

    private async Task RemoveCommits(params Guid[] commitIds)
    {
        foreach (var id in commitIds) await _fixture.DbContext.Set<SIL.Harmony.Commit>().Where(c => c.Id == id).ExecuteDeleteAsync();
        await _fixture.DataModel.RegenerateSnapshots();
    }

    private async Task SetLexeme(string text)
    {
        var before = (await _fixture.Api.GetEntry(_entry.Id))!;
        var after = before.Copy();
        after.LexemeForm["en"] = text;
        await _fixture.Api.UpdateEntry(before, after);
    }

    private static async Task<string> Lexeme(MiniLcmApiFixture device, Guid id) => (await device.Api.GetEntry(id))!.LexemeForm["en"];

    [Fact]
    public async Task Offline_TheEditIsGoneWithoutATrace()
    {
        await SetLexeme("typo");
        await RemoveCommits(await Unsent());

        (await Lexeme(_fixture, _entry.Id)).Should().Be("word");
        await _fixture.DataModel.SyncWith(_server.DataModel);
        (await Lexeme(_server, _entry.Id)).Should().Be("word");
        (await _fixture.DataModel.GetSyncState()).Should().BeEquivalentTo(await _server.DataModel.GetSyncState());
    }

    // The sync has read the commit, and the undo comes before the server's answer. The same when the answer is lost.
    [Fact]
    public async Task DuringASync_TheEditComesBackByItself()
    {
        await SetLexeme("typo");
        var unsent = await Unsent();
        await _fixture.DataModel.SyncWith(new UndoWhileSending(_server.DataModel, () => RemoveCommits(unsent)));

        (await Lexeme(_fixture, _entry.Id)).Should().Be("word", "the user sees it undone");
        (await Lexeme(_server, _entry.Id)).Should().Be("typo", "everyone else got the edit");

        await _fixture.DataModel.SyncWith(_server.DataModel);
        (await Lexeme(_fixture, _entry.Id)).Should().Be("typo", "the next sync brings the edit back, without a word");
    }

    [Fact]
    public async Task DuringASync_ThenMoreEdits_DevicesDifferAfterASync()
    {
        await SetLexeme("typo");
        var unsent = await Unsent();
        await _fixture.DataModel.SyncWith(new UndoWhileSending(_server.DataModel, () => RemoveCommits(unsent)));
        await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "another" } });
        await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "and another" } });

        await _fixture.DataModel.SyncWith(_server.DataModel);
        (await Lexeme(_fixture, _entry.Id)).Should().Be("word");
        (await Lexeme(_server, _entry.Id)).Should().Be("typo", "a successful sync leaves two devices with different words");

        await _fixture.DataModel.SyncWith(_server.DataModel);
        (await Lexeme(_fixture, _entry.Id)).Should().Be("typo");
    }

    // The app can't tell "sent" from "not sent": the date goes on every commit without one once a sync has ended
    [Fact]
    public async Task TheSyncDate_IsAlsoSetOnACommitThatWasNotSent()
    {
        await SetLexeme("first");
        await _fixture.DataModel.SyncWith(new UndoWhileSending(_server.DataModel, () => SetLexeme("typed while sending")));
        await _fixture.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow);

        (await Lexeme(_server, _entry.Id)).Should().Be("first");
        (await Unsent()).Should().BeEmpty("so an undo would be refused, though nobody has the commit yet");
    }

    // Another window added a gloss to the meaning whose creation is taken out
    [Fact]
    public async Task ALaterCommitThatNeedsTheRemovedOne_BreaksTheProject()
    {
        var sense = await _fixture.Api.CreateSense(_entry.Id, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new" } });
        var created = await Unsent();
        await _fixture.Api.AddSemanticDomainToSense(sense.Id, await _fixture.Api.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "1", Name = { ["en"] = "Sky" } }));

        var remove = () => RemoveCommits(created);

        await remove.Should().ThrowAsync<NotSupportedException>();
    }

    private class UndoWhileSending(ISyncable remote, Func<Task> whileSending) : ISyncable
    {
        public async Task<SIL.Harmony.Commit[]> AddRangeFromSync(IEnumerable<SIL.Harmony.Commit> commits)
        {
            await whileSending();
            return await remote.AddRangeFromSync(commits);
        }

        public Task<SyncState> GetSyncState() => remote.GetSyncState();
        public Task<ChangesResult<SIL.Harmony.Commit>> GetChanges(SyncState otherHeads) => remote.GetChanges(otherHeads);
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => remote.SyncWith(remoteModel);
        public Task SyncMany(ISyncable[] remotes) => remote.SyncMany(remotes);
        public ValueTask<bool> ShouldSync() => remote.ShouldSync();
    }
}
