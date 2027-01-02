using System.Text;
using LcmCrdt.Data;
using LcmCrdt.Utils;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using Xunit.Abstractions;

namespace LcmCrdt.Tests;

/// <summary>
/// Small random histories on two or three devices that delete and restore senses and examples, edit, move, link and sync.
/// The same history runs a second time without the deletes and restores. When everything is restored in the end, nothing may be missing.
/// </summary>
public class RandomPartRestoreTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly List<MiniLcmApiFixture> _all = [];
    /// <summary>Runs in which every part is also where it is without the deletes</summary>
    private int _same;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var device in _all) await device.DisposeAsync();
    }

    /// <summary>A server and the devices of one run.</summary>
    private class Group
    {
        public required MiniLcmApiFixture Server { get; init; }
        public required MiniLcmApiFixture[] Devices { get; init; }

        /// <summary>What the app does in a sync.</summary>
        public async Task Sync(int device)
        {
            var model = Devices[device].DataModel;
            var results = await model.SyncWith(Server.DataModel);
            Commit[] commits = [.. results.MissingFromLocal, .. results.MissingFromRemote];
            if ((await Devices[device].GetService<EntryRestoreService>().RestoreLateParts(commits)).Length > 0) await model.SyncWith(Server.DataModel);
            await Devices[device].GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, commits.Select(c => c.Id));
        }

        public async Task SyncAll()
        {
            for (var round = 0; round < 3; round++)
                for (var i = 0; i < Devices.Length; i++) await Sync(i);
        }
    }

    private async Task<Group> CreateGroup(int devices, Entry[] entries)
    {
        async Task<MiniLcmApiFixture> Add(bool seedWs)
        {
            var device = MiniLcmApiFixture.Create(seedWs: seedWs);
            _all.Add(device);
            await device.InitializeAsync();
            return device;
        }
        var server = await Add(true);
        foreach (var entry in entries) await server.Api.CreateEntry(entry.Copy());
        var group = new Group { Server = server, Devices = [.. await Task.WhenAll(Enumerable.Range(0, devices).Select(_ => Add(false)))] };
        for (var i = 0; i < devices; i++) await group.Sync(i);
        return group;
    }

    private static ExampleSentence NewExample(string text) => new() { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(text, "en") } };
    private static Sense NewSense(string gloss, int examples) => new()
    {
        Id = Guid.NewGuid(),
        Gloss = { ["en"] = gloss },
        ExampleSentences = [.. Enumerable.Range(0, examples).Select(i => NewExample($"{gloss}.{i}"))],
    };

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    public async Task NothingIsMissing(int seed, bool deleteEntriesToo)
    {
        (await Run(seed, deleteEntriesToo)).Should().BeEmpty();
    }

    /// <summary>Set RESTORE_SEEDS=from-to to run more of them; the output counts what differed.</summary>
    [Fact]
    public async Task ManySeeds()
    {
        if (Environment.GetEnvironmentVariable("RESTORE_SEEDS")?.Split('-') is not [var from, var to]) return;
        var differing = new List<string>();
        for (var seed = int.Parse(from); seed <= int.Parse(to); seed++)
        {
            if (await Run(seed, seed % 2 == 0) is not "" and var difference) differing.Add($"{seed}: {difference}");
            foreach (var device in _all) await device.DisposeAsync();
            _all.Clear();
        }
        output.WriteLine($"{differing.Count} lack something, {_same} are the same in every place\n{string.Join('\n', differing)}");
        differing.Should().BeEmpty();
    }

    /// <returns>what is missing, or empty</returns>
    private async Task<string> Run(int seed, bool deleteEntriesToo)
    {
        var random = new Random(seed);
        var log = new StringBuilder();
        Entry[] entries = [.. Enumerable.Range(0, 3).Select(i => new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = $"w{i}" }, Senses = [NewSense($"{i}a", 2), NewSense($"{i}b", 1)] })];
        var devices = random.Next(2, 4);
        var actual = await CreateGroup(devices, entries);
        var control = await CreateGroup(devices, entries);

        for (var step = 0; step < 24; step++)
        {
            var d = random.Next(devices);
            var api = actual.Devices[d].Api;
            var service = actual.Devices[d].GetService<EntryRestoreService>();
            var words = await api.GetEntries().OrderBy(e => e.LexemeForm["en"]).ToArrayAsync();
            if (words.Length == 0) continue;
            var word = words[random.Next(words.Length)];
            var target = words[random.Next(words.Length)];
            var sense = word.Senses.Count == 0 ? null : word.Senses[random.Next(word.Senses.Count)];
            var example = sense is not { ExampleSentences.Count: > 0 } ? null : sense.ExampleSentences[random.Next(sense.ExampleSentences.Count)];
            var action = random.Next(12);
            void Log(string what) => log.Append($"\n  {step} device {d}: {what}");
            async Task Both(string what, Func<IMiniLcmApi, Task> change)
            {
                Log(what);
                await change(api);
                await change(control.Devices[d].Api);
            }

            switch (action)
            {
                case 0 or 1 when sense is not null:
                    Log($"delete sense {sense.Gloss["en"]}");
                    await api.DeleteSense(word.Id, sense.Id);
                    break;
                case 2 when example is not null:
                    Log($"delete example {example.Sentence["en"].GetPlainText()}");
                    await api.DeleteExampleSentence(word.Id, sense!.Id, example.Id);
                    break;
                case 3 when deleteEntriesToo && words.Length > 1:
                    Log($"delete {word.LexemeForm["en"]}");
                    await api.DeleteEntry(word.Id);
                    break;
                case 4 or 5:
                    var parts = await service.GetDeletedParts(word.Id);
                    Guid[] ids = [.. parts.Senses.Select(s => s.Id), .. parts.ExampleSentences.Select(e => e.Id)];
                    if (ids.Length == 0) break;
                    Log($"restore one of {word.LexemeForm["en"]}");
                    await service.RestorePart(ids[random.Next(ids.Length)]);
                    break;
                case 6 when sense is not null:
                    var added = NewExample($"new{step}");
                    await Both($"add new{step} to {sense.Gloss["en"]}", a => a.CreateExampleSentence(word.Id, sense.Id, added.Copy()));
                    break;
                case 7:
                    var newSense = NewSense($"new{step}", 1);
                    await Both($"add new{step} to {word.LexemeForm["en"]}", a => a.CreateSense(word.Id, newSense.Copy()));
                    break;
                // never the other way round, because a loop is refused
                case 8 when sense is not null && string.CompareOrdinal(target.LexemeForm["en"], word.LexemeForm["en"]) > 0:
                    await Both($"link {target.LexemeForm["en"]} to {sense.Gloss["en"]}",
                        a => a.CreateComplexFormComponent(new() { ComplexFormEntryId = target.Id, ComponentEntryId = word.Id, ComponentSenseId = sense.Id }));
                    break;
                case 9 when example is not null && target.Senses.Count > 0:
                    await Both($"move {example.Sentence["en"].GetPlainText()} to {target.Senses[0].Gloss["en"]}",
                        a => a.MoveExampleSentence(target.Id, target.Senses[0].Id, example.Id, new(null, null), target.Senses[0].Id == sense!.Id ? MoveKind.Reorder : MoveKind.Reparent));
                    break;
                default:
                    Log("sync");
                    await actual.Sync(d);
                    await control.Sync(d);
                    break;
            }
        }

        await actual.SyncAll();
        await control.SyncAll();
        await AssertConsistent(actual, log.ToString());
        // One person brings back all that was deleted, on a device that knows everything
        var last = actual.Devices[0].GetService<EntryRestoreService>();
        foreach (var entry in entries) await last.RestoreEntry(entry.Id);
        for (var found = true; found;)
        {
            found = false;
            foreach (var entry in entries)
            {
                var parts = await last.GetDeletedParts(entry.Id);
                foreach (var id in parts.Senses.Select(s => s.Id).Concat(parts.ExampleSentences.Select(e => e.Id)))
                {
                    await last.RestorePart(id);
                    found = true;
                }
            }
        }
        await actual.SyncAll();
        await AssertConsistent(actual, log.ToString());

        if ((await DescribeInOrder(actual.Devices[0])).SequenceEqual(await DescribeInOrder(control.Devices[0]))) _same++;
        var expected = await Describe(control.Devices[0]);
        var missing = expected.Except(await Describe(actual.Devices[0])).ToArray();
        if (missing.Length == 0) return "";
        output.WriteLine($"seed {seed}:{log}\nmissing: {string.Join(", ", missing)}");
        return string.Join(", ", missing);
    }

    private static async Task AssertConsistent(Group group, string log)
    {
        var first = await DescribeInOrder(group.Devices[0]);
        foreach (var device in group.Devices)
        {
            (await DescribeInOrder(device)).Should().Equal(first, log);
            await using var db = await device.GetService<Microsoft.EntityFrameworkCore.IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            db.Senses.Count(s => !db.Entries.Any(e => e.Id == s.EntryId)).Should().Be(0, log);
            db.ExampleSentences.Count(e => !db.Senses.Any(s => s.Id == e.SenseId)).Should().Be(0, log);
        }
        var commits = group.Server.DbContext.Set<Commit>().Count();
        await group.SyncAll();
        group.Server.DbContext.Set<Commit>().Count().Should().Be(commits, "nothing is left to bring back" + log);
        await group.Devices[0].DataModel.RegenerateSnapshots();
        (await DescribeInOrder(group.Devices[0])).Should().Equal(first, log);
    }

    /// <summary>What there is, wherever it is.</summary>
    private static async Task<HashSet<string>> Describe(MiniLcmApiFixture device)
    {
        var parts = new HashSet<string>();
        await foreach (var entry in device.Api.GetEntries())
        {
            foreach (var sense in entry.Senses)
            {
                parts.Add(sense.Gloss["en"]);
                foreach (var example in sense.ExampleSentences) parts.Add($"example {example.Sentence["en"].GetPlainText()}");
            }
            foreach (var link in entry.Components) parts.Add($"{entry.LexemeForm["en"]} has {link.ComponentHeadword} {link.ComponentSenseId}");
        }
        return parts;
    }

    private static async Task<List<string>> DescribeInOrder(MiniLcmApiFixture device) => await device.Api.GetEntries().OrderBy(e => e.LexemeForm["en"]).Select(entry =>
        $"{entry.LexemeForm["en"]}: {string.Join(' ', entry.Senses.Select(s => $"{s.Gloss["en"]}[{string.Join(',', s.ExampleSentences.Select(e => e.Sentence["en"].GetPlainText()))}]"))}; "
        + string.Join(' ', entry.Components.Select(c => $"{c.ComponentHeadword}/{c.ComponentSenseId}").Order())).ToListAsync();
}
