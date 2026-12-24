using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Lab;

/// <summary>Experiment, never to be merged. Prints one line per measured step</summary>
public class LabTimer(ITestOutputHelper output, string variant, int entries)
{
    private readonly string? _file = Environment.GetEnvironmentVariable("LAB_OUT");

    public static IAsyncEnumerable<Entry> Entries(Guid[] ids, Guid[]? senseIds = null) => ids.Select((id, i) => new Entry
    {
        Id = id,
        LexemeForm = { ["en"] = $"word{i}" },
        Senses = [new Sense { Id = senseIds?[i] ?? Guid.NewGuid(), EntryId = id, Gloss = { ["en"] = $"gloss {i}" } }]
    }).ToAsyncEnumerable();

    public async Task Time(string step, Func<Task> action, int times = 1)
    {
        var watch = Stopwatch.StartNew();
        await action();
        var ms = watch.Elapsed.TotalMilliseconds / times;
        Write($"{step}: {ms:F1} ms{(times > 1 ? $" each, average of {times}" : "")}");
    }

    public void Size(string dbPath)
    {
        SqliteConnection.ClearAllPools();
        var bytes = new[] { dbPath, dbPath + "-wal" }.Where(File.Exists).Sum(f => new FileInfo(f).Length);
        Write($"database size: {bytes / 1024.0 / 1024.0:F1} MB");
    }

    private void Write(string text)
    {
        var line = $"{variant}, {entries} entries, {text}";
        output.WriteLine(line);
        if (_file is not null) File.AppendAllText(_file, line + Environment.NewLine);
    }
}
