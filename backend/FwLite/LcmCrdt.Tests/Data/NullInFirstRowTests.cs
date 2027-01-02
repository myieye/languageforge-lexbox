using System.Collections.Concurrent;
using LinqToDB;
using LinqToDB.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LcmCrdt.Tests.Data;

/// <summary>
/// SQLite has no type for a computed column that is null, and linq2db keeps the reader that it chose for a row.
/// So a word without a text could make it log "Mapper has switched to slow mode", or make the query fail until the app was restarted.
/// </summary>
public class NullInFirstRowTests : IAsyncLifetime
{
    private readonly ErrorCollector _errors = new();
    private readonly MiniLcmApiFixture _fixture;
    private IMiniLcmApi Api => _fixture.Api;

    public NullInFirstRowTests()
    {
        _fixture = MiniLcmApiFixture.Create(configureServices: services => services.AddLogging(builder => builder.AddProvider(_errors)));
    }

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>The rows of the links are [null, text], [text, null] and [text, text]</summary>
    private async Task<Entry[]> CreateLinksWithAWordWithoutText()
    {
        Entry[] words =
        [
            new() { Id = new Guid("00000000-0000-0000-0000-000000000001"), LexemeForm = { ["en"] = "first" } },
            new() { Id = new Guid("00000000-0000-0000-0000-000000000002") },
            new() { Id = new Guid("00000000-0000-0000-0000-000000000003"), LexemeForm = { ["en"] = "third" } },
            new() { Id = new Guid("00000000-0000-0000-0000-000000000004"), LexemeForm = { ["en"] = "part" } },
        ];
        foreach (var word in words) await Api.CreateEntry(word);
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(words[0], words[1]));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(words[1], words[3]));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(words[2], words[3]));
        return words;
    }

    [Fact]
    public async Task LinksOfAWordWithoutText_CanBeRead()
    {
        await CreateLinksWithAWordWithoutText();

        for (var i = 0; i < 2; i++)
        {
            var links = await _fixture.DbContext.ComplexFormComponents.OrderBy(c => c.ComplexFormEntryId).ToArrayAsyncLinqToDB();
            links.Select(c => (c.ComplexFormHeadword, c.ComponentHeadword)).Should().Equal(("first", null), (null, "part"), ("third", "part"));
        }
        _errors.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task AListWithAWordWithoutText_CanBeOpened()
    {
        var words = await CreateLinksWithAWordWithoutText();

        for (var i = 0; i < 2; i++)
        {
            var entries = await Api.GetEntries().ToDictionaryAsync(e => e.Id);
            entries[words[0].Id].Components.Single().ComponentHeadword.Should().BeNull();
            entries[words[1].Id].Components.Single().ComponentHeadword.Should().Be("part");
            entries[words[2].Id].Components.Single().ComplexFormHeadword.Should().Be("third");
        }
        _errors.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task EveryType_CanBeNullInAnyRow()
    {
        await CreateLinksWithAWordWithoutText();

        await Check("'a'", "a");
        await Check<int?>("1", 1);
        await Check<long?>("1", 1);
        await Check<double?>("1.5", 1.5);
        await Check<double?>("1", 1);
        await Check<bool?>("1", true);
        await Check<Guid?>("'00000000-0000-0000-0000-000000000001'", new Guid("00000000-0000-0000-0000-000000000001"));
        await Check<DateTime?>("'2027-01-02 03:04:05'", new DateTime(2027, 1, 2, 3, 4, 5));
        await Check<DateTimeOffset?>("'2027-01-02 03:04:05+00:00'", new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));
        _errors.Messages.Should().BeEmpty();

        async Task Check<T>(string value, T expected)
        {
            var sql = "(case when {0} like '%{1}' then null else " + value + " end)";
            var (notFirst, notSecond) = (sql.Replace("{1}", "1"), sql.Replace("{1}", "2"));
            var rows = await _fixture.DbContext.Entries.OrderBy(e => e.Id)
                .Select(e => new { A = Sql.Expr<T>(notFirst, e.Id), B = Sql.Expr<T>(notSecond, e.Id) })
                .ToArrayAsyncLinqToDB();
            rows.Select(r => (r.A, r.B)).Should().Equal((default!, expected), (expected, default!), (expected, expected), (expected, expected));
        }
    }

    private sealed class ErrorCollector : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) Messages.Enqueue(formatter(state, exception));
        }

        public void Dispose()
        {
        }
    }
}
