using FwLiteShared.Events;
using FwLiteShared.Services;
using MiniLcm.Exceptions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using MiniLcm.Project;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.SaveAtOnce;

/// <summary>An update has many steps, and each writes. Either all of them are saved, or none.</summary>
public class SaveAtOnceTests : IAsyncLifetime
{
    /// <summary>The last call that <see cref="Edited(Entry)"/> leads to</summary>
    public const string LastStep = nameof(IMiniLcmApi.AddPublication);

    public static readonly Publication Main = new() { Id = new("0b7a2c55-2f9e-4d0c-8d6c-6f2f0f8c9a01"), Name = { ["en"] = "Main" } };

    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create(fileBacked: true);
    private Entry _entry = null!;
    private CrdtMiniLcmApi Api => _fixture.Api;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await Api.CreatePublication(Main);
        _entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "before" },
            Senses =
            [
                new Sense
                {
                    Id = Guid.NewGuid(),
                    Gloss = { ["en"] = "first" },
                    ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("before", "en") } }],
                },
                new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "second" } },
            ],
        });
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    /// <summary>With new senses that are placed next to each other and a sense that moves, so later steps need what earlier ones wrote</summary>
    public static Entry Edited(Entry before)
    {
        var after = before.Copy();
        after.LexemeForm["en"] = "after";
        after.Senses =
        [
            after.Senses[1],
            new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new 1" } },
            new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new 2" } },
            after.Senses[0],
            new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "new 3" } },
        ];
        after.PublishIn.Add(Main);
        return after;
    }

    private static Sense Edited(Sense before)
    {
        var after = before.Copy();
        after.Gloss["en"] = "after";
        after.ExampleSentences.Add(new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("new", "en") } });
        return after;
    }

    private static ExampleSentence Edited(ExampleSentence before)
    {
        var after = before.Copy();
        after.Sentence["en"] = new RichString("after", "en");
        after.Translations.Add(new Translation { Id = Guid.NewGuid(), Text = { ["en"] = new RichString("new", "en") } });
        return after;
    }

    private IMiniLcmApi FailingAt(string step) => InterceptedApi.Create(Api, method =>
    {
        if (method == step) throw new TimeoutException(step);
    });

    private IMiniLcmApi NotifyingApi(Action<EntriesChangedEvent> onChanged)
    {
        var bus = new ProjectEventBus(new GlobalEventBus(NullLogger<GlobalEventBus>.Instance), NullLogger<ProjectEventBus>.Instance);
        var project = new CrdtProject("sena-3", _fixture.DbPath!);
        bus.OnEntriesChanged(project).Subscribe(onChanged);
        return new MiniLcmApiNotifyWrapperFactory(bus).Create(Api, project);
    }

    private async Task ShouldSaveNothing(Func<Task> save)
    {
        var syncState = await _fixture.DataModel.GetSyncState();
        var before = await Api.GetEntry(_entry.Id);

        await save.Should().ThrowAsync<Exception>();

        (await Api.GetEntry(_entry.Id)).Should().BeEquivalentTo(before);
        (await _fixture.DataModel.GetChanges(syncState)).MissingFromClient.Should().BeEmpty("a sync would send them");
    }

    [Fact]
    public async Task UpdateEntry_WithAPublicationSomeoneDeleted_SavesNothing()
    {
        await Api.DeletePublication(Main.Id);

        await ShouldSaveNothing(() => Api.UpdateEntry(_entry, Edited(_entry)));
    }

    [Fact]
    public async Task UpdateEntry_ThatFailsAtTheLastStep_SavesNothing()
    {
        await ShouldSaveNothing(() => Api.UpdateEntry(_entry, Edited(_entry), FailingAt(LastStep)));
    }

    [Fact]
    public async Task UpdateSense_ThatFailsAtTheLastStep_SavesNothing()
    {
        var sense = _entry.Senses[0];
        await ShouldSaveNothing(() => Api.UpdateSense(_entry.Id, sense, Edited(sense), FailingAt(nameof(IMiniLcmApi.SubmitCreateExampleSentence))));
    }

    [Fact]
    public async Task UpdateExampleSentence_ThatFailsAtTheLastStep_SavesNothing()
    {
        var sense = _entry.Senses[0];
        var example = sense.ExampleSentences[0];
        await ShouldSaveNothing(() => Api.UpdateExampleSentence(_entry.Id, sense.Id, example, Edited(example), FailingAt(nameof(IMiniLcmApi.AddTranslation))));
    }

    [Fact]
    public async Task UpdateVariant_ThatFailsAtTheLastStep_SavesNothing()
    {
        var other = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "variant" } });
        var before = await Api.CreateVariant(Variant.FromEntries(other, _entry));
        var after = before.Copy();
        after.Comment["en"] = new RichString("typed", "en");
        after.Types = [(await Api.GetVariantTypes().FirstAsync()).ToRef()];
        var events = new List<EntriesChangedEvent>();
        var api = NotifyingApi(events.Add);

        await ShouldSaveNothing(() => api.UpdateVariant(before, after, InterceptedApi.Create(api, method =>
        {
            if (method == nameof(IMiniLcmApi.AddVariantType)) throw new TimeoutException(method);
        })));

        events.Should().BeEmpty();
        var saved = await Api.UpdateVariant(before, after);
        saved.Comment["en"].GetPlainText().Should().Be("typed");
        saved.Types.Should().ContainSingle();
    }

    [Fact]
    public async Task UpdateVariant_ThatIsDeletedByNow_SavesNothing()
    {
        var other = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "variant" } });
        var before = await Api.CreateVariant(Variant.FromEntries(other, _entry));
        var after = before.Copy();
        after.Comment["en"] = new RichString("typed", "en");
        await Api.DeleteVariant(before);

        await ShouldSaveNothing(() => Api.UpdateVariant(before, after));
    }

    [Fact]
    public async Task UpdateOfSomethingThatIsDeletedByNow_SavesNothing()
    {
        var sense = _entry.Senses[0];
        var example = sense.ExampleSentences[0];

        await Api.DeleteExampleSentence(_entry.Id, sense.Id, example.Id);
        await ShouldSaveNothing(() => Api.UpdateExampleSentence(_entry.Id, sense.Id, example, Edited(example)));

        await Api.DeleteSense(_entry.Id, sense.Id);
        await ShouldSaveNothing(() => Api.UpdateSense(_entry.Id, sense, Edited(sense)));

        await Api.DeleteEntry(_entry.Id);
        await ShouldSaveNothing(() => Api.UpdateEntry(_entry, Edited(_entry)));
    }

    [Fact]
    public async Task UpdateSense_ThatIsInAnotherEntryByNow_SavesNothing()
    {
        var other = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "other" } });
        var sense = _entry.Senses[0];
        await Api.MoveSense(other.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        await ShouldSaveNothing(() => Api.UpdateSense(_entry.Id, sense, Edited(sense)));
    }

    [Fact]
    public async Task UpdateExampleSentence_ThatIsInAnotherSenseByNow_SavesNothing()
    {
        var sense = _entry.Senses[0];
        var example = sense.ExampleSentences[0];
        await Api.MoveExampleSentence(_entry.Id, _entry.Senses[1].Id, example.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        await ShouldSaveNothing(() => Api.UpdateExampleSentence(_entry.Id, sense.Id, example, Edited(example)));
    }

    [Fact]
    public async Task AfterAFailure_TheSameUpdateCanBeSaved()
    {
        var after = Edited(_entry);
        await ShouldSaveNothing(() => Api.UpdateEntry(_entry, after.Copy(), FailingAt(LastStep)));

        await Api.UpdateEntry(_entry, after.Copy());

        await ShouldHaveSaved(Api, after);
    }

    [Fact]
    public async Task LaterStepsSeeWhatEarlierOnesWrote()
    {
        var after = Edited(_entry);

        var saved = await Api.UpdateEntry(_entry, after.Copy());

        saved.Senses.Select(s => s.Id).Should().Equal(after.Senses.Select(s => s.Id));
        await ShouldHaveSaved(Api, after);
        await _fixture.DataModel.RegenerateSnapshots();
        await ShouldHaveSaved(Api, after);
    }

    [Fact]
    public async Task Components_KeepTheirOrder()
    {
        var parts = new List<Entry>();
        for (var i = 0; i < 3; i++) parts.Add(await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = $"part {i}" } }));
        var after = _entry.Copy();
        after.Components = [.. parts.Select(p => ComplexFormComponent.FromEntries(after, p))];

        var saved = await Api.UpdateEntry(_entry, after);

        saved.Components.OrderBy(c => c.Order).Select(c => c.ComponentEntryId).Should().Equal(parts.Select(p => p.Id));
        saved.Components.Select(c => c.Order).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(KilledWhileSaving.Update)]
    [InlineData(KilledWhileSaving.Create)]
    public async Task WhenTheAppIsKilledHalfway_NothingIsSaved(string action)
    {
        var id = action == KilledWhileSaving.Update ? _entry.Id : Guid.NewGuid();
        var syncState = await _fixture.DataModel.GetSyncState();

        await KilledWhileSaving.Run(action, _fixture.DbPath!, id);

        await using var reopened = await SecondWindow.Open(_fixture.DbPath!);
        if (action == KilledWhileSaving.Update) (await reopened.Api.GetEntry(id)).Should().BeEquivalentTo(_entry);
        else (await reopened.Api.GetEntry(id)).Should().BeNull();
        (await reopened.DataModel.GetChanges(syncState)).MissingFromClient.Should().BeEmpty();
        await reopened.Api.UpdateEntry(_entry, Edited(_entry));
    }

    [Fact]
    public async Task DuringAnUpdate_OthersReadTheOldWord_AndTheirWritesAndSyncsWait()
    {
        await using var other = await SecondWindow.Open(_fixture.DbPath!);
        await using var remote = MiniLcmApiFixture.Create();
        await remote.InitializeAsync();
        var fromRemote = await remote.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "from someone else" } });
        var remoteCommits = (await remote.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient
            .Where(c => c.ChangeEntities.Any(e => e.EntityId == fromRemote.Id)).ToArray();
        var syncState = await other.DataModel.GetSyncState();
        using var atLastStep = new SemaphoreSlim(0);
        using var goOn = new SemaphoreSlim(0);
        var after = Edited(_entry);

        var update = Task.Run(() => Api.UpdateEntry(_entry, after.Copy(), InterceptedApi.Create(Api, method =>
        {
            if (method != LastStep) return;
            atLastStep.Release();
            goOn.Wait();
        })));
        (await atLastStep.WaitAsync(TimeSpan.FromSeconds(30))).Should().BeTrue();

        (await other.Api.GetEntry(_entry.Id)).Should().BeEquivalentTo(_entry);
        (await _fixture.Api.GetEntry(_entry.Id)).Should().BeEquivalentTo(_entry, "it isn't saved yet in the same window either");
        (await other.DataModel.GetChanges(syncState)).MissingFromClient.Should().BeEmpty("a sync must not send half an update");
        var write = Task.Run(() => other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "from another window" } }));
        var sync = Task.Run(() => ((ISyncable)other.DataModel).AddRangeFromSync(remoteCommits));
        var sameWindow = Task.Run(() => Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "from the same window" } }));
        await Task.Delay(500);
        new Task[] { write, sync, sameWindow }.Should().NotContain(t => t.IsCompleted);

        goOn.Release();
        await Task.WhenAll(update, write, sync, sameWindow).WaitAsync(TimeSpan.FromSeconds(20));

        await ShouldHaveSaved(other.Api, after);
        (await Api.GetEntry((await write).Id)).Should().NotBeNull();
        (await Api.GetEntry((await sameWindow).Id)).Should().NotBeNull();
        (await Api.GetEntry(fromRemote.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task AnUpdate_WaitsForWritesAndSyncs()
    {
        var after = Edited(_entry);
        // a task of its own, or the update would be a nested one, which throws
        var otherWrite = await Task.Run(() => _fixture.DataModel.LockForTransaction());

        var update = Task.Run(() => Api.UpdateEntry(_entry, after.Copy()));
        await Task.Delay(500);
        update.IsCompleted.Should().BeFalse();
        otherWrite.Dispose();

        await update.WaitAsync(TimeSpan.FromSeconds(20));
        await ShouldHaveSaved(Api, after);
    }

    [Fact]
    public async Task MarkingACommentAsRead_WaitsForAnUpdateWithoutBlockingTheThread()
    {
        using var atLastStep = new SemaphoreSlim(0);
        using var goOn = new SemaphoreSlim(0);
        var update = Task.Run(() => Api.UpdateEntry(_entry, Edited(_entry), InterceptedApi.Create(Api, method =>
        {
            if (method != LastStep) return;
            atLastStep.Release();
            goOn.Wait(TimeSpan.FromSeconds(10));
        })));
        (await atLastStep.WaitAsync(TimeSpan.FromSeconds(30))).Should().BeTrue();

        // can be the UI thread, which the viewer needs
        var mark = Api.MarkAllCommentsRead();

        update.IsCompleted.Should().BeFalse("the call must return before the update is done");
        goOn.Release();
        await Task.WhenAll(update, mark).WaitAsync(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task WhatWasStartedDuringAnUpdate_CanStillReadAfterIt()
    {
        var updated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Entry?>? read = null;
        var after = Edited(_entry);

        await Api.UpdateEntry(_entry, after.Copy(), InterceptedApi.Create(Api, method =>
        {
            if (method == LastStep) read = ReadLater();
        }));
        updated.SetResult();

        (await read!)!.LexemeForm["en"].Should().Be("after");

        async Task<Entry?> ReadLater()
        {
            await updated.Task;
            return await Api.GetEntry(_entry.Id);
        }
    }

    [Fact]
    public async Task TheViewer_IsToldOnceEverythingIsSaved()
    {
        await using var other = await SecondWindow.Open(_fixture.DbPath!);
        var read = new List<Task<Entry?>>();
        var api = NotifyingApi(_ => read.Add(Task.Run(() => other.Api.GetEntry(_entry.Id))));

        await api.UpdateEntry(_entry, Edited(_entry));

        var entry = await read.Should().ContainSingle().Subject;
        entry!.PublishIn.Should().ContainSingle();
    }

    [Fact]
    public async Task TheViewer_IsToldNothingWhenAnUpdateFails()
    {
        var part = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "part" } });
        var other = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "other part" } });
        var events = new List<EntriesChangedEvent>();
        var api = NotifyingApi(events.Add);
        var after = _entry.Copy();
        after.LexemeForm["en"] = "typed";
        after.Components = [ComplexFormComponent.FromEntries(after, part), ComplexFormComponent.FromEntries(after, other)];
        var steps = 0;

        await ShouldSaveNothing(() => api.UpdateEntry(_entry, after, InterceptedApi.Create(api, method =>
        {
            if (method == nameof(IMiniLcmApi.SubmitCreateComplexFormComponent) && ++steps == 2) throw new TimeoutException(method);
        })));

        steps.Should().Be(2);
        events.Should().BeEmpty("the viewer would load the word again, and replace what was typed");
    }

    [Fact]
    public async Task TheViewer_IsToldAboutTwoUpdatesAtOnce_AfterEachIsSaved()
    {
        var part = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "part" } });
        var other = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "other part" } });
        var second = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "second" } });
        await using var otherWindow = await SecondWindow.Open(_fixture.DbPath!);
        var partsWhenTold = new List<Entry?>();
        var api = NotifyingApi(e =>
        {
            if (e.ChangedEntryIds.Contains(part.Id)) partsWhenTold.Add(Task.Run(() => otherWindow.Api.GetEntry(part.Id)).GetAwaiter().GetResult());
        });
        var afterSecond = second.Copy();
        afterSecond.Components = [ComplexFormComponent.FromEntries(afterSecond, part), ComplexFormComponent.FromEntries(afterSecond, other)];
        using var firstIsBusy = new SemaphoreSlim(0);
        using var firstMayEnd = new SemaphoreSlim(0);
        using var firstIsTold = new SemaphoreSlim(0);
        var timeout = TimeSpan.FromSeconds(30);

        var updateFirst = Task.Run(() => api.UpdateEntry(_entry, Edited(_entry), InterceptedApi.Create(api, method =>
        {
            if (method != LastStep) return;
            firstIsBusy.Release();
            firstMayEnd.Wait(timeout);
        })));
        (await firstIsBusy.WaitAsync(timeout)).Should().BeTrue();
        var steps = 0;
        // starts while the first one runs, and is still busy when that is told
        var updateSecond = Task.Run(() => api.UpdateEntry(second, afterSecond, InterceptedApi.Create(api, method =>
        {
            if (method == nameof(IMiniLcmApi.SubmitCreateComplexFormComponent) && ++steps == 2) firstIsTold.Wait(timeout);
        })));
        await Task.Delay(200);
        firstMayEnd.Release();
        await updateFirst;
        firstIsTold.Release();
        await updateSecond;

        partsWhenTold.Should().NotBeEmpty();
        partsWhenTold[^1]!.ComplexForms.Should().ContainSingle();
    }

    [Fact]
    public async Task AnUpdate_KeepsOtherProcessesFromWritingFromTheStart()
    {
        // a transaction that starts by reading fails with "database is locked" when somebody else wrote before its first write
        SqliteException? refused = null;
        var after = Edited(_entry);

        await Api.UpdateEntry(_entry, after.Copy(), InterceptedApi.Create(Api, _ =>
        {
            if (refused is not null) return;
            using var otherProcess = new SqliteConnection($"Data Source={_fixture.DbPath};Pooling=False;Default Timeout=1");
            otherProcess.Open();
            var write = () => otherProcess.BeginTransaction();
            refused = write.Should().Throw<SqliteException>().Which;
        }));

        const int sqliteBusy = 5;
        refused!.SqliteErrorCode.Should().Be(sqliteBusy);
        await ShouldHaveSaved(Api, after);
    }

    [Fact]
    public async Task AWriteThatWaitedForAnUpdate_GetsALaterTime()
    {
        // a server that knows a later time of this device would take the write for one that it has
        await using var other = await SecondWindow.Open(_fixture.DbPath!);
        var syncState = await _fixture.DataModel.GetSyncState();
        Task<Entry>? write = null;

        await Api.UpdateEntry(_entry, Edited(_entry), InterceptedApi.Create(Api, _ =>
        {
            if (write is not null) return;
            write = Task.Run(() => other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "waited" } }));
            Thread.Sleep(300);
        }));
        var waited = await write!;

        var commits = (await _fixture.DataModel.GetChanges(syncState)).MissingFromClient;
        commits.OrderBy(c => c.CompareKey).Last().ChangeEntities.Should().Contain(c => c.EntityId == waited.Id);
    }

    [Fact]
    public async Task ActivityShowsTheStepsAsBefore()
    {
        var syncState = await _fixture.DataModel.GetSyncState();

        await Api.UpdateEntry(_entry, Edited(_entry));

        var commits = (await _fixture.DataModel.GetChanges(syncState)).MissingFromClient;
        commits.Should().HaveCountGreaterThan(1).And.OnlyContain(c => c.ChangeEntities.Count == 1);
    }

    private static async Task ShouldHaveSaved(CrdtMiniLcmApi api, Entry expected)
    {
        var saved = (await api.GetEntry(expected.Id))!;
        saved.LexemeForm["en"].Should().Be(expected.LexemeForm["en"]);
        saved.Senses.Select(s => s.Gloss["en"]).Should().Equal(expected.Senses.Select(s => s.Gloss["en"]));
        saved.PublishIn.Select(p => p.Id).Should().Equal(expected.PublishIn.Select(p => p.Id));
    }
}
