using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;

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

    [Theory]
    [InlineData(nameof(PartOfSpeech))]
    [InlineData(nameof(SemanticDomain))]
    [InlineData(nameof(Publication))]
    [InlineData(nameof(ComplexFormType))]
    public async Task ASmallListShowsNoHalfEditAndCanBeReadWhileItsItemsAreDeleted(string list)
    {
        using var window = Open();
        var id = Guid.NewGuid();
        var name = new MultiString { ["en"] = "zzz" };
        Func<IAsyncEnumerable<(Guid Id, MultiString Name)>> read = list switch
        {
            nameof(PartOfSpeech) => () => window.GetPartsOfSpeech().Select(p => (p.Id, p.Name)),
            nameof(SemanticDomain) => () => window.GetSemanticDomains().Select(d => (d.Id, d.Name)),
            nameof(Publication) => () => window.GetPublications().Select(p => (p.Id, p.Name)),
            _ => () => window.GetComplexFormTypes().Select(t => (t.Id, t.Name)),
        };
        Func<Task> create = list switch
        {
            nameof(PartOfSpeech) => () => window.CreatePartOfSpeech(new PartOfSpeech { Id = id, Name = name }),
            nameof(SemanticDomain) => () => window.CreateSemanticDomain(new SemanticDomain { Id = id, Name = name, Code = "9.9.9", Abbreviation = { ["en"] = "9.9.9" } }),
            nameof(Publication) => () => window.CreatePublication(new Publication { Id = id, Name = name }),
            _ => () => window.CreateComplexFormType(new ComplexFormType { Id = id, Name = name }),
        };
        Func<Task> delete = list switch
        {
            nameof(PartOfSpeech) => () => window.DeletePartOfSpeech(id),
            nameof(SemanticDomain) => () => window.DeleteSemanticDomain(id),
            nameof(Publication) => () => window.DeletePublication(id),
            _ => () => window.DeleteComplexFormType(id),
        };

        await create();
        await using (var reading = read().GetAsyncEnumerator())
        {
            (await reading.MoveNextAsync()).Should().BeTrue();
            await delete();
            while (await reading.MoveNextAsync()) reading.Current.Name.Values.Should().NotBeEmpty();
        }
        (await read().ToArrayAsync()).Should().NotContain(item => item.Id == id);

        using var release = new ManualResetEventSlim();
        // Creating is an edit within this one, which takes it back
        var undone = EditSlowly(window, release, () =>
        {
            create().GetAwaiter().GetResult();
            throw new OperationCanceledException();
        });
        var whole = Task.Run(() => read().ToArrayAsync().AsTask());
        await ShouldWait(whole);
        release.Set();
        await undone.Awaiting(u => u.WaitAsync(Timeout)).Should().ThrowAsync<OperationCanceledException>();
        (await whole.WaitAsync(Timeout)).Should().NotContain(item => item.Id == id);
    }

    [Theory]
    [InlineData(nameof(IMiniLcmReadApi.GetReversalIndexes), 2)]
    [InlineData(nameof(IMiniLcmReadApi.FindReversalEntries), 2)]
    [InlineData(nameof(IMiniLcmReadApi.GetReversalIndexRows), 1)]
    public async Task AReversalIndexIsNotReadDuringAnEdit(string read, int count)
    {
        using var window = Open();
        var index = null as IReversalIndex;
        Guid AddEntry()
        {
            var entry = window.Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
            index!.EntriesOC.Add(entry);
            return entry.Guid;
        }
        var id = Guid.Empty;
        window.Cache.DoUsingNewOrCurrentUOW("add", "undo add", () =>
        {
            index = window.Cache.ServiceLocator.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(window.Cache.DefaultAnalWs);
            id = AddEntry();
        });

        using var release = new ManualResetEventSlim();
        var slow = EditSlowly(window, release, () => AddEntry());
        var reading = Task.Run(async () => read switch
        {
            nameof(IMiniLcmReadApi.GetReversalIndexes) => (await window.GetReversalIndexes()).Single().EntryCount,
            nameof(IMiniLcmReadApi.FindReversalEntries) => (await window.FindReversalEntries("en")).Length,
            _ => (await window.GetReversalIndexRows("en", [id])).Length,
        });
        await ShouldWait(reading);
        release.Set();
        await slow.WaitAsync(Timeout);
        (await reading.WaitAsync(Timeout)).Should().Be(count);
    }

    [Fact]
    public async Task ReadingWithinReadingDoesNotWaitForAnEditThatWaits()
    {
        using var window = Open();
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var read = Task.Factory.StartNew(() => window.Cache.Read(() =>
        {
            reading.Set();
            release.Wait(Timeout);
            return window.Cache.Read(() => 1);
        }), TaskCreationOptions.LongRunning);
        reading.Wait(Timeout).Should().BeTrue();
        var edit = Task.Run(() => window.CreateEntry(NewEntry("waits")));
        await ShouldWait(edit);
        release.Set();

        // Each would wait for the other for ever
        await Task.WhenAll(read, edit).WaitAsync(Timeout / 6);
    }

    [Fact]
    public async Task ReadingAListOfAProjectThatIsClosedMeanwhileIsAnError()
    {
        using var window = Open();
        for (var i = 0; i < 2; i++) await window.CreateEntry(NewEntry($"word {i}"));
        await using var reading = window.GetEntries().GetAsyncEnumerator();
        (await reading.MoveNextAsync()).Should().BeTrue();

        using var release = new ManualResetEventSlim();
        var slow = EditSlowly(window, release);
        var close = _factory.CloseProjectAsync(_project);
        await ShouldWait(close);
        var last = Task.Run(() => reading.MoveNextAsync().AsTask());
        await ShouldWait(last);
        release.Set();

        // A list that just ends looks like deleted words to a sync
        await last.Awaiting(l => l.WaitAsync(Timeout)).Should().ThrowAsync<ObjectDisposedException>();
        await Task.WhenAll(slow, close).WaitAsync(Timeout);
    }

    [Fact]
    public async Task AnEditIsNotKeptWaitingByReadingThatNeverPauses_NorReadingByEdits()
    {
        using var window = Open();
        await window.CreateEntry(NewEntry("one"));
        using var done = new CancellationTokenSource();
        var reading = Repeat(4, () => window.Cache.Read(() => { Thread.Sleep(20); return 0; }));
        for (var i = 0; i < 10; i++) await Task.Run(() => window.CreateEntry(NewEntry($"{i}"))).WaitAsync(Timeout / 6);

        var editing = Repeat(3, () => window.Cache.DoUsingNewOrCurrentUOW("edit", "undo", () => Thread.Sleep(20)));
        for (var i = 0; i < 10; i++) await Task.Run(() => window.GetEntries().CountAsync().AsTask()).WaitAsync(Timeout / 6);
        await done.CancelAsync();
        await Task.WhenAll([..reading, ..editing]).WaitAsync(Timeout);

        Task[] Repeat(int threads, Action action) => [.. Enumerable.Range(0, threads).Select(_ => Task.Factory.StartNew(() =>
        {
            while (!done.IsCancellationRequested) action();
        }, TaskCreationOptions.LongRunning))];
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

    [Fact]
    public async Task EditsOfAWordThatIsDeletedWhileTheyWaitAreRefusedAndStoreNothing()
    {
        using var window = Open();
        using var request = Open();
        var word = await window.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses =
            [
                new Sense { Gloss = { ["en"] = "one" }, ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("example", "en") } }] },
                new Sense { Gloss = { ["en"] = "two" } }
            ]
        });
        window.Save();
        var (id, sense, other, example) = (word.Id, word.Senses[0].Id, word.Senses[1].Id, word.Senses[0].ExampleSentences[0].Id);
        var after = word.Copy();
        after.LexemeForm["en"] = "late";

        using var release = new ManualResetEventSlim();
        var deleting = EditSlowly(window, release, () => window.DeleteEntry(id));
        // Each has found the word already and now waits for the lock
        var late = new Func<Task>[]
        {
            () => request.UpdateEntry(id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "late")),
            () => request.UpdateEntry(word, after),
            () => request.CreateSense(id, new Sense { Gloss = { ["en"] = "late" } }),
            () => request.UpdateSense(id, sense, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "late")),
            () => request.MoveSense(id, other, new BetweenPosition(null, sense)),
            () => request.CreateExampleSentence(id, sense, new ExampleSentence { Sentence = { ["en"] = new RichString("late", "en") } }),
            () => request.UpdateExampleSentence(id, sense, example, new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], new RichString("late", "en"))),
            () => request.MoveExampleSentence(id, other, example, new BetweenPosition(null, null), MoveKind.Reparent),
        }.Select(edit => Task.Factory.StartNew(() => edit().GetAwaiter().GetResult(), TaskCreationOptions.LongRunning)).ToArray();
        foreach (var edit in late) await ShouldWait(edit);
        release.Set();
        await deleting.WaitAsync(Timeout);
        foreach (var edit in late) await edit.Awaiting(e => e.WaitAsync(Timeout)).Should().ThrowAsync<Exception>();

        await window.CreateEntry(NewEntry("next"));
        window.Save();
        await _factory.CloseProjectAsync(_project);
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain(">next<").And.NotContain(">late<")
            .And.NotContain(id.ToString()).And.NotContain(sense.ToString()).And.NotContain(example.ToString());
    }

    [Fact]
    public async Task AnotherProjectDoesNotWait()
    {
        var other = new FwDataProject($"parallel-edits_{Guid.NewGuid()}", _project.ProjectsPath);
        _services.GetRequiredService<IProjectLoader>().NewProject(other, "en", "en").Dispose();
        try
        {
            using var window = Open();
            using var release = new ManualResetEventSlim();
            var slow = EditSlowly(window, release);
            await Task.Run(async () =>
            {
                using var api = _factory.GetFwDataMiniLcmApi(other, saveOnDispose: true);
                await api.CreateEntry(NewEntry("elsewhere"));
            }).WaitAsync(Timeout / 2);
            await _factory.CloseProjectAsync(other).WaitAsync(Timeout / 2);
            slow.IsCompleted.Should().BeFalse();
            release.Set();
            await slow;
        }
        finally
        {
            Directory.Delete(other.ProjectFolder, true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEditThatWaitsWhileTheAppQuitsIsStoredOrRefused(bool alreadyLoaded)
    {
        using var window = Open();
        using var request = Open();
        if (alreadyLoaded) await request.GetWritingSystems();
        using var release = new ManualResetEventSlim();
        var slow = EditSlowly(window, release);
        var quit = Task.Run(() => _factory.StopAsync(CancellationToken.None));
        await ShouldWait(quit);
        var edit = Task.Run(async () =>
        {
            await request.CreateEntry(NewEntry("waited"));
            request.Save();
        });
        await ShouldWait(edit);
        release.Set();
        await Task.WhenAll(slow, quit).WaitAsync(Timeout);

        Exception? refused = null;
        try { await edit.WaitAsync(Timeout); }
        catch (Exception e) { refused = e; }
        var stored = (await File.ReadAllTextAsync(_project.FilePath)).Contains(">waited<");
        stored.Should().Be(refused is null, $"the edit ended with {refused?.Message ?? "success"}");
    }

    [Fact]
    public async Task AfterAFailedSaveAndClosingTheNextSaveIsAnError()
    {
        using var window = Open();
        await window.CreateEntry(NewEntry("lost"));
        window.Cache.ServiceLocator.GetInstance<IUndoStackManager>().OnSave += (_, _) => throw new IOException("The disk is full");
        window.Invoking(api => api.Save()).Should().Throw<IOException>();
        await _factory.CloseProjectAsync(_project);

        window.Invoking(api => api.Save()).Should().Throw<ObjectDisposedException>();
        (await File.ReadAllTextAsync(_project.FilePath)).Should().NotContain(">lost<");
    }

    private sealed class SlowLoader(IOptions<FwDataBridgeConfig> config) : ProjectLoader(config)
    {
        public readonly ManualResetEventSlim Started = new(), Release = new();
        public LcmCache? Loaded { get; private set; }

        public override LcmCache LoadCache(FwDataProject project)
        {
            Started.Set();
            Release.Wait(Timeout);
            return Loaded = base.LoadCache(project);
        }
    }

    [Fact]
    public async Task AProjectThatIsStillLoadingWhenTheAppQuitsIsClosedAndTakesNoEdits()
    {
        var loader = new SlowLoader(_services.GetRequiredService<IOptions<FwDataBridgeConfig>>());
        await using var services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false)
            .AddSingleton<IProjectLoader>(loader).BuildServiceProvider();
        var factory = services.GetRequiredService<FwDataFactory>();
        using var window = factory.GetFwDataMiniLcmApi(_project, saveOnDispose: false);
        var edit = Task.Run(async () =>
        {
            await window.CreateEntry(NewEntry("late"));
            window.Save();
        });
        loader.Started.Wait(Timeout).Should().BeTrue();
        await factory.StopAsync(CancellationToken.None).WaitAsync(Timeout);
        loader.Release.Set();

        // Nobody would close it any more, so the process could end before the edit is in the file
        await edit.Awaiting(e => e.WaitAsync(Timeout)).Should().ThrowAsync<ObjectDisposedException>();
        loader.Loaded!.IsDisposed.Should().BeTrue();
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
            return waiting == "update" ? await request.UpdateEntry(target, after, api: null, onlyIfStill: target) : null;
        });
        await ShouldWait(edit);
        release.Set();
        await slow.WaitAsync(Timeout);

        var waited = () => edit.WaitAsync(Timeout);
        if (waiting == "merge") await waited.Should().NotThrowAsync();
        else await waited.Should().ThrowAsync<ChangedMeanwhileException>();
        (await window.GetEntry(target.Id))!.Note["en"].GetPlainText().Should().Be("meanwhile");
    }

    /// <summary>Like MiniLcmJsInvokable.UpdateEntryOverNewer: the own text wins, and whoever replaces another one is told which</summary>
    [Fact]
    public async Task OfSeveralWindowsThatSaveTheSameText_EachIsToldWhatItReplaced()
    {
        const int windows = 4, saves = 25;
        using var window = Open();
        var word = await window.CreateEntry(NewEntry("word"));
        var replaced = new ConcurrentQueue<string>();

        await Task.WhenAll(Enumerable.Range(0, windows).Select(number => Task.Factory.StartNew(() =>
        {
            using var own = Open();
            for (var i = 0; i < saves; i++)
            {
                var after = word.Copy();
                after.LexemeForm["en"] = $"{number}-{i}";
                SaveOverNewer(own, after);
                own.Save();
            }
        }, TaskCreationOptions.LongRunning))).WaitAsync(Timeout);

        var last = (await window.GetEntry(word.Id))!.LexemeForm["en"];
        replaced.Append(last).Should().BeEquivalentTo(
            from number in Enumerable.Range(0, windows) from i in Enumerable.Range(0, saves) select $"{number}-{i}");

        void SaveOverNewer(FwDataMiniLcmApi api, Entry after)
        {
            var seen = word;
            while (true)
            {
                try
                {
                    api.UpdateEntry(word, after, api: null, onlyIfStill: seen).GetAwaiter().GetResult();
                    if (seen != word) replaced.Enqueue(seen.LexemeForm["en"]);
                    return;
                }
                catch (ChangedMeanwhileException e)
                {
                    seen = e.Current;
                }
            }
        }
    }

    [Theory]
    [InlineData("entry")]
    [InlineData("sense")]
    [InlineData("example")]
    public async Task OneOfTwoCreatesWithTheSameIdAtTheSameTimeIsRefused(string kind)
    {
        using var window = Open();
        using var request = Open();
        var word = await window.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [new Sense { Gloss = { ["en"] = "one" } }] });
        var (id, sense) = (Guid.NewGuid(), word.Senses[0].Id);
        using var release = new ManualResetEventSlim();
        var slow = EditSlowly(window, release);
        // Like a request that is sent again before it is answered
        var creates = new[] { window, request }.Select(api => Task.Factory.StartNew(() => (kind switch
        {
            "entry" => (Task)api.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = "twice" } }),
            "sense" => api.CreateSense(word.Id, new Sense { Id = id, Gloss = { ["en"] = "twice" } }),
            _ => api.CreateExampleSentence(word.Id, sense, new ExampleSentence { Id = id, Sentence = { ["en"] = new RichString("twice", "en") } }),
        }).GetAwaiter().GetResult(), TaskCreationOptions.LongRunning)).ToArray();
        foreach (var create in creates) await ShouldWait(create);
        release.Set();
        await slow.WaitAsync(Timeout);

        await Task.WhenAll(creates).Awaiting(c => c.WaitAsync(Timeout)).Should().ThrowAsync<DuplicateObjectException>();
        creates.Count(c => c.IsCompletedSuccessfully).Should().Be(1);
        window.Save();
        await _factory.CloseProjectAsync(_project);
        // Once as itself, and once in the list of its owner or, for an entry, as the owner of its form
        Regex.Count(await File.ReadAllTextAsync(_project.FilePath), $"guid=\"{id}\"").Should().Be(2);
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
