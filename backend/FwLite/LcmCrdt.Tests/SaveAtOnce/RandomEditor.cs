using System.Collections.Concurrent;
using FwLiteShared.Events;
using FwLiteShared.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Db;

namespace LcmCrdt.Tests.SaveAtOnce;

/// <summary>
/// Edits a project file at random, and fails on purpose at random steps. Every update writes a set of marks that say how many
/// belong together, so the stored changes alone show whether an update is there wholly, partly or not.
/// </summary>
public sealed class RandomEditor : IAsyncDisposable
{
    public record Outcome(string Update, Guid EntryId, bool Saved, string? Error);

    private readonly SecondWindow _window;
    private readonly string _name;
    private readonly string _dbPath;
    private readonly Random _random;
    private readonly bool _canFail;
    private readonly IMiniLcmApi _api;
    private readonly ConcurrentQueue<Guid> _told = new();
    private int _stepsUntilFailure = int.MaxValue;
    private int _writesUntilFailure = int.MaxValue;

    /// <summary>What went wrong where nothing was expected to</summary>
    public ConcurrentQueue<string> Faults { get; } = new();

    private RandomEditor(SecondWindow window, string name, string dbPath, int seed, bool canFail)
    {
        _window = window;
        _name = name;
        _dbPath = dbPath;
        _random = new Random(seed);
        _canFail = canFail;
        var bus = new ProjectEventBus(new GlobalEventBus(NullLogger<GlobalEventBus>.Instance), NullLogger<ProjectEventBus>.Instance);
        var project = new CrdtProject("sena-3", dbPath);
        bus.OnEntriesChanged(project).Subscribe(OnEntriesChanged);
        _api = new MiniLcmApiNotifyWrapperFactory(bus).Create(window.Api, project);
    }

    public static async Task<RandomEditor> Open(string name, string dbPath, int seed, bool canFail = true)
    {
        RandomEditor? editor = null;
        var window = await SecondWindow.Open(dbPath, services =>
            services.AddScoped<IProjectedEntityInterceptor>(_ => new FailingWrite(() => editor?.OnWrite())));
        return editor = new RandomEditor(window, name, dbPath, seed, canFail);
    }

    private string? _current;

    private void OnEntriesChanged(EntriesChangedEvent e)
    {
        foreach (var id in e.ChangedEntryIds.Concat(e.DeletedEntryIds)) _told.Enqueue(id);
        // a second connection sees only what is committed
        if (_current is { } update && !Marks.StoredIn(_dbPath).ContainsKey(update)) Faults.Enqueue($"told about {update} before it was saved");
    }

    private void OnWrite()
    {
        if (_canFail && --_writesUntilFailure == 0) throw new TimeoutException("while writing");
    }

    private void OnStep(string method)
    {
        if (_canFail && --_stepsUntilFailure == 0) throw new TimeoutException(method);
    }

    public async Task<Outcome> UpdateSomething(int number)
    {
        var entries = await _window.Api.GetEntries().ToArrayAsync();
        var before = entries[_random.Next(entries.Length)];
        var sense = before.Senses.Count == 0 ? null : before.Senses[_random.Next(before.Senses.Count)];
        var example = sense is not { ExampleSentences.Count: > 0 } ? null : sense.ExampleSentences[_random.Next(sense.ExampleSentences.Count)];
        var update = $"{_name}x{number}";
        try
        {
            await MaybeInterfere(before, sense);
        }
        catch (Exception e) when (e is NotFoundException or ParentMismatchException)
        {
            // somebody else did the same meanwhile
        }

        // the longest ones have about 12 steps
        _stepsUntilFailure = _random.Next(3) == 0 ? _random.Next(1, 14) : int.MaxValue;
        _writesUntilFailure = _random.Next(4) == 0 ? _random.Next(1, 10) : int.MaxValue;
        _told.Clear();
        _current = update;
        var api = InterceptedApi.Create(_api, OnStep);
        string? error = null;
        try
        {
            switch (_random.Next(4))
            {
                case 0 when sense is not null:
                    await _api.UpdateSense(before.Id, sense, Edited(sense, update), api);
                    break;
                case 1 when example is not null:
                    await _api.UpdateExampleSentence(before.Id, sense!.Id, example, Edited(example, update), api);
                    break;
                default:
                    await _api.UpdateEntry(before, Edited(before, entries, update), api);
                    break;
            }
        }
        catch (Exception e)
        {
            for (var inner = e; inner is not null; inner = inner.InnerException) error = inner.GetType().Name + ": " + inner.Message;
        }
        finally
        {
            _stepsUntilFailure = _writesUntilFailure = int.MaxValue;
            _current = null;
        }

        if (error is null && !_told.Contains(before.Id)) Faults.Enqueue($"not told about {update}");
        if (error is not null && !_told.IsEmpty) Faults.Enqueue($"told about {update}, which failed: {error}");
        return new Outcome(update, before.Id, error is null, error);
    }

    /// <summary>What an update is based on isn't always there any more when it starts</summary>
    private async Task MaybeInterfere(Entry entry, Sense? sense)
    {
        switch (_random.Next(12))
        {
            case 0:
                await _window.Api.DeleteEntry(entry.Id);
                await _window.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "instead" }, Senses = [new Sense { Gloss = { ["en"] = "instead" } }] });
                break;
            case 1 when sense is not null:
                await _window.Api.DeleteSense(entry.Id, sense.Id);
                break;
            case 2 when sense is not null:
                var target = await _window.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" } });
                await _window.Api.MoveSense(target.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);
                break;
        }
    }

    private Entry Edited(Entry before, Entry[] all, string update)
    {
        var after = before.Copy();
        var added = _random.Next(1, 4);
        after.LexemeForm["en"] = Marks.Text(update, 0, added + 1);
        if (after.Senses.Count > 2) after.Senses.RemoveAt(_random.Next(after.Senses.Count));
        if (after.Senses.Count > 1) after.Senses.Reverse();
        for (var i = 1; i <= added; i++)
        {
            after.Senses.Insert(_random.Next(after.Senses.Count + 1),
                new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = Marks.Text(update, i, added + 1) } });
        }
        if (after.PublishIn.Count > 0) after.PublishIn.Clear();
        else after.PublishIn.Add(SaveAtOnceTests.Main);
        var part = all[_random.Next(all.Length)];
        if (after.Components.Count == 0 && after.ComplexForms.Count == 0 && part.Id != after.Id && part.Components.Count == 0)
            after.Components.Add(ComplexFormComponent.FromEntries(after, part));
        return after;
    }

    private static Sense Edited(Sense before, string update)
    {
        var after = before.Copy();
        after.Gloss["en"] = Marks.Text(update, 0, 2);
        after.ExampleSentences.Add(new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(Marks.Text(update, 1, 2), "en") } });
        return after;
    }

    private static ExampleSentence Edited(ExampleSentence before, string update)
    {
        var after = before.Copy();
        after.Sentence["en"] = new RichString(Marks.Text(update, 0, 2), "en");
        after.Translations.Add(new Translation { Id = Guid.NewGuid(), Text = { ["en"] = new RichString(Marks.Text(update, 1, 2), "en") } });
        return after;
    }

    public ValueTask DisposeAsync() => _window.DisposeAsync();

    private class FailingWrite(Action onWrite) : IProjectedEntityInterceptor
    {
        public ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch batch)
        {
            onWrite();
            return ValueTask.CompletedTask;
        }
    }
}
