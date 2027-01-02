using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Data;
using LcmCrdt.Objects;
using LcmCrdt.Tests.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

namespace LcmCrdt.Tests.Merging;

/// <summary>Words and meanings that are merged in a circle. No merge makes one, so the tests write that into the stored state</summary>
public class RepeatedMergeTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private readonly Guid _client = Guid.NewGuid();
    private CrdtMiniLcmApi Api => fixture.Api;
    private LcmCrdtDbContext Db => fixture.DbContext;

    private static async Task<T> Ends<T>(Func<Task<T>> run) => await Task.Run(run).WaitAsync(TimeSpan.FromSeconds(10));
    private static Task Ends(Func<Task> run) => Ends(async () => { await run(); return true; });

    private Task Add(params IChange[] changes) => fixture.DataModel.AddChanges(_client, changes);

    private Task<Entry> NewEntry(string headword) => Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword }, Senses = [new Sense { Gloss = { ["en"] = headword } }] });

    /// <summary>Each of them is merged into the next one, and the last into the first</summary>
    private async Task MergeInACircle(params Guid[] ids)
    {
        var deletedAt = DateTimeOffset.UtcNow.ToString("O");
        for (var i = 0; i < ids.Length; i++)
        {
            var merged = JsonSerializer.Serialize(new MergedInto(ids[(i + 1) % ids.Length], Guid.NewGuid(), []));
            var mergedHere = JsonSerializer.Serialize(new[] { ids[(i + ids.Length - 1) % ids.Length] });
            (await Db.Database.ExecuteSqlAsync($"""
                UPDATE Snapshots SET EntityIsDeleted = 1,
                    Entity = json_set(Entity, '$.Obj.DeletedAt', {deletedAt}, '$.Obj.Merged', json({merged}), '$.Obj.MergedHere', json({mergedHere}))
                WHERE EntityId = {ids[i]}
                """)).Should().BePositive();
            await Db.Database.ExecuteSqlAsync($"DELETE FROM Sense WHERE Id = {ids[i]}");
            await Db.Database.ExecuteSqlAsync($"DELETE FROM Entry WHERE Id = {ids[i]}");
        }
        (await fixture.DataModel.GetLatest<IObjectWithId>(ids[0])).Should().BeAssignableTo<IMergeable>().Which.Merged!.IntoId.Should().Be(ids[1 % ids.Length]);
    }

    private async Task<Guid[]> EntriesInACircle(int count)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++) ids.Add((await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word " + i } })).Id);
        await MergeInACircle([.. ids]);
        return [.. ids];
    }

    private async Task<Guid[]> SensesInACircle(int count)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++) ids.Add((await NewEntry("word " + i)).Senses[0].Id);
        await MergeInACircle([.. ids]);
        return [.. ids];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ChangesThatNameSuchAWord_End(int count)
    {
        var ids = await EntriesInACircle(count);
        var other = await NewEntry("other");

        await Ends(() => Add(
            new CreateSenseChange(new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "late" } }, ids[0]),
            new MoveSenseToEntryChange(other.Senses[0].Id, ids[0], 1),
            new CreateCommentThreadChange(new CommentThread { Id = Guid.NewGuid(), SubjectId = ids[0], SubjectType = SubjectType.Entry }),
            new AddEntryComponentChange(Guid.NewGuid(), 1, other.Id, ids[0]),
            new MergeChange<Entry>(other.Id, ids[0]),
            new MergeChange<Entry>(ids[0], other.Id),
            new UndoMergeChange<Entry>(ids[0], ids[^1]),
            new DeleteChange<Entry>(ids[^1])));

        (await Api.GetEntry(other.Id)).Should().NotBeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ReadingWhereSuchAWordWent_Ends(int count)
    {
        var ids = await EntriesInACircle(count);

        var wentTo = await Ends(() => Api.Merges.GetMergedInto([ids[0]]));
        if (count == 1) wentTo.Should().BeEmpty();
        else wentTo.Should().Equal(new Dictionary<Guid, Guid> { [ids[0]] = ids[1] });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RestoringSuchAMeaning_SaysThatItIsntThere(int count)
    {
        var ids = await SensesInACircle(count);

        var restore = () => Ends(() => fixture.GetService<EntryRestoreService>().RestorePart(ids[0]));

        await restore.Should().ThrowAsync<MiniLcm.Exceptions.NotFoundException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task TheReversalEntryOfSuchAMeaning_CanBeRead(int count)
    {
        var ids = await SensesInACircle(count);
        var id = Guid.NewGuid();
        await Add(new CreateReversalEntryChange(id, "en", new MultiString { ["en"] = "reversal" }, null, 1, null, [ids[0]]));

        (await Ends(() => Api.GetReversalIndexRows("en", [id]))).Should().ContainSingle();
    }

    [Fact]
    public async Task TheChangeThatMergedSuchAWord_CanBeShown()
    {
        var (one, two) = (await Api.CreateEntry(new Entry()), await Api.CreateEntry(new Entry()));
        var commit = await fixture.DataModel.AddChange(_client, new MergeChange<Entry>(one.Id, two.Id));
        await MergeInACircle(one.Id, two.Id);

        (await Ends(() => fixture.GetService<HistoryService>().LoadChangeContext(commit.Id, 0))).Should().NotBeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task WhatWasMergedIntoOneInACircle_IsLookedAtOnce(int count)
    {
        var entries = Enumerable.Range(0, count).Select(_ => new Entry { Id = Guid.NewGuid(), DeletedAt = DateTimeOffset.UtcNow }).ToArray();
        for (var i = 0; i < count; i++)
        {
            entries[i].Merged = new(entries[(i + 1) % count].Id, Guid.NewGuid(), [], IsDeletedToo: true);
            entries[i].MergedHere = [entries[(i + count - 1) % count].Id];
        }
        var context = new LimitedContext(entries);
        Guid[] all = [.. entries.Select(e => e.Id)];

        (await context.HasOtherMergesThan(entries[0], all, Guid.NewGuid())).Should().BeFalse();
        (await context.HasOtherMergesThan(entries[0], [], Guid.NewGuid())).Should().BeTrue();
        (await context.UndoMergesInto(entries[0], [])).Should().BeEmpty();
        context.Emitted.Should().BeEmpty();
        (await context.FollowMerges(all[0])).Should().Be(all[^1]);
        (await context.FollowMerges(all[0], new MovedByMerge(Guid.NewGuid()))).Should().Be(all[^1]);
        context.Emitted.Should().HaveCount(count, "each remembers what was moved");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AReversalEntryBelowALoop_StaysWhereItIs(int count)
    {
        ReversalEntry New() => new() { Id = Guid.NewGuid(), WritingSystem = "en", Form = { ["en"] = "form" } };
        var loop = Enumerable.Range(0, count).Select(_ => New()).ToArray();
        for (var i = 0; i < count; i++) loop[i].ParentId = loop[(i + 1) % count].Id;
        var (entry, parent) = (New(), New());
        entry.ParentId = parent.Id;
        var context = new LimitedContext([.. loop, entry, parent]);

        await new SetReversalEntryParentChange(entry.Id, loop[0].Id).ApplyChange(entry, context);
        entry.ParentId.Should().Be(parent.Id);
        await new SetReversalEntryParentChange(loop[0].Id, parent.Id).ApplyChange(loop[0], context);
        loop[0].ParentId.Should().Be(parent.Id, "it leaves the loop");
    }

    /// <summary>A meaning whose entry is itself, and two that are each other's</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task LookingForWhatFieldWorksDeleted_Ends(int count)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++) ids.Add((await NewEntry("word " + i)).Senses[0].Id);
        await Add([.. ids.Select(id => new DeleteChange<Sense>(id))]);
        await Ends(() => Add([.. ids.Select((id, i) => new MoveSenseToEntryChange(id, ids[(i + 1) % count], 1))]));

        var found = await Ends(() => Api.FindMovedIntoDeleted(ids, new Dictionary<Guid, Guid>()));

        found.Parts.Keys.Concat(found.Deleted).Should().BeEquivalentTo(ids);
    }

    [Theory]
    [InlineData("replace", "/Merged", null)]
    [InlineData("add", "/merged", null)]
    [InlineData("replace", "MERGED/IntoId", null)]
    [InlineData("add", "/mergedHere", null)]
    [InlineData("add", "/MergedHere/-", null)]
    [InlineData("replace", "/FromMerged", null)]
    [InlineData("remove", "/Merged", null)]
    [InlineData("copy", "/Note", "/mergedhere")]
    [InlineData("move", "/LexemeForm", "/Merged")]
    public async Task APatchLeavesMergesAlone_AndDoesTheRest(string operation, string path, string? from)
    {
        var before = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" }, Merged = new(Guid.NewGuid(), Guid.NewGuid(), []), MergedHere = [Guid.NewGuid()], FromMerged = new() { [Guid.NewGuid()] = [Guid.NewGuid()] } };
        var entry = before.Copy();

        await Received<Entry>(new(operation, path, from, null), new("replace", "/CitationForm/en", null, "citation")).ApplyChange(entry, null!);

        before.CitationForm["en"] = "citation";
        entry.Should().BeEquivalentTo(before);
    }

    [Theory]
    [InlineData("replace", "/ParentId")]
    [InlineData("replace", "/parentid")]
    [InlineData("remove", "/PARENTID")]
    [InlineData("add", "/SenseIds")]
    [InlineData("add", "/senseIds/-")]
    public async Task APatchLeavesTheParentAndTheMeaningsOfAReversalEntryAlone_AndDoesTheRest(string operation, string path)
    {
        var before = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", ParentId = Guid.NewGuid(), SenseIds = [Guid.NewGuid()] };
        var entry = (ReversalEntry)before.Copy();

        await Received<ReversalEntry>(new(operation, path, null, null), new("replace", "/Form/en", null, "form")).ApplyChange(entry, null!);

        before.Form["en"] = "form";
        entry.Should().BeEquivalentTo(before);
    }

    /// <summary>As it is when it comes from another device</summary>
    private static JsonPatchChange<T> Received<T>(params Operation<T>[] operations) where T : class
    {
        var patch = new JsonPatchDocument<T>();
        patch.Operations.AddRange(operations);
        var json = JsonSerializer.Serialize(new JsonPatchChange<T>(Guid.NewGuid(), patch), TestJsonOptions.Harmony());
        return JsonSerializer.Deserialize<JsonPatchChange<T>>(json, TestJsonOptions.Harmony())!;
    }

    /// <summary>Fails after 100 reads</summary>
    private class LimitedContext(IReadOnlyCollection<IObjectWithId> objects) : IEmittingChangeContext
    {
        private int _reads;
        private readonly Commit _commit = new TestCommit();
        public List<IChange> Emitted { get; } = [];
        public CommitBase Commit => _commit;
        public int AuthoredModelVersion => 0;

        public ValueTask<IObjectSnapshot?> GetSnapshot(Guid entityId)
        {
            if (++_reads > 100) throw new InvalidOperationException("never ends");
            return ValueTask.FromResult<IObjectSnapshot?>(objects.FirstOrDefault(o => o.Id == entityId) is { } o ? new ObjectSnapshot(new MiniLcmCrdtAdapter(o), _commit, false) : null);
        }

        public void Emit(IChange change) => Emitted.Add(change);
        public IAsyncEnumerable<object> GetObjectsReferencing(Guid entityId, bool includeDeleted = false) => throw new NotSupportedException();
        public IAsyncEnumerable<T> GetObjectsOfType<T>(string jsonTypeName, bool includeDeleted = false) where T : class => throw new NotSupportedException();
    }

    private class TestCommit : Commit
    {
        [SetsRequiredMembers]
        public TestCommit() : base(Guid.NewGuid(), new HybridDateTime(DateTimeOffset.UtcNow, 0)) => HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow, 0);
    }
}
