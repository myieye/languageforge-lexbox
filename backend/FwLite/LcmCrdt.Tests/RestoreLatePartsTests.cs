using System.Text;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Tests.Utils;
using LcmCrdt.Utils;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

/// <summary>
/// Somebody restores a word without knowing what others did to it meanwhile. The word must end up as if nobody had deleted it.
/// Every case has its own words, and is compared with the same case without the delete.
/// </summary>
public class RestoreLatePartsTests : IAsyncLifetime
{
    private readonly List<MiniLcmApiFixture> _devices = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.DisposeAsync();
    }

    private async Task<MiniLcmApiFixture> AddDevice(MiniLcmApiFixture? server = null)
    {
        var device = MiniLcmApiFixture.Create(seedWs: server is null);
        _devices.Add(device);
        await device.InitializeAsync();
        if (server is not null) await Sync(device, server);
        return device;
    }

    /// <summary>What the app does in a sync.</summary>
    private static async Task Sync(MiniLcmApiFixture device, MiniLcmApiFixture server)
    {
        var results = await device.DataModel.SyncWith(server.DataModel);
        Commit[] commits = [.. results.MissingFromLocal, .. results.MissingFromRemote];
        if ((await device.GetService<EntryRestoreService>().RestoreLateParts(commits)).Length > 0)
            await device.DataModel.SyncWith(server.DataModel);
        await device.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, commits.Select(c => c.Id));
    }

    private static Sense NewSense(string gloss, params string[] examples) => new()
    {
        Id = Guid.NewGuid(),
        Gloss = { ["en"] = gloss },
        ExampleSentences = [.. examples.Select(NewExample)],
    };

    private static ExampleSentence NewExample(string text) => new() { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(text, "en") } };

    private record Words(Guid Word, Guid Sense, Guid Example, Guid SecondSense, Guid Other, Guid OtherSense, Guid OtherExample);

    private static async Task<Words> CreateWords(IMiniLcmApi api, string name)
    {
        var word = await api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = $"{name} word" },
            Senses = [NewSense("first", "example"), NewSense("second")],
        });
        var other = await api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = $"{name} other" },
            Senses = [NewSense("other", "other example"), NewSense("other second")],
        });
        return new(word.Id, word.Senses[0].Id, word.Senses[0].ExampleSentences[0].Id, word.Senses[1].Id,
            other.Id, other.Senses[0].Id, other.Senses[0].ExampleSentences[0].Id);
    }

    private static readonly Dictionary<string, Func<IMiniLcmApi, Words, Task>> Work = new()
    {
        ["adds a meaning"] = (api, w) => api.CreateSense(w.Word, NewSense("new", "new example")),
        ["adds a meaning between two"] = (api, w) => api.CreateSense(w.Word, NewSense("new"), new(w.Sense, w.SecondSense)),
        ["adds an example"] = (api, w) => api.CreateExampleSentence(w.Word, w.Sense, NewExample("new")),
        ["adds a meaning, then an example to it"] = async (api, w) =>
        {
            var sense = await api.CreateSense(w.Word, NewSense("new"));
            await api.CreateExampleSentence(w.Word, sense.Id, NewExample("new"));
        },
        ["adds a component"] = (api, w) => api.CreateComplexFormComponent(new() { ComplexFormEntryId = w.Word, ComponentEntryId = w.Other }),
        ["adds a component that is a meaning"] = (api, w) => api.CreateComplexFormComponent(new() { ComplexFormEntryId = w.Word, ComponentEntryId = w.Other, ComponentSenseId = w.OtherSense }),
        ["makes it a component"] = (api, w) => api.CreateComplexFormComponent(new() { ComplexFormEntryId = w.Other, ComponentEntryId = w.Word }),
        ["makes its meaning a component"] = (api, w) => api.CreateComplexFormComponent(new() { ComplexFormEntryId = w.Other, ComponentEntryId = w.Word, ComponentSenseId = w.Sense }),
        ["makes a new meaning a component"] = async (api, w) =>
        {
            var sense = await api.CreateSense(w.Word, NewSense("new"));
            await api.CreateComplexFormComponent(new() { ComplexFormEntryId = w.Other, ComponentEntryId = w.Word, ComponentSenseId = sense.Id });
        },
        ["makes it a variant"] = (api, w) => api.CreateVariant(new() { VariantEntryId = w.Word, MainEntryId = w.Other }),
        ["adds a variant of its meaning"] = (api, w) => api.CreateVariant(new() { VariantEntryId = w.Other, MainEntryId = w.Word, MainSenseId = w.Sense }),
        ["moves a meaning in"] = (api, w) => api.MoveSense(w.Word, w.OtherSense, new(w.Sense, w.SecondSense), MoveKind.Reparent),
        ["moves an example in"] = (api, w) => api.MoveExampleSentence(w.Word, w.Sense, w.OtherExample, new(w.Example, null), MoveKind.Reparent),
        ["moves a meaning in that is a component of another word"] = async (api, w) =>
        {
            var complexForm = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex form" } });
            await api.CreateComplexFormComponent(new() { ComplexFormEntryId = complexForm.Id, ComponentEntryId = w.Other, ComponentSenseId = w.OtherSense });
            await api.MoveSense(w.Word, w.OtherSense, new(w.Sense, w.SecondSense), MoveKind.Reparent);
        },
        ["moves a meaning in that has a variant"] = async (api, w) =>
        {
            var variant = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = "variant" } });
            await api.CreateVariant(new() { VariantEntryId = variant.Id, MainEntryId = w.Other, MainSenseId = w.OtherSense });
            await api.MoveSense(w.Word, w.OtherSense, new(w.Sense, w.SecondSense), MoveKind.Reparent);
        },
        ["adds a meaning, then moves it out"] = async (api, w) =>
        {
            var sense = await api.CreateSense(w.Word, NewSense("new", "new example"));
            await api.MoveSense(w.Other, sense.Id, new(null, w.OtherSense), MoveKind.Reparent);
        },
        ["moves a meaning in, then back"] = async (api, w) =>
        {
            await api.MoveSense(w.Word, w.OtherSense, new(null, w.Sense), MoveKind.Reparent);
            await api.MoveSense(w.Other, w.OtherSense, new(null, null), MoveKind.Reparent);
        },
        ["adds a meaning, then deletes it"] = async (api, w) =>
        {
            var sense = await api.CreateSense(w.Word, NewSense("new", "new example"));
            await api.DeleteSense(w.Word, sense.Id);
        },
        ["moves a meaning in, then deletes it"] = async (api, w) =>
        {
            await api.MoveSense(w.Word, w.OtherSense, new(null, w.Sense), MoveKind.Reparent);
            await api.DeleteSense(w.Word, w.OtherSense);
        },
        ["adds an example, then deletes it"] = async (api, w) =>
        {
            var example = await api.CreateExampleSentence(w.Word, w.Sense, NewExample("new"));
            await api.DeleteExampleSentence(w.Word, w.Sense, example.Id);
        },
        ["edits a meaning"] = (api, w) => api.UpdateSense(w.Word, w.Sense, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited")),
    };

    public enum Order
    {
        /// <summary>the restorer has it</summary>
        Received,
        /// <summary>it is on the server, but the restorer hasn't downloaded it</summary>
        OnTheServer,
        /// <summary>it reaches the server after the restore</summary>
        ArrivesLater,
        /// <summary>the same, and only the restorer's app knows how to bring it back</summary>
        ArrivesLaterFromAnOldApp,
        /// <summary>it was done before the delete, and reaches the server after the restore</summary>
        DoneBeforeTheDelete,
        /// <summary>somebody who has it restores the word too</summary>
        BothRestore,
        /// <summary>somebody who has it restored the word first</summary>
        RestoredThereFirst,
    }

    public enum Deleted { Word, Meaning }

    [Theory]
    [InlineData(Order.Received, Deleted.Word)]
    [InlineData(Order.OnTheServer, Deleted.Word)]
    [InlineData(Order.ArrivesLater, Deleted.Word)]
    [InlineData(Order.ArrivesLaterFromAnOldApp, Deleted.Word)]
    [InlineData(Order.DoneBeforeTheDelete, Deleted.Word)]
    [InlineData(Order.BothRestore, Deleted.Word)]
    [InlineData(Order.RestoredThereFirst, Deleted.Word)]
    [InlineData(Order.Received, Deleted.Meaning)]
    [InlineData(Order.OnTheServer, Deleted.Meaning)]
    [InlineData(Order.ArrivesLater, Deleted.Meaning)]
    [InlineData(Order.ArrivesLaterFromAnOldApp, Deleted.Meaning)]
    [InlineData(Order.DoneBeforeTheDelete, Deleted.Meaning)]
    [InlineData(Order.BothRestore, Deleted.Meaning)]
    [InlineData(Order.RestoredThereFirst, Deleted.Meaning)]
    public async Task HasWhatOthersDidMeanwhile(Order order, Deleted deleted)
    {
        var expected = await Run(order, delete: null);
        var actual = await Run(order, deleted);

        actual.Should().BeEquivalentTo(expected);
    }

    private async Task<Dictionary<string, string>> Run(Order order, Deleted? delete)
    {
        var server = await AddDevice();
        var words = new Dictionary<string, Words>();
        foreach (var name in Work.Keys) words[name] = await CreateWords(server.Api, name);
        var restorer = await AddDevice(server);
        var other = await AddDevice(server);

        async Task DoWork()
        {
            foreach (var (name, work) in Work) await work(other.Api, words[name]);
        }
        Task SyncOther() => order is Order.ArrivesLaterFromAnOldApp ? other.DataModel.SyncWith(server.DataModel) : Sync(other, server);
        async Task Restore(MiniLcmApiFixture device)
        {
            var service = device.GetService<EntryRestoreService>();
            if (delete is null) return;
            foreach (var word in words.Values) await (delete is Deleted.Word ? service.RestoreEntry(word.Word) : service.RestorePart(word.Sense));
        }

        if (order is Order.DoneBeforeTheDelete) await DoWork();
        if (delete is not null)
        {
            foreach (var word in words.Values) await (delete is Deleted.Word ? restorer.Api.DeleteEntry(word.Word) : restorer.Api.DeleteSense(word.Word, word.Sense));
        }
        if (order is not Order.DoneBeforeTheDelete) await DoWork();
        await Sync(restorer, server);
        if (order is not (Order.DoneBeforeTheDelete or Order.ArrivesLater or Order.ArrivesLaterFromAnOldApp)) await Sync(other, server);
        if (order is Order.Received) await Sync(restorer, server);
        if (order is Order.RestoredThereFirst) await Restore(other);
        await Restore(restorer);
        if (order is Order.BothRestore) await Restore(other);
        await Sync(restorer, server);
        await SyncOther();
        await Sync(restorer, server);
        await SyncOther();

        var result = await Describe(restorer.Api, words);
        (await Describe(other.Api, words)).Should().BeEquivalentTo(result);
        var commits = restorer.DbContext.Set<Commit>().Count();
        await SyncOther();
        await Sync(restorer, server);
        restorer.DbContext.Set<Commit>().Count().Should().Be(commits, "nothing is left to bring back");
        await restorer.DataModel.RegenerateSnapshots();
        (await Describe(restorer.Api, words)).Should().BeEquivalentTo(result);
        return result;
    }

    private async Task<(MiniLcmApiFixture Server, MiniLcmApiFixture Restorer, MiniLcmApiFixture Other, Words Words)> Setup()
    {
        var server = await AddDevice();
        var words = await CreateWords(server.Api, "a");
        return (server, await AddDevice(server), await AddDevice(server), words);
    }

    private static Task<RestoredEntry> Restore(MiniLcmApiFixture device, Guid id) => device.GetService<EntryRestoreService>().RestoreEntry(id);

    private static int CommitCount(MiniLcmApiFixture device) => device.DbContext.Set<Commit>().Count();

    [Fact]
    public async Task DeletedAgainMeanwhile_NothingIsLeftUnderTheDeletedWord()
    {
        var (server, restorer, other, words) = await Setup();
        var offline = await AddDevice(server);
        await restorer.Api.DeleteEntry(words.Word);
        var added = await other.Api.CreateSense(words.Word, NewSense("new", "new example"));
        var addedExample = await other.Api.CreateExampleSentence(words.Word, words.Sense, NewExample("new"));
        await other.Api.MoveSense(words.Word, words.OtherSense, new(null, words.Sense), MoveKind.Reparent);
        await Sync(other, server);
        await Restore(restorer, words.Word);
        // hears of the restore, and deletes the word before what was brought back
        await restorer.DataModel.SyncWith(server.DataModel);
        await Sync(offline, server);
        await offline.Api.DeleteEntry(words.Word);

        (await restorer.GetService<EntryRestoreService>().RestoreLateParts()).Should().Equal(words.Word);
        await Sync(restorer, server);
        await Sync(offline, server);
        await Sync(restorer, server);

        foreach (var device in new[] { restorer, offline })
        {
            (await device.Api.GetEntry(words.Word)).Should().BeNull();
            (await device.DataModel.GetLatest<Sense>(added.Id))!.DeletedAt.Should().NotBeNull();
            (await device.DataModel.GetLatest<Sense>(words.OtherSense))!.DeletedAt.Should().NotBeNull();
            (await device.DataModel.GetLatest<ExampleSentence>(added.ExampleSentences[0].Id))!.DeletedAt.Should().NotBeNull();
            (await device.DataModel.GetLatest<ExampleSentence>(addedExample.Id))!.DeletedAt.Should().NotBeNull();
        }
    }

    [Fact]
    public async Task DeletedAgainHere_NothingIsWritten()
    {
        var (server, restorer, other, words) = await Setup();
        await restorer.Api.DeleteEntry(words.Word);
        await other.Api.CreateSense(words.Word, NewSense("new"));
        await other.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = words.Word, ComponentEntryId = words.Other });
        await Sync(other, server);
        await Restore(restorer, words.Word);
        await restorer.Api.DeleteEntry(words.Word);
        await restorer.DataModel.SyncWith(server.DataModel);

        (await restorer.GetService<EntryRestoreService>().RestoreLateParts()).Should().BeEmpty();
        await Sync(other, server);
        (await other.GetService<EntryRestoreService>().RestoreLateParts()).Should().BeEmpty();
    }

    [Fact]
    public async Task MovedOnToAWordThatIsDeletedToo_NothingIsWritten()
    {
        var (server, restorer, other, words) = await Setup();
        await restorer.Api.DeleteEntry(words.Word);
        var added = await other.Api.CreateSense(words.Word, NewSense("new"));
        await other.Api.MoveSense(words.Other, added.Id, new(null, null), MoveKind.Reparent);
        await Sync(other, server);
        await Restore(restorer, words.Word);
        await restorer.Api.DeleteEntry(words.Other);
        await restorer.DataModel.SyncWith(server.DataModel);

        (await restorer.GetService<EntryRestoreService>().RestoreLateParts()).Should().BeEmpty();
    }

    [Fact]
    public async Task OnlyAnAuthorOfTheRestoreOrThePartWrites()
    {
        var (server, restorer, other, words) = await Setup();
        var bystander = await AddDevice(server);
        await restorer.Api.DeleteEntry(words.Word);
        await other.Api.CreateSense(words.Word, NewSense("new"));
        await Sync(other, server);
        await Restore(restorer, words.Word);
        await restorer.DataModel.SyncWith(server.DataModel);

        var commits = CommitCount(server);
        await Sync(bystander, server);
        CommitCount(server).Should().Be(commits);
        await Sync(other, server);
        CommitCount(server).Should().Be(commits + 1);
        await Sync(restorer, server);
        CommitCount(server).Should().Be(commits + 1);
        (await restorer.Api.GetEntry(words.Word))!.Senses.Should().HaveCount(3);
    }

    [Fact]
    public async Task ArrivesWithAWholeDictionary()
    {
        var (server, restorer, other, words) = await Setup();
        await restorer.Api.DeleteEntry(words.Word);
        await other.Api.CreateSense(words.Word, NewSense("new"));
        await Sync(other, server);
        await Restore(restorer, words.Word);
        var result = await restorer.DataModel.SyncWith(server.DataModel);
        // more than SQLite takes as parameters
        var many = Enumerable.Range(0, 33_000).Select(_ => new CreateSenseChange(NewSense("sense"), words.Other));
        var commit = SyncedCommit.Create(DateTimeOffset.UtcNow, [.. many]);

        (await restorer.GetService<EntryRestoreService>().RestoreLateParts([.. result.MissingFromLocal, .. result.MissingFromRemote, commit])).Should().Equal(words.Word);
    }

    [Fact]
    public async Task ASyncThatWasInterrupted_IsMadeUpForByTheNext()
    {
        var (server, restorer, other, words) = await Setup();
        await restorer.Api.DeleteEntry(words.Word);
        await other.Api.CreateSense(words.Word, NewSense("new"));
        await Sync(other, server);
        await Restore(restorer, words.Word);
        await restorer.GetService<CurrentProjectService>().SetProjectSyncOrigin(new Uri("https://lexbox.org"), Guid.NewGuid());
        await restorer.DataModel.SyncWith(server.DataModel); // and the app is closed

        await Sync(restorer, server);

        (await server.Api.GetEntry(words.Word))!.Senses.Should().HaveCount(3);
    }

    [Fact]
    public async Task ALinkThatExistsTwice_IsNotBroughtBack()
    {
        var (server, restorer, other, words) = await Setup();
        await restorer.Api.DeleteEntry(words.Word);
        await other.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = words.Word, ComponentEntryId = words.Other });
        await Sync(other, server);
        await Restore(restorer, words.Word);
        await restorer.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = words.Word, ComponentEntryId = words.Other });

        await Sync(restorer, server);

        var commits = CommitCount(server);
        await Sync(other, server);
        await Sync(restorer, server);
        CommitCount(server).Should().Be(commits);
        (await restorer.Api.GetEntry(words.Word))!.Components.Should().ContainSingle();
    }

    [Fact]
    public async Task ALinkThatExistedTwice_StaysAwayWhenItWasRemoved()
    {
        var (server, restorer, other, words) = await Setup();
        await restorer.Api.DeleteEntry(words.Word);
        await other.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = words.Word, ComponentEntryId = words.Other });
        await Sync(other, server);
        await Restore(restorer, words.Word);
        var link = await restorer.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = words.Word, ComponentEntryId = words.Other });
        await Sync(restorer, server);
        await restorer.Api.DeleteComplexFormComponent(link);
        await Sync(restorer, server);

        await Sync(other, server);

        (await other.Api.GetEntry(words.Word))!.Components.Should().BeEmpty();
    }

    [Fact]
    public async Task ALinkThatClosesALoop_IsTriedOnce()
    {
        var (server, restorer, other, words) = await Setup();
        await restorer.Api.DeleteEntry(words.Word);
        await other.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = words.Word, ComponentEntryId = words.Other });
        await Sync(other, server);
        await Restore(restorer, words.Word);
        await restorer.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = words.Other, ComponentEntryId = words.Word });

        await Sync(restorer, server);

        var commits = CommitCount(server);
        await Sync(other, server);
        await Sync(restorer, server);
        CommitCount(server).Should().Be(commits);
        var entry = (await restorer.Api.GetEntry(words.Word))!;
        entry.Components.Should().BeEmpty();
        entry.ComplexForms.Should().ContainSingle();
    }

    /// <summary>What a sync with FieldWorks looks into takes up to a second for each word, and would again in every later sync.</summary>
    [Fact]
    public async Task OnlyWordsThatGetSomethingBackAreLookedInto()
    {
        var staysAway = new Dictionary<string, Func<MiniLcmApiFixture, Words, Task>>
        {
            ["nothing happened"] = (_, _) => Task.CompletedTask,
            ["meaning with an example deleted"] = (d, w) => d.Api.DeleteSense(w.Word, w.Sense),
            ["the same link twice"] = async (d, w) => await AddLinks(d, (w.Word, w.Other, null), (w.Word, w.Other, null)),
            ["the same link twice, then removed"] = async (d, w) =>
            {
                await AddLinks(d, (w.Word, w.Other, null), (w.Word, w.Other, null));
                await d.Api.DeleteComplexFormComponent((await d.Api.GetEntry(w.Word))!.Components.Single());
            },
            ["a link that closes a loop"] = async (d, w) =>
            {
                await AddLinks(d, (w.Word, w.Other, null), (w.Other, w.Word, null));
                // tried once, because it could have been dropped with the word
                await d.Api.RestoreEverybodysLateParts();
            },
            ["the same variant link twice"] = async (d, w) =>
            {
                for (var i = 0; i < 2; i++)
                {
                    await d.DataModel.AddChange(Guid.NewGuid(), new AddVariantChange(new Variant { Id = Guid.NewGuid(), VariantEntryId = w.Word, MainEntryId = w.Other, MainSenseId = w.OtherSense }));
                }
            },
            ["another word merged into it, with a combined meaning"] = async (d, w) =>
            {
                var (other, word) = ((await d.Api.GetEntry(w.Other))!, (await d.Api.GetEntry(w.Word))!);
                await d.Api.MergeEntries(other, word, word, new Dictionary<Guid, Guid> { [w.OtherSense] = w.Sense, [other.Senses[1].Id] = w.SecondSense });
            },
            ["meaning moved out, and that word deleted"] = async (d, w) =>
            {
                await d.Api.MoveSense(w.Other, w.Sense, new(null, null), MoveKind.Reparent);
                await d.Api.DeleteEntry(w.Other);
            },
            ["example moved to a meaning that is deleted"] = async (d, w) =>
            {
                await d.Api.MoveExampleSentence(w.Word, w.SecondSense, w.Example, new(null, null), MoveKind.Reparent);
                await d.Api.DeleteSense(w.Word, w.SecondSense);
            },
            ["link to a meaning that is deleted"] = async (d, w) =>
            {
                await AddLinks(d, (w.Word, w.Other, w.OtherSense));
                await d.Api.DeleteSense(w.Other, w.OtherSense);
            },
            ["link from a word that is deleted to its meaning"] = async (d, w) =>
            {
                await AddLinks(d, (w.Other, w.Word, w.Sense));
                await d.Api.DeleteEntry(w.Other);
            },
        };
        var device = await AddDevice();
        var words = new Dictionary<Guid, string>();
        foreach (var (name, work) in staysAway)
        {
            var w = await CreateWords(device.Api, name);
            words[w.Word] = name;
            await device.Api.DeleteEntry(w.Word);
            await Restore(device, w.Word);
            await work(device, w);
        }
        var late = await CreateWords(device.Api, "late");
        words[late.Word] = "late";
        await device.Api.DeleteEntry(late.Word);
        await device.DataModel.AddChange(Guid.NewGuid(), new CreateSenseChange(NewSense("new"), late.Word));
        await device.DataModel.AddChange(Guid.NewGuid(), Undelete.Entry(late.Word));

        (await EntryRestoreService.GetIdsWithLostParts(device.DbContext)).Where(words.ContainsKey).Select(id => words[id]).Should().Equal("late");

        async Task AddLinks(MiniLcmApiFixture d, params (Guid ComplexForm, Guid Component, Guid? Sense)[] links)
        {
            foreach (var (complexForm, component, sense) in links)
            {
                await d.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(new ComplexFormComponent
                {
                    Id = Guid.NewGuid(), ComplexFormEntryId = complexForm, ComponentEntryId = component, ComponentSenseId = sense,
                }));
            }
        }
    }

    /// <summary>What a late link names was merged, so it is deleted, but the link follows it.</summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task ALateLinkToWhatWasMerged_IsBroughtBack(bool isVariant, bool toMeaning, bool combinesMeanings)
    {
        var device = await AddDevice();
        var word = await device.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" } });
        var merged = await device.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "merged" }, Senses = [NewSense("meaning")] });
        var target = await device.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" }, Senses = [NewSense("other meaning")] });
        Guid? senseId = toMeaning ? merged.Senses[0].Id : null;
        await device.Api.DeleteEntry(word.Id);
        await device.DataModel.AddChange(Guid.NewGuid(), isVariant
            ? new AddVariantChange(new Variant { Id = Guid.NewGuid(), VariantEntryId = word.Id, MainEntryId = merged.Id, MainSenseId = senseId })
            : new AddEntryComponentChange(new ComplexFormComponent { Id = Guid.NewGuid(), ComplexFormEntryId = word.Id, ComponentEntryId = merged.Id, ComponentSenseId = senseId }));
        await device.Api.MergeEntries(merged, target, combinesMeanings ? target : target with { Senses = [.. target.Senses, .. merged.Senses] },
            combinesMeanings ? new Dictionary<Guid, Guid> { [merged.Senses[0].Id] = target.Senses[0].Id } : null);
        await device.DataModel.AddChange(Guid.NewGuid(), Undelete.Entry(word.Id), new CommitMetadata { [CommitHelpers.RestoredEntryProp] = word.Id.ToString() });
        if (combinesMeanings) senseId = target.Senses[0].Id;

        (await device.Api.RestoreEverybodysLateParts()).Should().Equal(word.Id);

        var restored = (await device.Api.GetEntry(word.Id))!;
        var links = restored.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId)).Concat(restored.VariantOf.Select(v => (v.MainEntryId, v.MainSenseId))).ToArray();
        links.Should().Equal((target.Id, senseId));
        (await EntryRestoreService.GetIdsWithLostParts(device.DbContext)).Should().NotContain(word.Id);
    }

    [Fact]
    public async Task ALateLinkFromAWordThatWasMerged_IsBroughtBack()
    {
        var device = await AddDevice();
        var w = await CreateWords(device.Api, "a");
        var target = await device.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" } });
        await device.Api.DeleteEntry(w.Word);
        await device.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(new ComplexFormComponent { Id = Guid.NewGuid(), ComplexFormEntryId = w.Other, ComponentEntryId = w.Word }));
        var merged = (await device.Api.GetEntry(w.Other))!;
        await device.Api.MergeEntries(merged, target, target with { Senses = merged.Senses });
        await device.DataModel.AddChange(Guid.NewGuid(), Undelete.Entry(w.Word), new CommitMetadata { [CommitHelpers.RestoredEntryProp] = w.Word.ToString() });

        await device.Api.RestoreEverybodysLateParts();

        (await device.Api.GetEntry(w.Word))!.ComplexForms.Should().ContainSingle().Which.ComplexFormEntryId.Should().Be(target.Id);
    }

    /// <summary>The same for a meaning that was restored without its entry. The others didn't know that it was deleted.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ALateLinkToARestoredMeaning_FromAWordThatWasMerged_IsBroughtBack(bool isVariant, bool isMergedAfterwards)
    {
        var (server, restorer, other, w) = await Setup();
        var target = await other.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" } });
        await Sync(other, server);
        await Sync(restorer, server);
        await restorer.Api.DeleteSense(w.Word, w.Sense);
        if (isVariant) await other.Api.CreateVariant(new() { VariantEntryId = w.Other, MainEntryId = w.Word, MainSenseId = w.Sense });
        else await other.Api.CreateComplexFormComponent(new() { ComplexFormEntryId = w.Other, ComponentEntryId = w.Word, ComponentSenseId = w.Sense });
        if (!isMergedAfterwards) await Merge();
        await restorer.GetService<EntryRestoreService>().RestorePart(w.Sense);
        await Sync(other, server);
        await Sync(restorer, server);
        if (isMergedAfterwards) await Merge();
        for (var i = 0; i < 2; i++)
        {
            await Sync(other, server);
            await Sync(restorer, server);
        }

        foreach (var device in new[] { restorer, other })
        {
            var links = await device.Api.GetEntry(target.Id) is { } merged
                ? merged.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId)).Concat(merged.VariantOf.Select(v => (v.MainEntryId, v.MainSenseId))).ToArray() : [];
            links.Should().Equal((w.Word, (Guid?)w.Sense));
        }
        (await server.Api.RestoreEverybodysLateParts()).Should().BeEmpty();

        async Task Merge()
        {
            var merged = (await other.Api.GetEntry(w.Other))!;
            await other.Api.MergeEntries(merged, target, target with { Senses = merged.Senses });
        }
    }

    [Fact]
    public async Task WhoCannotEdit_BringsNothingBack()
    {
        var (server, restorer, other, words) = await Setup();
        await restorer.Api.DeleteEntry(words.Word);
        await other.Api.CreateSense(words.Word, NewSense("new"));
        await Sync(other, server);
        await Restore(restorer, words.Word);
        await restorer.DataModel.SyncWith(server.DataModel);
        await restorer.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Observer);

        (await restorer.GetService<EntryRestoreService>().RestoreLateParts()).Should().BeEmpty();
    }

    private static async Task<Dictionary<string, string>> Describe(IMiniLcmApi api, Dictionary<string, Words> words)
    {
        var result = new Dictionary<string, string>();
        foreach (var (name, word) in words)
        {
            var text = new StringBuilder();
            foreach (var id in new[] { word.Word, word.Other })
            {
                var entry = await api.GetEntry(id);
                text.Append(entry?.LexemeForm["en"]).Append(": ");
                foreach (var sense in entry?.Senses ?? [])
                    text.Append(sense.Gloss["en"]).Append('[').AppendJoin(',', sense.ExampleSentences.Select(e => e.Sentence["en"].GetPlainText())).Append("] ");
                text.AppendJoin(' ', entry?.Components.Select(c => $"has {c.ComponentHeadword}{(c.ComponentSenseId is null ? "" : " (a meaning)")}") ?? [])
                    .AppendJoin(' ', entry?.VariantOf.Select(v => $"variant of {v.MainHeadword}{(v.MainSenseId is null ? "" : " (a meaning)")}") ?? [])
                    .AppendJoin(' ', entry?.ComplexForms.Select(c => $"part of {c.ComplexFormHeadword}{(c.ComponentSenseId is null ? "" : " (a meaning)")}") ?? [])
                    .AppendJoin(' ', entry?.Variants.Select(v => $"has the variant {v.VariantHeadword}{(v.MainSenseId is null ? "" : " (a meaning)")}") ?? []).Append(". ");
            }
            result[name] = text.ToString();
        }
        return result;
    }

    [Fact]
    public async Task ManyIds_AreNotMoreThanSqliteAllows()
    {
        var device = await AddDevice();
        Guid[] ids = [.. Enumerable.Range(0, 40_000).Select(_ => Guid.NewGuid())];

        var (parts, deleted) = await device.Api.FindMovedIntoDeleted(ids, new Dictionary<Guid, Guid>());

        parts.Should().BeEmpty();
        deleted.Should().HaveCount(ids.Length);
        // linq2db writes the ids into the query, so this has no limit
        (await device.Api.GetEntriesByIds(ids)).Should().BeEmpty();
    }
}
