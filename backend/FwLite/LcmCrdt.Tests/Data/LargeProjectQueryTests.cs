using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SQLitePCL;

namespace LcmCrdt.Tests.Data;

/// <summary>
/// These queries were slow with 40,000 words and more. A small project doesn't show that, so these look at the statements.
/// </summary>
public class LargeProjectQueryTests : IAsyncLifetime
{
    private readonly StatementRecorder _recorder = new();
    private readonly MiniLcmApiFixture _fixture;
    private CrdtMiniLcmApi Api => _fixture.Api;

    public LargeProjectQueryTests()
    {
        _fixture = MiniLcmApiFixture.Create(configureServices: services =>
            services.ConfigureDbContext<LcmCrdtDbContext>(options => options.AddInterceptors(_recorder)));
    }

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private Task<Entry> NewEntry(string headword, MorphTypeKind morphType = MorphTypeKind.Stem) =>
        Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword }, MorphType = morphType, Senses = [new Sense { Gloss = { ["en"] = "gloss of " + headword } }] });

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
