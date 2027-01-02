using System.Data.Common;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.FullTextSearch;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Filtering;
using LcmCrdt.Tests.Utils;
using SIL.Harmony;
using SIL.Harmony.Db;
using SQLitePCL;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Data;

/// <summary>
/// These queries were slow with 40,000 words and more. A small project doesn't show that, so these look at the statements and their plans.
/// </summary>
public class LargeProjectQueryTests : IAsyncLifetime
{
    private readonly StatementRecorder _recorder = new();
    private readonly MiniLcmApiFixture _fixture;
    private CrdtMiniLcmApi Api => _fixture.Api;
    private HistoryService History => _fixture.GetService<HistoryService>();

    public LargeProjectQueryTests()
    {
        _fixture = MiniLcmApiFixture.Create(configureServices: services =>
            services.ConfigureDbContext<LcmCrdtDbContext>(options => options.AddInterceptors(_recorder)));
    }

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private Task<Entry> NewEntry(string headword, MorphTypeKind morphType = MorphTypeKind.Stem) =>
        Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword }, MorphType = morphType, Senses = [new Sense { Gloss = { ["en"] = "gloss of " + headword } }] });

    // What SQLite counted in a made-up project with 40,000 words. With those of this small one it would read every commit, and that would be right
    private async Task PretendStatisticsOfALargeProject()
    {
        await _fixture.DbContext.Database.OpenConnectionAsync();
        await _fixture.DbContext.Database.ExecuteSqlRawAsync("""
            ANALYZE;
            UPDATE sqlite_stat1 SET stat = CASE idx
                WHEN 'IX_Commits_Checkpoint' THEN '42219 1 1 1'
                WHEN 'IX_Commits_DateTime_Counter_Id' THEN '42793 1 1 1'
                WHEN 'sqlite_autoindex_Commits_1' THEN '42793 1'
                WHEN 'IX_Snapshots_TypeName_EntityId_References' THEN '267115 15713 2 2'
                WHEN 'IX_Snapshots_EntityId' THEN '267115 2'
                WHEN 'IX_Snapshots_CommitId_EntityId' THEN '267115 7 1'
                WHEN 'sqlite_autoindex_Snapshots_1' THEN '267115 1'
                WHEN 'IX_ChangeEntities_Type' THEN '318679 13856'
                WHEN 'IX_ChangeEntities_EntityId' THEN '318679 2'
                WHEN 'sqlite_autoindex_ChangeEntities_1' THEN '318679 8 1'
                ELSE stat END;
            ANALYZE sqlite_schema;
            """);
    }

    private async Task<List<string>> QueryPlan(string statement)
    {
        await _fixture.DbContext.Database.OpenConnectionAsync();
        await using var command = _fixture.DbContext.Database.GetDbConnection().CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + statement;
        await using var reader = await command.ExecuteReaderAsync();
        var plan = new List<string>();
        while (await reader.ReadAsync()) plan.Add(reader.GetString(3));
        return plan;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // after a first download the database has statistics, and SQLite plans with them
    public async Task TheHistoryOfAWord_DoesntReadEveryChange(bool withStatistics)
    {
        var (source, target) = (await NewEntry("numba"), await NewEntry("nyumba"));
        for (var i = 0; i < 30; i++) await NewEntry("word " + i);
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new MergeChange<Entry>(source.Id, target.Id));
        if (withStatistics) await PretendStatisticsOfALargeProject();

        _recorder.Start();
        (await History.GetHistory(target.Id)).Should().Contain(h => h.change.Change is MergeChange<Entry>);
        var statement = _recorder.Stop().Should().ContainSingle(sql => sql.Contains("IntoId") && sql.Contains("ORDER BY")).Subject;

        var plan = await QueryPlan(statement);
        plan.Should().Contain(step => step.Contains("IX_ChangeEntities_Type"))
            .And.NotContain(step => step.StartsWith("SCAN"));
    }

    /// <summary>An app from before merges keeps the properties of a merge in lower case</summary>
    [Fact]
    public async Task TheHistoryOfAWord_HasAMergeThatAnOlderAppStored()
    {
        var (source, target) = (await NewEntry("numba"), await NewEntry("nyumba"));
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new MergeChange<Entry>(source.Id, target.Id));
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new UndoMergeChange<Entry>(source.Id, target.Id));
        var expected = (await History.GetHistory(target.Id)).Select(h => (h.CommitId, h.changeIndex, h.ChangeName)).ToArray();
        expected.Should().HaveCountGreaterThan(2);
        var beforeMerges = _fixture.HarmonyConfig.ModelVersions.First(v => v.Changes.Any(c => c.ChangeType == MergeChange<Entry>.TypeName)).Number - 1;

        (await OlderApp.StoreChanges(_fixture, beforeMerges)).Should().Contain([MergeChange<Entry>.TypeName, UndoMergeChange<Entry>.TypeName]);

        (await History.GetHistory(target.Id)).Select(h => (h.CommitId, h.changeIndex, h.ChangeName)).Should().Equal(expected);
    }

    /// <summary>Compared with reading every change: those of the word, and those that go into it. Also of words that are merged, deleted or restored, and of an edit that arrived first</summary>
    [Fact]
    public async Task TheHistoryOfEveryWord_HasAllItsChangesInOrder()
    {
        var client = Guid.NewGuid();
        var words = new List<Entry>();
        foreach (var headword in new[] { "one", "two", "three", "four" }) words.Add(await NewEntry(headword));
        var (one, two, three, four) = (words[0], words[1], words[2], words[3]);
        await _fixture.DataModel.AddChange(client, new MergeChange<Entry>(one.Id, two.Id, [new CombinedSense(one.Senses[0].Id, two.Senses[0].Id)]));
        await _fixture.DataModel.AddChange(client, new MergeChange<Entry>(two.Id, three.Id));
        await _fixture.DataModel.AddChange(client, new UndoMergeChange<Entry>(one.Id, two.Id));
        await _fixture.DataModel.AddChange(client, new MergeChange<Sense>(two.Senses[0].Id, three.Senses[0].Id));
        await Api.DeleteEntry(four.Id);
        await _fixture.GetService<EntryRestoreService>().RestoreEntry(four.Id);
        await _fixture.DataModel.AddChange(client, new MergeChange<Entry>(four.Id, three.Id));
        var late = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "late" } };
        var edit = new JsonPatchChange<Entry>(late.Id, new JsonPatchDocument<Entry>().Replace(e => e.CitationForm["en"], "edited"));
        await ((ISyncable)_fixture.DataModel).AddRangeFromSync([SyncedCommit.Create(DateTimeOffset.UtcNow.AddMinutes(1), edit)]);
        await ((ISyncable)_fixture.DataModel).AddRangeFromSync([SyncedCommit.Create(DateTimeOffset.UtcNow.AddMinutes(2), new CreateEntryChange(late), new MergeChange<Entry>(late.Id, three.Id))]);

        var commits = await ((ICrdtDbContext)_fixture.DbContext).Commits.AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync();
        var all = commits.OrderBy(c => c.CompareKey).SelectMany(c => c.ChangeEntities.OrderBy(e => e.Index)
            .Select(e => (c.Id, e.Index, e.EntityId, IntoId: e.Change.GetType().GetProperty("IntoId")?.GetValue(e.Change) as Guid?,
                // The merge of two entries combines these senses, on both sides
                Combined: (e.Change as MergeChange<Entry>)?.CombinedSenses?.SelectMany(c => new[] { c.SenseId, c.IntoId }).ToArray() ?? []))).ToArray();
        foreach (var id in words.Append(late).SelectMany(e => e.Senses.Select(s => s.Id).Append(e.Id)))
        {
            var expected = all.Where(c => c.EntityId == id || c.IntoId == id || c.Combined.Contains(id)).Select(c => (c.Id, c.Index)).ToArray();
            expected.Should().NotBeEmpty();
            (await History.GetHistory(id)).Select(h => (h.CommitId, h.changeIndex)).Should().Equal(expected);
        }
    }

    [Theory]
    [InlineData("Senses=null", null, false)]
    [InlineData("LexemeForm[en]=*a", null, false)]
    [InlineData(null, "l", false)]
    [InlineData(null, null, true)]
    [InlineData("LexemeForm[en]=*a", "l", true)]
    public async Task ThePagesOfAFilteredList_AreTheWholeList(string? filter, string? letter, bool needsReview)
    {
        foreach (var headword in new[] { "lamba", "lima", "lima", "mlima", "taa", "lala" }) await NewEntry(headword);
        foreach (var headword in new[] { "lima", "laa", "taa" }) await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword } });
        foreach (var field in Enum.GetValues<SortField>())
        foreach (var ascending in new[] { true, false })
        {
            QueryOptions Page(int count, int offset) => new(new SortOptions(field, Ascending: ascending), letter is null ? null : new ExemplarOptions(letter, "en"), count, offset,
                filter is null ? null : new EntryFilter { GridifyFilter = filter }) { NeedsReview = needsReview };
            var all = await Api.GetEntries(Page(QueryOptions.QueryAll, 0)).ToListAsync();
            all.Should().HaveCountGreaterThan(2);
            var pages = new List<Entry>();
            for (var offset = 0; offset < all.Count; offset += 2) pages.AddRange(await Api.GetEntries(Page(2, offset)).ToListAsync());
            pages.Should().BeEquivalentTo(all, options => options.WithStrictOrdering());
        }
    }

    [Theory]
    [InlineData(SortField.Headword, true, null)]
    [InlineData(SortField.Headword, false, null)]
    [InlineData(SortField.Headword, true, "gloss")]
    [InlineData(SortField.SearchRelevance, true, "gloss")]
    [InlineData(SortField.SearchRelevance, true, "l")]
    [InlineData(SortField.SearchRelevance, false, "l")]
    public async Task APageFurtherDown_SortsOnlyIds_AndThePagesAreTheWholeList(SortField field, bool ascending, string? query)
    {
        // the same headword twice, and more than once the same rank
        foreach (var headword in new[] { "lamba", "lima", "lima", "mlima", "Lima", "taa", "lala", "ulimi" }) await NewEntry(headword);
        await NewEntry("lima", MorphTypeKind.Suffix);
        QueryOptions Page(int count, int offset) => new(new SortOptions(field, Ascending: ascending), Count: count, Offset: offset);
        Task<List<Entry>> Get(QueryOptions options) => (query is null ? Api.GetEntries(options) : Api.SearchEntries(query, options)).ToListAsync().AsTask();
        var all = await Get(Page(QueryOptions.QueryAll, 0));
        all.Should().HaveCountGreaterThan(5);
        all.Select(e => e.Id).Should().OnlyHaveUniqueItems();

        foreach (var size in new[] { 1, 2, 4 })
        {
            var pages = new List<Entry>();
            for (var offset = 0; offset < all.Count; offset += size) pages.AddRange(await Get(Page(size, offset)));
            pages.Should().BeEquivalentTo(all, options => options.WithStrictOrdering());
        }
        (await Get(Page(3, all.Count))).Should().BeEmpty();
        (await Get(Page(QueryOptions.QueryAll, 2))).Should().BeEquivalentTo(all[2..], options => options.WithStrictOrdering());

        _recorder.Start();
        await Get(Page(3, 2));
        var sorted = _recorder.Stop().Should().ContainSingle(sql => sql.Contains("OFFSET")).Subject;
        sorted[..sorted.IndexOf("FROM", StringComparison.Ordinal)].Should().Contain("Id").And.NotContain(",").And.NotContain("LexemeForm");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheLetters_AreSortedOnlyByHeadword_AndStartWhereTheListHasThem(bool ascending)
    {
        foreach (var headword in new[] { "ana", "baba", "baba", "Baba", "cha", "ana" }) await NewEntry(headword);
        await NewEntry("baba", MorphTypeKind.Suffix);
        var order = new SortOptions(SortField.Headword, Ascending: ascending);

        _recorder.Start();
        var letters = await Api.GetEntryLetters(null, new IndexQueryOptions(order));
        var sorted = _recorder.Stop().Should().ContainSingle(sql => sql.Contains("COLLATE NOCASE_WS_")).Subject;

        sorted[sorted.IndexOf("ORDER BY", StringComparison.Ordinal)..].Should().NotContain("HomographNumber").And.NotContain("SecondaryOrder");
        var headwords = (await Api.GetEntries(new QueryOptions(order)).ToArrayAsync()).Select(e => e.LexemeForm["en"]).ToList();
        letters.Should().HaveCount(3);
        foreach (var letter in letters)
            letter.Index.Should().Be(headwords.FindIndex(headword => headword.StartsWith(letter.Letter, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task ASave_FindsTheSearchRecordOfTheWordWithoutReadingAllOfThem()
    {
        var entry = await NewEntry("nyumba");
        await NewEntry("nyota");
        var after = entry.Senses[0].Copy();
        after.Gloss["en"] = "house";

        _recorder.Start();
        await Api.UpdateSense(entry.Id, entry.Senses[0], after);
        var statement = _recorder.Stop().Should().ContainSingle(sql => sql.StartsWith("DELETE FROM EntrySearchRecord ")).Subject;

        var plan = await QueryPlan(statement);
        plan.Should().Contain(step => step.StartsWith("SEARCH EntrySearchRow USING PRIMARY KEY"));
        // FTS5 calls everything a scan. With "=" it looks up one row
        plan.Where(step => step.StartsWith("SCAN EntrySearchRecord ")).Should().ContainSingle().Which.Should().EndWith("=");
        (await _fixture.DbContext.Set<EntrySearchRecord>().CountAsync()).Should().Be(2);
        (await Api.SearchEntries("house").Select(e => e.Id).ToArrayAsync()).Should().Equal(entry.Id);
        (await Api.SearchEntries("gloss of nyumba").ToArrayAsync()).Should().BeEmpty();
    }

    /// <summary>Records what SQLite runs on the connections of this project, with the values in it, whoever sends it</summary>
    private sealed class StatementRecorder : DbConnectionInterceptor
    {
        private List<string>? _statements;

        public void Start() => _statements = [];

        public List<string> Stop()
        {
            var statements = _statements!;
            _statements = null;
            return statements;
        }

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Trace(connection);

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Trace(connection);
            return Task.CompletedTask;
        }

        // SQLite marks the statements that the full-text table runs itself with "--"
        private void Trace(DbConnection connection) =>
            raw.sqlite3_trace(((SqliteConnection)connection).Handle!, (_, sql) => { if (!sql.StartsWith("--")) _statements?.Add(sql.TrimStart()); }, null);
    }
}
