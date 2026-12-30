using System.Diagnostics.CodeAnalysis;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Somebody deletes something in FieldWorks. After the sync, a device that was offline sends that a sense or example was moved into it in FW Lite.
/// </summary>
[Trait("Category", "Integration")]
public class LateMoveSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly Dictionary<string, Guid> _ids = [];

    private IMiniLcmApi FwData => fixture.FwDataApi;
    private IMiniLcmApi Crdt => fixture.CrdtApi;

    public Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var entry in await FwData.GetAllEntries().ToArrayAsync()) await FwData.DeleteEntry(entry.Id);
        foreach (var entry in await Crdt.GetAllEntries().ToArrayAsync()) await Crdt.DeleteEntry(entry.Id);
        fixture.DeleteSyncSnapshot();
    }

    /// <summary>It used to be deleted on both sides, with everything in it. The move can be older or newer than the sync.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASenseStaysWhereFieldWorksHasIt(bool movedBeforeTheSync)
    {
        await Import("From(first moved:example last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync);

        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(first moved:example last)");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AnExampleStaysWhereFieldWorksHasIt(bool movedBeforeTheSync, bool isWholeEntryDeleted)
    {
        await Import("From(sense:first:moved:last)", "Into(own:other)");
        var time = await DeleteInFieldWorks(() => isWholeEntryDeleted ? FwData.DeleteEntry(Id("Into")) : FwData.DeleteSense(Id("Into"), Id("own")), movedBeforeTheSync);

        await Receive(time, (Id("moved"), new MoveExampleSentenceToSenseChange(Id("moved"), Id("own"), 2)));

        await SyncShouldGive("From(sense:first:moved:last)" + (isWholeEntryDeleted ? "" : " Into()"));
    }

    /// <summary>What was moved out of the sense before isn't lost, and mustn't be there twice. The sense comes back with everything else that FieldWorks has in it.</summary>
    [Fact]
    public async Task AnExampleThatWasMovedToAnotherSense_StaysThere()
    {
        await Import("From(moved:example:gone last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time,
            (Id("example"), new MoveExampleSentenceToSenseChange(Id("example"), Id("last"), 1)),
            (Id("gone"), new DeleteChange<ExampleSentence>(Id("gone"))),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(moved:gone last:example)");
    }

    [Fact]
    public async Task WhatWasDeletedInFwLiteAfterTheMove_StaysDeleted()
    {
        await Import("From(moved:example last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("moved"), new DeleteChange<Sense>(Id("moved"))));

        await SyncShouldGive("From(last)");
    }

    /// <summary>Whoever deleted the entry in FW Lite saw the sense in it</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatWasDeletedInFwLiteWithTheEntry_StaysDeleted(bool isAlsoDeletedInFieldWorks)
    {
        await Import("From(moved last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => isAlsoDeletedInFieldWorks ? FwData.DeleteEntry(Id("Into")) : Task.CompletedTask, movedBeforeTheSync: true);

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("Into"), new DeleteChange<Entry>(Id("Into"))));

        await SyncShouldGive("From(last)");
    }

    private Guid Id(string name)
    {
        if (!_ids.TryGetValue(name, out var id)) _ids[name] = id = Guid.NewGuid();
        return id;
    }

    /// <param name="entries">For example <c>Entry(sense:example:example sense)</c></param>
    private async Task Import(params string[] entries)
    {
        foreach (var entry in entries)
        {
            var (name, senses) = (entry[..entry.IndexOf('(')], entry[(entry.IndexOf('(') + 1)..^1].Split(' ', StringSplitOptions.RemoveEmptyEntries));
            await FwData.CreateEntry(new Entry { Id = Id(name), LexemeForm = { ["en"] = name }, Senses = [.. senses.Select(sense => NewSense(sense.Split(':')))] });
        }
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        await fixture.RegenerateAndGetSnapshot();

        Sense NewSense(string[] names) => new()
        {
            Id = Id(names[0]), Gloss = { ["en"] = names[0] },
            ExampleSentences = [.. names[1..].Select(name => new ExampleSentence { Id = Id(name), Sentence = { ["en"] = new RichString(name, "en") } })]
        };
    }

    /// <returns>When the move is made</returns>
    private async Task<DateTimeOffset> DeleteInFieldWorks(Func<Task> delete, bool movedBeforeTheSync)
    {
        await Task.Delay(10);
        var before = DateTimeOffset.UtcNow;
        await Task.Delay(10);
        await delete();
        await Sync();
        await Task.Delay(10);
        return movedBeforeTheSync ? before : DateTimeOffset.UtcNow;
    }

    /// <summary>As from another device</summary>
    private async Task Receive(DateTimeOffset time, params (Guid EntityId, IChange Change)[] changes)
    {
        var clientId = Guid.NewGuid();
        await ((ISyncable)fixture.Services.GetRequiredService<DataModel>()).AddRangeFromSync(changes.Select((change, index) =>
        {
            var id = Guid.NewGuid();
            return new ReceivedCommit(id, new(time, index))
            {
                ClientId = clientId,
                ChangeEntities = [new ChangeEntity<IChange> { Index = 0, CommitId = id, EntityId = change.EntityId, Change = change.Change }],
            };
        }));
    }

    private class ReceivedCommit : Commit
    {
        [SetsRequiredMembers]
        public ReceivedCommit(Guid id, HybridDateTime time) : base(id, time) => HybridDateTime = time;
    }

    private async Task<SyncResult> Sync()
    {
        // As FwHeadless does
        using var stamp = fixture.Services.GetRequiredService<CommitMetadataInterceptor>().Intercept(metadata => metadata.AuthorName = CommitHelpers.FieldWorksAuthorName);
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(fixture.FwDataApi.Project);
        var result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot!);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private async Task SyncShouldGive(string expected)
    {
        await Sync();
        (await Show(FwData)).Should().Be(expected);
        SyncTests.AssertSnapshotsAreEquivalent(await FwData.TakeProjectSnapshot(), await Crdt.TakeProjectSnapshot());
        (await Sync()).Should().Be(new SyncResult(0, 0), "the next sync has nothing to do");
        (await Show(Crdt)).Should().Be(expected);
    }

    private async Task<string> Show(IMiniLcmApi api)
    {
        var names = _ids.ToDictionary(id => id.Value, id => id.Key);
        return string.Join(' ', (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => names[e.Id], StringComparer.Ordinal)
            .Select(e => $"{names[e.Id]}({string.Join(' ', e.Senses.Select(s => string.Join(':', s.ExampleSentences.Select(x => names[x.Id]).Prepend(names[s.Id]))))})"));
    }
}
