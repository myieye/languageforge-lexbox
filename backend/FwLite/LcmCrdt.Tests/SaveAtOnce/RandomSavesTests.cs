using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using SIL.Harmony.Core;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.SaveAtOnce;

/// <summary>Several windows, other processes and a sync, all at once on one project file, with failures and kills at random.</summary>
public class RandomSavesTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create(fileBacked: true);
    private string DbPath => _fixture.DbPath!;
    private string CopyPath(string name) => Path.Combine(Path.GetDirectoryName(DbPath)!, name + ".sqlite");
    private readonly ConcurrentBag<RandomEditor.Outcome> _outcomes = [];
    private readonly ConcurrentQueue<string> _faults = new();

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.Api.CreatePublication(SaveAtOnceTests.Main);
        for (var i = 0; i < 5; i++)
        {
            await _fixture.Api.CreateEntry(new Entry
            {
                LexemeForm = { ["en"] = $"word {i}" },
                Senses =
                [
                    new Sense { Gloss = { ["en"] = "a" }, ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("a", "en") } }] },
                    new Sense { Gloss = { ["en"] = "b" } },
                ],
            });
        }
        await MakeCopy("colleague");
        await MakeCopy("later");
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>Like the same project on another device</summary>
    private async Task MakeCopy(string name)
    {
        await using var connection = new SqliteConnection($"Data Source={DbPath}");
        await connection.OpenAsync();
        await using var copy = connection.CreateCommand();
        copy.CommandText = "VACUUM INTO $path";
        copy.Parameters.AddWithValue("$path", CopyPath(name));
        await copy.ExecuteNonQueryAsync();
        await using var other = new SqliteConnection($"Data Source={CopyPath(name)}");
        await other.OpenAsync();
        await using var client = other.CreateCommand();
        client.CommandText = "UPDATE ProjectData SET ClientId = $id";
        client.Parameters.AddWithValue("$id", Guid.NewGuid().ToString().ToUpperInvariant());
        await client.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task SeveralWindowsAndASync()
    {
        await Task.WhenAll([.. Enumerable.Range(0, 3).Select(i => Edit($"w{i}", DbPath, 1000 + i, 25)), Edit("colleague", CopyPath("colleague"), 2000, 12), Sync(12)]);

        await CheckEverything();
    }

    [Fact]
    public async Task OtherProcessesThatAreKilled()
    {
        await Task.WhenAll(Edit("w0", DbPath, 3000, 25), Edit("colleague", CopyPath("colleague"), 4000, 12), Sync(8),
            OtherProcesses(OtherProcess.Edit, 5000), OtherProcesses(OtherProcess.Sync, 6000));

        await CheckEverything();
    }

    private Task Edit(string name, string dbPath, int seed, int updates) => Task.Run(async () =>
    {
        await using var editor = await RandomEditor.Open(name, dbPath, seed);
        for (var i = 0; i < updates; i++) _outcomes.Add(await editor.UpdateSomething(i));
        foreach (var fault in editor.Faults) _faults.Enqueue(fault);
    });

    private Task Sync(int times) => Task.Run(async () =>
    {
        await using var here = await SecondWindow.Open(DbPath);
        await using var colleague = await SecondWindow.Open(CopyPath("colleague"));
        for (var i = 0; i < times; i++)
        {
            try
            {
                await here.DataModel.SyncWith(colleague.DataModel);
            }
            catch (Exception e)
            {
                _faults.Enqueue($"sync failed: {(e.InnerException ?? e).Message}");
            }
            await Task.Delay(150);
        }
    });

    private Task OtherProcesses(string action, int seed) => Task.Run(async () =>
    {
        var random = new Random(seed);
        for (var i = 0; i < 3; i++)
        {
            // the last one may finish
            var outcomes = await OtherProcess.Run(action, DbPath, CopyPath("colleague"), $"p{i}", random.Next(),
                i == 2 ? null : TimeSpan.FromMilliseconds(random.Next(200, 1500)), _faults);
            foreach (var outcome in outcomes) _outcomes.Add(outcome);
        }
    });

    private async Task CheckEverything()
    {
        foreach (var errors in _outcomes.GroupBy(o => o.Error?.Split(':')[0] ?? "saved")) output.WriteLine($"{errors.Key}: {errors.Count()}");
        foreach (var error in _outcomes.Where(o => !o.Saved).GroupBy(o => o.Error)) output.WriteLine($"  {error.Count()} {error.Key}");
        foreach (var fault in _faults) output.WriteLine(fault);

        foreach (var path in new[] { DbPath, CopyPath("colleague") })
        {
            Marks.StoredIn(path).Where(m => !m.Value.IsWhole).Select(m => $"{m.Key}: {m.Value.Found.Count} of {m.Value.Expected}")
                .Should().BeEmpty("an update is saved whole or not at all");
        }
        var stored = Marks.StoredIn(DbPath).Keys.Union(Marks.StoredIn(CopyPath("colleague")).Keys).ToHashSet();
        _outcomes.Where(o => o.Saved && !stored.Contains(o.Update)).Should().BeEmpty("they were reported as saved");
        _outcomes.Where(o => !o.Saved && stored.Contains(o.Update)).Should().BeEmpty("they were reported as failed");
        _outcomes.Should().Contain(o => o.Saved).And.Contain(o => !o.Saved);
        _faults.Should().BeEmpty();
        await TimesShouldIncrease();

        await using var here = await SecondWindow.Open(DbPath);
        await using var colleague = await SecondWindow.Open(CopyPath("colleague"));
        await here.DataModel.SyncWith(colleague.DataModel);
        await ShouldSendEachCommitOnce(here);
        await ShouldBeTheSame(here.Api, colleague.Api);

        var before = await Content(here.Api);
        await here.DataModel.RegenerateSnapshots();
        (await Content(here.Api)).Should().BeEquivalentTo(before, o => o.WithStrictOrdering(), "that is a full replay");
    }

    /// <summary>In the order in which they were stored, or a server that compares times could miss one</summary>
    private async Task TimesShouldIncrease()
    {
        await using var connection = new SqliteConnection($"Data Source={DbPath}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*), count(DISTINCT DateTime || '/' || Counter),
                   sum((DateTime, Counter) <= (lagTime, lagCounter))
            FROM (SELECT DateTime, Counter, lag(DateTime) OVER w AS lagTime, lag(Counter) OVER w AS lagCounter
                  FROM Commits WHERE ClientId = (SELECT ClientId FROM ProjectData) WINDOW w AS (ORDER BY rowid))
            """;
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        output.WriteLine($"{reader.GetInt32(0)} commits, {reader.GetInt32(1)} times, {reader.GetInt32(2)} earlier than the one before");
        reader.GetInt32(1).Should().Be(reader.GetInt32(0), "no two commits may have the same time");
        reader.GetInt32(2).Should().Be(0, "a commit that is stored later must have a later time");
    }

    private async Task ShouldSendEachCommitOnce(SecondWindow here)
    {
        await using var later = await SecondWindow.Open(CopyPath("later"));
        var had = (await Commits(later)).ToHashSet();
        var receiver = new RecordingSyncable(later.DataModel);
        await here.DataModel.SyncWith(receiver);
        await here.DataModel.SyncWith(receiver);

        receiver.Received.Should().BeEquivalentTo((await Commits(here)).Except(had)).And.OnlyHaveUniqueItems();
        await ShouldBeTheSame(here.Api, later.Api);
    }

    private static async Task<Guid[]> Commits(SecondWindow window)
    {
        return [.. (await window.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient.Select(c => c.Id)];
    }

    private static async Task ShouldBeTheSame(CrdtMiniLcmApi one, CrdtMiniLcmApi other)
    {
        (await Content(other)).Should().BeEquivalentTo(await Content(one), o => o.WithStrictOrdering());
    }

    private static async Task<Entry[]> Content(CrdtMiniLcmApi api) => [.. (await api.GetEntries().ToArrayAsync()).OrderBy(e => e.Id)];

    private class RecordingSyncable(ISyncable inner) : ISyncable
    {
        public List<Guid> Received { get; } = [];

        public Task<Commit[]> AddRangeFromSync(IEnumerable<Commit> commits)
        {
            var all = commits.ToArray();
            Received.AddRange(all.Select(c => c.Id));
            return inner.AddRangeFromSync(all);
        }

        public Task<SyncState> GetSyncState() => inner.GetSyncState();
        public Task<ChangesResult<Commit>> GetChanges(SyncState otherHeads) => inner.GetChanges(otherHeads);
        public Task<SyncResults> SyncWith(ISyncable remoteModel) => throw new NotSupportedException();
        public Task SyncMany(ISyncable[] remotes) => throw new NotSupportedException();
        public ValueTask<bool> ShouldSync() => inner.ShouldSync();
    }
}
