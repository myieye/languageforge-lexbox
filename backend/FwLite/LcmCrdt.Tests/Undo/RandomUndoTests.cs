using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Undo;

/// <summary>Random edits, undos, redos and syncs on several devices.</summary>
public class RandomUndoTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly List<MiniLcmApiFixture> _devices = [];

    public async Task InitializeAsync()
    {
        for (var i = 0; i < 3; i++)
        {
            var device = MiniLcmApiFixture.Create(seedWs: i == 0);
            await device.InitializeAsync();
            _devices.Add(device);
        }
    }

    public async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.DisposeAsync();
    }

    private static RichMultiString Rich(string text) => new() { ["en"] = new RichString(text, "en") };
    private static async Task<Entry[]> State(MiniLcmApiFixture device) => [.. (await device.Api.GetAllEntries().ToArrayAsync()).OrderBy(e => e.Id)];

    private static void AssertSame(Entry[] actual, Entry[] expected, string because) =>
        actual.Should().BeEquivalentTo(expected, o => o.WithStrictOrderingFor(e => e.Senses)
            .WithStrictOrderingFor(i => i.Path.EndsWith("ExampleSentences") || i.Path.EndsWith("Pictures") || i.Path.EndsWith("Components")), because);

    public static TheoryData<int> Seeds()
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("UNDO_SEEDS"), out var n) ? n : 3;
        var first = int.TryParse(Environment.GetEnvironmentVariable("UNDO_FIRST_SEED"), out var f) ? f : 0;
        return [.. Enumerable.Range(first, count)];
    }

    // One device, or several that have everything: an undo gives exactly what was there
    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Alone_EveryUndoAndRedoIsExact(int seed)
    {
        var random = new Random(seed);
        var device = _devices[0];
        var service = device.GetService<EditUndoService>();
        for (var i = 0; i < 4; i++) await RandomEdit(random, device);
        while (service.Depth.Undo > 0) await service.Undo();
        List<Entry[]> states = [await State(device)];
        while (states.Count < 13)
        {
            var name = await RandomEdit(random, device);
            if (service.Depth.Undo == states.Count - 1) continue; // it changed nothing
            service.Depth.Undo.Should().Be(states.Count);
            output.WriteLine($"{states.Count}: {name}");
            states.Add(await State(device));
        }
        var at = states.Count - 1;
        for (var step = 0; step < 40; step++)
        {
            var undo = at == states.Count - 1 || (at > 0 && random.Next(100) < 60);
            at += undo ? -1 : 1;
            var result = undo ? await service.Undo() : await service.Redo();
            result.Outcome.Should().Be(UndoOutcome.Done, $"{(undo ? "undo" : "redo")} to {at}");
            AssertSame(await State(device), states[at], $"{(undo ? "undo" : "redo")} to {at}");
        }
        await device.DataModel.RegenerateSnapshots();
        AssertSame(await State(device), states[at], "regenerated");
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Several_DevicesEndUpTheSame(int seed)
    {
        var random = new Random(seed);
        for (var i = 0; i < 4; i++) await RandomEdit(random, _devices[0]);
        foreach (var device in _devices) await _devices[0].DataModel.SyncWith(device.DataModel);

        var outcomes = new Dictionary<string, int>();
        for (var step = 0; step < 60; step++)
        {
            var device = _devices[random.Next(_devices.Count)];
            var action = random.Next(100);
            string name;
            if (action < 45) name = await RandomEdit(random, device);
            else if (action < 70) name = "undo " + (await device.GetService<EditUndoService>().Undo()).Outcome;
            else if (action < 80) name = "redo " + (await device.GetService<EditUndoService>().Redo()).Outcome;
            else
            {
                name = "sync";
                await device.DataModel.SyncWith(_devices[random.Next(_devices.Count)].DataModel);
            }
            output.WriteLine($"{step}: {_devices.IndexOf(device)} {name}");
            outcomes[name] = outcomes.GetValueOrDefault(name) + 1;
        }
        for (var round = 0; round < 2; round++)
        {
            foreach (var device in _devices.Skip(1)) await _devices[0].DataModel.SyncWith(device.DataModel);
        }
        output.WriteLine(string.Join(", ", outcomes));

        var incremental = new List<Entry[]>();
        foreach (var device in _devices) incremental.Add(await State(device));
        foreach (var device in _devices) await device.DataModel.RegenerateSnapshots();
        var expected = await State(_devices[0]);
        foreach (var device in _devices.Skip(1)) AssertSame(await State(device), expected, $"device {_devices.IndexOf(device)}, regenerated");
        // needs Harmony fork PR 4: without it rows go missing after a late commit, also without an undo
        if (Environment.GetEnvironmentVariable("UNDO_CHECK_INCREMENTAL") is not null)
        {
            for (var i = 0; i < _devices.Count; i++) AssertSame(incremental[i], expected, $"device {i}, incremental");
        }
    }

    private static async Task<string> RandomEdit(Random random, MiniLcmApiFixture device)
    {
        var api = device.Api;
        var entries = await State(device);
        T? Pick<T>(IEnumerable<T> items) where T : class => items.ToArray() is { Length: > 0 } all ? all[random.Next(all.Length)] : null;
        Guid NewId() { var bytes = new byte[16]; random.NextBytes(bytes); return new Guid(bytes); }
        var text = $"t{random.Next(1000)}";
        Sense NewSense() => new()
        {
            Id = NewId(), Gloss = { ["en"] = text }, Definition = Rich(text),
            ExampleSentences = [.. Enumerable.Range(0, random.Next(3)).Select(i => new ExampleSentence { Id = NewId(), Sentence = Rich(text + i), Translations = [new Translation { Id = NewId(), Text = Rich(text) }] })],
            Pictures = [.. Enumerable.Range(0, random.Next(3)).Select(i => new Picture { Id = NewId(), MediaUri = new MediaUri(NewId(), "test"), Caption = Rich(text + i) })],
        };
        var entry = Pick(entries);
        var other = Pick(entries.Where(e => e.Id != entry?.Id));
        var sense = entry is null ? null : Pick(entry.Senses);
        var example = sense is null ? null : Pick(sense.ExampleSentences);
        var picture = sense is null ? null : Pick(sense.Pictures);
        var anywhere = new BetweenPosition(null, null);

        async Task Change(Action<Entry> change)
        {
            var after = entry!.Copy();
            change(after);
            await api.UpdateEntry(entry, after);
        }

        var (name, edit) = (entry is null ? 0 : random.Next(18)) switch
        {
            0 or 1 => ("new entry", (Func<Task>)(() => api.CreateEntry(new Entry { Id = NewId(), LexemeForm = { ["en"] = $"w{random.Next(6)}" }, Senses = [NewSense(), NewSense()] }))),
            2 => ("delete entry", () => api.DeleteEntry(entry!.Id)),
            3 => ("text", () => Change(e => { e.LexemeForm["en"] = text; e.Note = random.Next(2) == 0 ? new() : Rich(text); })),
            4 => ("citation", () => Change(e => { if (!e.CitationForm.Remove("en")) e.CitationForm["en"] = text; })),
            5 => ("new sense", () => Change(e => e.Senses.Insert(random.Next(e.Senses.Count + 1), NewSense()))),
            6 when sense is not null => ("delete sense", () => Change(e => e.Senses.RemoveAll(s => s.Id == sense.Id))),
            7 when sense is not null && other is not null => ("move sense", () => api.MoveSense(other.Id, sense.Id, anywhere, MoveKind.Reparent)),
            8 => ("reorder senses", () => Change(e => e.Senses.Reverse())),
            9 when sense is not null => ("gloss", () => Change(e => { var s = e.Senses.First(x => x.Id == sense.Id); s.Gloss["en"] = text; s.Definition = random.Next(2) == 0 ? new() : Rich(text); })),
            10 when sense is not null => ("new example", () => Change(e => e.Senses.First(x => x.Id == sense.Id).ExampleSentences.Add(new ExampleSentence { Id = NewId(), Sentence = Rich(text) }))),
            11 when example is not null => ("delete example", () => Change(e => e.Senses.First(x => x.Id == sense!.Id).ExampleSentences.RemoveAll(x => x.Id == example.Id))),
            12 when example is not null => ("example text", () => Change(e => { var x = e.Senses.First(x => x.Id == sense!.Id).ExampleSentences.First(x => x.Id == example.Id); x.Sentence = Rich(text); if (x.Translations.Count > 0) x.Translations[0].Text = Rich(text); })),
            13 when example is not null && Pick(other?.Senses ?? []) is { } target => ("move example", () => api.MoveExampleSentence(other!.Id, target.Id, example.Id, anywhere, MoveKind.Reparent)),
            14 when picture is not null => ("delete picture", () => api.DeletePicture(entry!.Id, sense!.Id, picture.Id)),
            15 when picture is not null => ("caption and order", () => Change(e => { var s = e.Senses.First(x => x.Id == sense!.Id); s.Pictures.First(p => p.Id == picture.Id).Caption = Rich(text); s.Pictures.Reverse(); })),
            16 when other is not null && sense is not null => ("link", () => api.SubmitCreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = other.Id, ComponentEntryId = entry!.Id, ComponentSenseId = random.Next(2) == 0 ? sense.Id : null })),
            17 when entry!.Components.Count > 0 => ("remove link", () => Change(e => e.Components.Clear())),
            _ => ("word", () => Change(e => e.LexemeForm["en"] = text)),
        };
        await device.GetService<EditUndoService>().Edit(async () => { await edit(); return true; });
        return name;
    }
}
