using System.Text;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Tests;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>Restoring a sense or an example sentence that was deleted from an entry, in a project that syncs with FieldWorks.</summary>
public class RestorePartSyncTests(ITestOutputHelper output) : IAsyncLifetime
{
    /// <summary>A FieldWorks project, the project on Lexbox and the devices.</summary>
    private sealed class Project : IAsyncDisposable
    {
        private readonly SyncFixture _fixture = new();
        private ProjectSnapshot _snapshot = null!;
        public IServiceProvider Services => _fixture.Services;
        public FwDataMiniLcmApi FwData => _fixture.FwDataApi;
        public IMiniLcmApi Crdt => _fixture.CrdtApi;
        private DataModel Server => Services.GetRequiredService<DataModel>();
        public List<MiniLcmApiFixture> Devices { get; } = [];

        public static async Task<Project> Create(int devices, Func<Project, Task> fill)
        {
            var project = new Project();
            await project._fixture.InitializeAsync();
            await fill(project);
            await project._fixture.SyncService.Import(project.Crdt, project.FwData);
            project._snapshot = await project._fixture.RegenerateAndGetSnapshot();
            (await project.SyncFieldWorks()).Should().Be((0, 0));
            for (var i = 0; i < devices; i++)
            {
                var device = MiniLcmApiFixture.Create(seedWs: false);
                await device.InitializeAsync();
                project.Devices.Add(device);
                await project.Sync(i);
            }
            return project;
        }

        public async Task<(int, int)> SyncFieldWorks()
        {
            var result = await _fixture.SyncService.Sync(Crdt, FwData, _snapshot);
            _snapshot = await _fixture.RegenerateAndGetSnapshot();
            return (result.CrdtChanges, result.FwdataChanges);
        }

        /// <summary>What the app does in a sync.</summary>
        public async Task Sync(int device)
        {
            await Devices[device].DataModel.SyncWith(Server);
            if ((await Devices[device].GetService<EntryRestoreService>().RestoreLateParts()).Length > 0) await Devices[device].DataModel.SyncWith(Server);
        }

        public async Task SyncAll()
        {
            for (var round = 0; round < 2; round++)
            {
                for (var i = 0; i < Devices.Count; i++) await Sync(i);
                await SyncFieldWorks();
            }
            for (var i = 0; i < Devices.Count; i++) await Sync(i);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var device in Devices) await device.DisposeAsync();
            await _fixture.DisposeAsync();
        }
    }

    private readonly List<Project> _projects = [];
    private Project _project = null!;
    private readonly Guid _entryId = Guid.NewGuid();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var project in _projects) await project.DisposeAsync();
    }

    private async Task<Project> CreateProject(int devices, Func<Project, Task> fill)
    {
        var project = await Project.Create(devices, fill);
        _projects.Add(project);
        return project;
    }

    private static RichMultiString Rich(string text) => new() { ["en"] = new RichString(text, "en") };
    private static ExampleSentence NewExample(string text) => new() { Id = Guid.NewGuid(), Sentence = Rich(text), Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich($"{text} translated") }] };
    private static Sense NewSense(string gloss, params string[] examples) =>
        new() { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss }, ExampleSentences = [.. examples.Select(NewExample)] };

    /// <summary>The middle sense of three has everything.</summary>
    private async Task<(Entry Entry, Sense Sense)> CreateFullEntry(int devices = 1)
    {
        _project = await CreateProject(devices, async project =>
        {
            var api = project.FwData;
            var partOfSpeech = await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
            var domain = await api.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "9.9.9", Abbreviation = { ["en"] = "9.9.9" }, Name = { ["en"] = "Sky" } });
            var picturePath = Path.Join(Path.GetFullPath(api.Project.ProjectFolder), "LinkedFiles", "Pictures", "picture.jpg");
            Directory.CreateDirectory(Path.GetDirectoryName(picturePath)!);
            await File.WriteAllTextAsync(picturePath, "a picture");
            var mediaUri = project.Services.GetRequiredService<IMediaAdapter>().MediaUriFromPath(picturePath, api.Cache);
            var full = NewSense("full", "one", "two");
            full.Definition = Rich("definition");
            (full.PartOfSpeech, full.PartOfSpeechId, full.SemanticDomains) = (partOfSpeech, partOfSpeech.Id, [domain]);
            full.Pictures = [new Picture { Id = Guid.NewGuid(), MediaUri = mediaUri, Caption = Rich("caption") }];
            await api.CreateEntry(new Entry { Id = _entryId, LexemeForm = { ["en"] = "word" }, Senses = [NewSense("before"), full, NewSense("after")] });
            var compound = Guid.NewGuid();
            await api.CreateEntry(new Entry
            {
                Id = compound,
                LexemeForm = { ["en"] = "compound" },
                Components = [new() { ComplexFormEntryId = compound, ComponentEntryId = _entryId, ComponentSenseId = full.Id }],
            });
        });
        var entry = (await _project.FwData.GetEntry(_entryId))!;
        entry.Senses[1].Pictures.Should().ContainSingle();
        return (entry, entry.Senses[1]);
    }

    private Task<RestoredEntry> Restore(Guid id, int device = 0) => _project.Devices[device].GetService<EntryRestoreService>().RestorePart(id);

    private async Task AssertAllHave(Entry expected)
    {
        foreach (var api in new[] { _project.Crdt, _project.FwData }.Concat(_project.Devices.Select(d => d.Api)))
            (await api.GetEntry(_entryId)).Should().BeEquivalentTo(expected, options => SyncTests.SyncExclusions(options).WithStrictOrdering());
        (await _project.SyncFieldWorks()).Should().Be((0, 0));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ComesBackWithEverythingAtItsPlace(bool example, bool deletedInFieldWorks)
    {
        var (entry, sense) = await CreateFullEntry();
        var id = example ? sense.ExampleSentences[0].Id : sense.Id;
        var deleter = deletedInFieldWorks ? _project.FwData : (IMiniLcmApi)_project.Devices[0].Api;
        if (example) await deleter.DeleteExampleSentence(_entryId, sense.Id, id);
        else await deleter.DeleteSense(_entryId, id);
        await _project.SyncAll();
        foreach (var api in new[] { _project.Crdt, _project.FwData })
        {
            var senses = (await api.GetEntry(_entryId))!.Senses;
            (senses.Count, senses.Sum(s => s.ExampleSentences.Count)).Should().Be(example ? (3, 1) : (2, 0));
        }

        (await Restore(id)).LeftOut.Should().BeEmpty();
        await _project.SyncAll();

        await AssertAllHave(entry);
    }

    [Fact]
    public async Task RestoredBeforeTheSync_FieldWorksNeverNotices()
    {
        var (entry, sense) = await CreateFullEntry();
        await _project.Devices[0].Api.DeleteSense(_entryId, sense.Id);
        await Restore(sense.Id);
        await _project.Sync(0);
        (await _project.SyncFieldWorks()).Should().Be((0, 0));
        await AssertAllHave(entry);
    }

    [Fact]
    public async Task ChangedInFieldWorksWhileDeletedInLite_TheChangesAreRestored()
    {
        var (_, sense) = await CreateFullEntry();
        await _project.Devices[0].Api.DeleteSense(_entryId, sense.Id);
        await _project.Sync(0);
        await _project.FwData.UpdateSense(_entryId, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        await _project.FwData.CreateExampleSentence(_entryId, sense.Id, NewExample("added"), new(sense.ExampleSentences[0].Id, sense.ExampleSentences[1].Id));
        var edited = (await _project.FwData.GetEntry(_entryId))!;
        await _project.SyncFieldWorks();
        (await _project.FwData.GetEntry(_entryId))!.Senses.Should().HaveCount(2);
        await _project.Sync(0);

        await Restore(sense.Id);
        await _project.SyncAll();

        await AssertAllHave(edited);
    }

    // The device that restores doesn't know, and the one that did it is offline when FieldWorks syncs
    [Fact]
    public async Task MovedInWhileItWasDeleted_IsNotDeletedInFieldWorks()
    {
        var (_, sense) = await CreateFullEntry(devices: 2);
        var (restorer, other) = (_project.Devices[0], _project.Devices[1]);
        var moved = await _project.FwData.CreateExampleSentence(_entryId, (await _project.FwData.GetEntry(_entryId))!.Senses[0].Id, NewExample("moves"));
        await _project.SyncAll();
        await restorer.Api.DeleteSense(_entryId, sense.Id);
        await other.Api.MoveExampleSentence(_entryId, sense.Id, moved.Id, new(sense.ExampleSentences[1].Id, null), MoveKind.Reparent);
        await Restore(sense.Id);
        await _project.Sync(0);
        await other.DataModel.SyncWith(_project.Services.GetRequiredService<DataModel>());

        await _project.SyncFieldWorks();

        (await _project.FwData.GetEntry(_entryId))!.Senses[1].ExampleSentences.Should().HaveCount(3).And.Contain(e => e.Id == moved.Id);
        await _project.SyncAll();
        await AssertAllHave((await _project.FwData.GetEntry(_entryId))!);
    }

    // Neither FieldWorks nor the device that restores ever saw it, and the one that added it is offline again
    [Fact]
    public async Task AddedWhileItWasDeleted_ReachesFieldWorksWithTheNextSync()
    {
        var (_, sense) = await CreateFullEntry(devices: 2);
        var (restorer, other) = (_project.Devices[0], _project.Devices[1]);
        await restorer.Api.DeleteSense(_entryId, sense.Id);
        var added = await other.Api.CreateExampleSentence(_entryId, sense.Id, NewExample("added"));
        await Restore(sense.Id);
        await _project.Sync(0);
        await other.DataModel.SyncWith(_project.Services.GetRequiredService<DataModel>());

        await _project.SyncFieldWorks();

        (await _project.FwData.GetEntry(_entryId))!.Senses[1].ExampleSentences.Should().HaveCount(3).And.Contain(e => e.Id == added.Id);
        await _project.SyncAll();
        await AssertAllHave((await _project.FwData.GetEntry(_entryId))!);
    }

    // Small random histories. The same ones run a second time without the deletes and restores
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RandomHistories_NothingIsMissing(int seed) => (await Run(seed)).Should().Match<Result>(r => r.Missing.Length == 0);

    /// <summary>Set RESTORE_SEEDS=from-to to run more of them; the output counts what differed.</summary>
    [Fact]
    public async Task ManySeeds()
    {
        if (Environment.GetEnvironmentVariable("RESTORE_SEEDS")?.Split('-') is not [var from, var to]) return;
        var results = new List<Result>();
        for (var seed = int.Parse(from); seed <= int.Parse(to); seed++)
        {
            results.Add(await Run(seed));
            foreach (var project in _projects) await project.DisposeAsync();
            _projects.Clear();
        }
        output.WriteLine($"{results.Count} histories, {results.Count(r => r.Missing.Length > 0)} lack something, {results.Count(r => r.IsSame)} are the same in every place");
        results.Should().OnlyContain(r => r.Missing.Length == 0);
    }

    private record Result(int Seed, string[] Missing, bool IsSame, string Log);

    private async Task<Result> Run(int seed)
    {
        var random = new Random(seed);
        var log = new StringBuilder();
        Entry[] entries = [.. Enumerable.Range(0, 3).Select(i => new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = $"w{i}" }, Senses = [NewSense($"{i}a", $"{i}a.0", $"{i}a.1"), NewSense($"{i}b", $"{i}b.0")] })];
        var devices = random.Next(2, 4);
        async Task Fill(Project project)
        {
            foreach (var entry in entries) await project.FwData.CreateEntry(entry.Copy());
        }
        var actual = await CreateProject(devices, Fill);
        var control = await CreateProject(devices, Fill);

        for (var step = 0; step < 20; step++)
        {
            // the last one is FieldWorks
            var d = random.Next(devices + 1);
            var isFieldWorks = d == devices;
            IMiniLcmApi Api(Project project) => isFieldWorks ? project.FwData : project.Devices[d].Api;
            var api = Api(actual);
            var words = await api.GetEntries().OrderBy(e => e.LexemeForm["en"]).ToArrayAsync();
            var (word, target) = (words[random.Next(words.Length)], words[random.Next(words.Length)]);
            var sense = word.Senses.Count == 0 ? null : word.Senses[random.Next(word.Senses.Count)];
            var example = sense is not { ExampleSentences.Count: > 0 } ? null : sense.ExampleSentences[random.Next(sense.ExampleSentences.Count)];
            void Log(string what) => log.Append($"\n  {step} {(isFieldWorks ? "FieldWorks" : $"device {d}")}: {what}");
            async Task Both(string what, Func<IMiniLcmApi, Task> change)
            {
                Log(what);
                await change(api);
                await change(Api(control));
            }

            var action = random.Next(10);
            // What FieldWorks changed since its last sync is gone with a delete there: nobody else ever saw it
            if (isFieldWorks && action < 3)
            {
                foreach (var project in new[] { actual, control }) await project.SyncFieldWorks();
                // That sync can have deleted it, or moved the example to another sense
                var senses = (await api.GetEntries().ToArrayAsync()).SelectMany(e => e.Senses);
                sense = senses.FirstOrDefault(s => action == 2 ? s.ExampleSentences.Any(e => e.Id == example?.Id) : s.Id == sense?.Id);
            }
            switch (action)
            {
                case 0 or 1 when sense is not null:
                    Log($"delete sense {sense.Gloss["en"]}");
                    await api.DeleteSense(sense.EntryId, sense.Id);
                    break;
                case 2 when sense is not null && example is not null:
                    Log($"delete example {example.Sentence["en"].GetPlainText()}");
                    await api.DeleteExampleSentence(sense.EntryId, sense.Id, example.Id);
                    break;
                case 3 or 4 when !isFieldWorks:
                    var service = actual.Devices[d].GetService<EntryRestoreService>();
                    var ids = await GetDeleted(service, word.Id);
                    if (ids.Length == 0) break;
                    Log($"restore one of {word.LexemeForm["en"]}");
                    await service.RestorePart(ids[random.Next(ids.Length)]);
                    break;
                case 5 when sense is not null:
                    var added = NewExample($"new{step}");
                    await Both($"add new{step} to {sense.Gloss["en"]}", a => a.CreateExampleSentence(word.Id, sense.Id, added.Copy()));
                    break;
                case 6 when example is not null && target.Senses.Count > 0 && target.Senses[0].Id != sense!.Id:
                    await Both($"move {example.Sentence["en"].GetPlainText()} to {target.Senses[0].Gloss["en"]}",
                        a => a.MoveExampleSentence(target.Id, target.Senses[0].Id, example.Id, new(null, null), MoveKind.Reparent));
                    break;
                case 7 when sense is not null:
                    await Both($"edit {sense.Gloss["en"]}", a => a.UpdateSense(word.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString($"edit {step}", "en"))));
                    break;
                default:
                    Log("sync");
                    foreach (var project in new[] { actual, control }) await (isFieldWorks ? project.SyncFieldWorks() : project.Sync(d));
                    break;
            }
        }

        await actual.SyncAll();
        await control.SyncAll();
        await AssertConsistent(actual, log.ToString());
        // One person brings back all that was deleted, on a device that knows everything
        var last = actual.Devices[0].GetService<EntryRestoreService>();
        for (var found = true; found;)
        {
            found = false;
            foreach (var entry in entries)
            {
                foreach (var id in await GetDeleted(last, entry.Id))
                {
                    await last.RestorePart(id);
                    found = true;
                }
            }
        }
        await actual.SyncAll();
        await AssertConsistent(actual, log.ToString());

        var (result, expected) = (await Describe(actual.FwData), await Describe(control.FwData));
        var missing = expected.SelectMany(Words).Except(result.SelectMany(Words)).ToArray();
        if (missing.Length > 0) output.WriteLine($"seed {seed}:{log}\nmissing: {string.Join(", ", missing)}");
        return new Result(seed, missing, result.SequenceEqual(expected), log.ToString());

        static string[] Words(string line) => line.Split(' ', '[', ']', ',', ':');
        static async Task<Guid[]> GetDeleted(EntryRestoreService service, Guid entryId)
        {
            var parts = await service.GetDeletedParts(entryId);
            return [.. parts.Senses.Select(s => s.Id), .. parts.ExampleSentences.Select(e => e.Id)];
        }
    }

    private static async Task AssertConsistent(Project project, string log)
    {
        var expected = await Describe(project.FwData);
        (await Describe(project.Crdt)).Should().Equal(expected, log);
        foreach (var device in project.Devices) (await Describe(device.Api)).Should().Equal(expected, log);
        (await project.SyncFieldWorks()).Should().Be((0, 0), log);
    }

    private static async Task<List<string>> Describe(IMiniLcmApi api) => await api.GetEntries().OrderBy(e => e.LexemeForm["en"]).Select(entry =>
        $"{entry.LexemeForm["en"]}: " + string.Join(' ', entry.Senses.Select(s =>
            $"{s.Gloss["en"]}({(s.Definition.TryGetValue("en", out var d) ? d.GetPlainText().Replace(' ', '-') : "")})[{string.Join(',', s.ExampleSentences.Select(e => e.Sentence["en"].GetPlainText()))}]"))).ToListAsync();
}
