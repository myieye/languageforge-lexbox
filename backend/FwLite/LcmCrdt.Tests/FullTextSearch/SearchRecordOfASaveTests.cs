using System.Data.Common;
using LcmCrdt.FullTextSearch;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SQLitePCL;

namespace LcmCrdt.Tests.FullTextSearch;

/// <summary>
/// This was slow with 40,000 words and more. A small project doesn't show that, so this looks at the statement and its plan.
/// </summary>
public class SearchRecordOfASaveTests : IAsyncLifetime
{
    private readonly StatementRecorder _recorder = new();
    private readonly MiniLcmApiFixture _fixture;
    private CrdtMiniLcmApi Api => _fixture.Api;

    public SearchRecordOfASaveTests()
    {
        _fixture = MiniLcmApiFixture.Create(configureServices: services =>
            services.ConfigureDbContext<LcmCrdtDbContext>(options => options.AddInterceptors(_recorder)));
    }

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private Task<Entry> NewEntry(string headword) =>
        Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword }, Senses = [new Sense { Gloss = { ["en"] = "gloss of " + headword } }] });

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
