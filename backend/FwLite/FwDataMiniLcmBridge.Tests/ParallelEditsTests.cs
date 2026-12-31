using System.Collections.Concurrent;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Exceptions;
using MiniLcm.Models;

namespace FwDataMiniLcmBridge.Tests;

/// <summary>
/// liblcm takes one edit at a time. Two at once break the project until it is closed: later edits are refused or never answered,
/// and some that were answered are gone. These edit one project on disk from several threads and read the file afterwards.
/// </summary>
[Collection(ProjectOnDiskCollection.Name)]
public class ParallelEditsTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);
    private readonly ServiceProvider _services;
    private readonly FwDataFactory _factory;
    private readonly FwDataProject _project;

    public ParallelEditsTests()
    {
        _services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false).BuildServiceProvider();
        var projectsFolder = _services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(projectsFolder);
        _project = new FwDataProject($"parallel-edits_{Guid.NewGuid()}", projectsFolder);
        _services.GetRequiredService<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
        _factory = _services.GetRequiredService<FwDataFactory>();
    }

    public void Dispose()
    {
        // An edit that hangs would keep it from ever closing
        Task.Run(_services.Dispose).Wait(TimeSpan.FromSeconds(30));
        if (Directory.Exists(_project.ProjectFolder)) Directory.Delete(_project.ProjectFolder, true);
    }

    private FwDataMiniLcmApi Open() => _factory.GetFwDataMiniLcmApi(_project, saveOnDispose: false);
    private static Entry NewEntry(string word) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = word } };

    /// <summary>Edits until <paramref name="release"/> is set, on a thread of its own.</summary>
    private static Task EditSlowly(FwDataMiniLcmApi api, ManualResetEventSlim release, Action? edit = null)
    {
        using var started = new ManualResetEventSlim();
        var slow = Task.Factory.StartNew(() => api.Cache.DoUsingNewOrCurrentUOW("slow", "undo slow", () =>
        {
            started.Set();
            release.Wait(Timeout);
            edit?.Invoke();
        }), TaskCreationOptions.LongRunning);
        started.Wait(Timeout).Should().BeTrue();
        return slow;
    }

    private static async Task ShouldWait(Task task) => (await Task.WhenAny(task, Task.Delay(500))).Should().NotBeSameAs(task);

    [Fact]
    public async Task AnEditAndASaveWaitForTheEditThatIsRunning()
    {
        using var window = Open();
        using var request = Open();
        using var release = new ManualResetEventSlim();
        var slow = EditSlowly(window, release);

        var edit = Task.Run(() => request.CreateEntry(NewEntry("quick")));
        var save = Task.Run(request.Save);
        await ShouldWait(edit);
        await ShouldWait(save);

        release.Set();
        await Task.WhenAll(slow, edit, save).WaitAsync(Timeout);
        (await window.GetEntry(edit.Result.Id))!.LexemeForm["en"].Should().Be("quick");
    }

    [Fact]
    public async Task ReadingWaitsForTheEditThatIsRunning_ButNotForOtherReading()
    {
        using var window = Open();
        using var request = Open();
        await window.CreateEntry(NewEntry("one"));
        using var release = new ManualResetEventSlim();
        var slowRead = Task.Factory.StartNew(() => window.Cache.Read(() => release.Wait(Timeout)), TaskCreationOptions.LongRunning);
        (await Task.Run(() => request.GetEntries().CountAsync().AsTask()).WaitAsync(Timeout)).Should().Be(1);
        release.Set();
        await slowRead;

        release.Reset();
        var slow = EditSlowly(window, release);
        var read = Task.Run(() => request.GetEntries().CountAsync().AsTask());
        await ShouldWait(read);
        release.Set();
        await Task.WhenAll(slow, read).WaitAsync(Timeout);
    }

    [Fact]
    public async Task AnEntryThatIsDeletedWhileTheListIsReadIsLeftOut()
    {
        using var window = Open();
        for (var i = 0; i < 3; i++) await window.CreateEntry(NewEntry($"word {i}"));
        await using var reading = window.GetEntries().GetAsyncEnumerator();
        (await reading.MoveNextAsync()).Should().BeTrue();

        foreach (var entry in await window.GetEntries().ToArrayAsync())
            if (entry.LexemeForm["en"] == "word 1") await window.DeleteEntry(entry.Id);

        (await reading.MoveNextAsync()).Should().BeTrue();
        reading.Current.LexemeForm["en"].Should().Be("word 2");
    }

    [Fact]
    public async Task ClosingWaitsForTheEditThatIsRunning()
    {
        using var window = Open();
        using var release = new ManualResetEventSlim();
        var slow = EditSlowly(window, release);

        var close = _factory.CloseProjectAsync(_project);
        await ShouldWait(close);

        release.Set();
        await Task.WhenAll(slow, close).WaitAsync(Timeout);
    }

    [Fact]
    public async Task ARefusedEditDoesNotBlockTheNextOne()
    {
        using var window = Open();
        var refused = () => window.Cache.DoUsingNewOrCurrentUOW("refused", "undo", async () =>
        {
            await window.CreateEntry(NewEntry("refused"));
            throw new OperationCanceledException();
        }).AsTask();
        await refused.Should().ThrowAsync<OperationCanceledException>();

        await Task.Run(() => window.CreateEntry(NewEntry("next"))).WaitAsync(Timeout);
        (await window.GetEntries().Select(e => e.LexemeForm["en"]).ToArrayAsync()).Should().Equal("next");
    }

    [Fact]
    public async Task AnEditThatWaitsForSomethingElseIsRefused()
    {
        using var window = Open();
        var never = new TaskCompletionSource();
        var waiting = () => window.Cache.DoUsingNewOrCurrentUOW("waiting", "undo", async () =>
        {
            await window.CreateEntry(NewEntry("waiting"));
            await never.Task;
        }).AsTask();
        await waiting.Should().ThrowAsync<InvalidOperationException>();

        (await window.GetEntries().ToArrayAsync()).Should().BeEmpty();
        await Task.Run(() => window.CreateEntry(NewEntry("next"))).WaitAsync(Timeout);
    }

    [Fact]
    public async Task SavingAnEditOfAProjectThatWasClosedInBetweenIsAnError()
    {
        using var window = Open();
        await window.CreateEntry(NewEntry("lost"));
        await _factory.CloseProjectAsync(_project);

        window.Invoking(api => api.Save()).Should().Throw<ObjectDisposedException>();
    }

    [Theory]
    [InlineData("update")]
    [InlineData("delete")]
    [InlineData("merge")]
    public async Task WhatWasEditedWhileAnotherEditWaitedIsNotReplaced(string waiting)
    {
        using var window = Open();
        using var request = Open();
        var target = await window.CreateEntry(NewEntry("target"));
        var source = await window.CreateEntry(NewEntry("source"));
        using var release = new ManualResetEventSlim();
        var slow = EditSlowly(window, release, () => window.EntriesRepository.GetObject(target.Id).Comment.set_String(window.GetWritingSystemHandle("en"), "meanwhile"));

        var edit = Task.Run<object?>(async () =>
        {
            if (waiting == "merge") return await request.MergeEntries(source, target, target);
            if (waiting == "delete") await request.DeleteEntry(target.Id, onlyIfStill: target);
            var after = target.Copy();
            after.Note["en"] = new RichString("later", "en");
            return waiting == "update" ? await request.UpdateEntry(target, after, api: null, onlyIfUnchanged: true) : null;
        });
        await ShouldWait(edit);
        release.Set();
        await slow.WaitAsync(Timeout);

        var waited = () => edit.WaitAsync(Timeout);
        if (waiting == "merge") await waited.Should().NotThrowAsync();
        else await waited.Should().ThrowAsync<ChangedMeanwhileException>();
        (await window.GetEntry(target.Id))!.Note["en"].GetPlainText().Should().Be("meanwhile");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task WhatWasAnsweredIsInTheFile(int seed)
    {
        const int editors = 6, edits = 60;
        var expected = new ConcurrentDictionary<Guid, string>();
        var partsOfSpeech = new ConcurrentDictionary<Guid, bool>();
        var unexpected = new ConcurrentQueue<Exception>();

        using var done = new CancellationTokenSource();
        var reader = Task.Factory.StartNew(() =>
        {
            using var api = Open();
            while (!done.IsCancellationRequested)
            {
                try
                {
                    var some = api.GetEntries().ToBlockingEnumerable().FirstOrDefault();
                    if (some is not null) api.GetEntriesByIds([some.Id]).GetAwaiter().GetResult();
                }
                catch (Exception e) { unexpected.Enqueue(e); }
            }
        }, TaskCreationOptions.LongRunning);
        // Threads of their own: the pool would start them one by one, and block when the edits do
        var editing = Enumerable.Range(0, editors).Select(editor => Task.Factory.StartNew(
            () => Edit(editor, new Random(seed * 100 + editor)).GetAwaiter().GetResult(), TaskCreationOptions.LongRunning)).ToArray();
        await Task.WhenAll(editing).WaitAsync(Timeout);
        await done.CancelAsync();
        await reader.WaitAsync(Timeout);
        await _factory.CloseProjectAsync(_project).WaitAsync(Timeout);

        unexpected.Should().BeEmpty();
        using var reopened = _factory.GetFwDataMiniLcmApi(_project, saveOnDispose: false);
        var stored = await reopened.GetEntries(new QueryOptions(Count: int.MaxValue)).ToDictionaryAsync(e => e.Id, Text);
        stored.Should().BeEquivalentTo(expected);
        var storedPartsOfSpeech = await reopened.GetPartsOfSpeech().Select(p => p.Id).ToArrayAsync();
        storedPartsOfSpeech.Should().Contain(partsOfSpeech.Keys);

        static string Text(Entry entry) => $"{entry.LexemeForm["en"]}: {string.Join(", ", entry.Senses.Select(s => s.Gloss["en"]))}";

        async Task Edit(int editor, Random random)
        {
            var own = new List<Entry>();
            // Like a window
            using var window = _factory.GetFwDataMiniLcmApi(_project, saveOnDispose: true);
            for (var i = 0; i < edits; i++)
            {
                // Like a request to the local web API, which opens the project each time
                using var request = _factory.GetFwDataMiniLcmApi(_project, saveOnDispose: true);
                var api = random.Next(2) == 0 ? window : request;
                var text = $"{editor}-{i}";
                try
                {
                    switch (own.Count == 0 ? 0 : random.Next(8))
                    {
                        case 0 or 1:
                            var created = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = text }, Senses = [new Sense { Gloss = { ["en"] = text } }] });
                            api.Save();
                            own.Add(created);
                            expected[created.Id] = Text(created);
                            break;
                        case 2 or 3 or 4:
                            var index = random.Next(own.Count);
                            var after = own[index].Copy();
                            after.LexemeForm["en"] = text;
                            after.Senses[0].Gloss["en"] = text;
                            own[index] = await api.UpdateEntry(own[index], after);
                            api.Save();
                            expected[own[index].Id] = Text(after);
                            break;
                        case 5:
                            var deleted = own[random.Next(own.Count)];
                            await api.DeleteEntry(deleted.Id);
                            api.Save();
                            own.Remove(deleted);
                            expected.TryRemove(deleted.Id, out _);
                            break;
                        case 6:
                            var partOfSpeech = await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = text } });
                            api.Save();
                            partsOfSpeech[partOfSpeech.Id] = true;
                            break;
                        case 7:
                            // Refused halfway, so nothing of it may stay
                            var refused = own[random.Next(own.Count)].Copy();
                            refused.LexemeForm["en"] = "refused";
                            refused.Senses.Add(new Sense { Id = refused.Senses[0].Id, Gloss = { ["en"] = "refused" } });
                            var update = () => api.UpdateEntry(own.Single(e => e.Id == refused.Id), refused);
                            await update.Should().ThrowAsync<Exception>();
                            break;
                    }
                }
                catch (Exception e)
                {
                    unexpected.Enqueue(e);
                }
            }
        }
    }
}
