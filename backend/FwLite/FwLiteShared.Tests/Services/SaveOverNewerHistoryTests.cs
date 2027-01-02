using FwLiteShared.Events;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using LcmCrdt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Project;
using Moq;
using SIL.Harmony;
using SIL.Harmony.Core;

namespace FwLiteShared.Tests.Services;

/// <summary>
/// Two windows of one project and a second device that syncs with it change the same word at random. Whoever saves only knows what
/// that window loaded last. Each text that a save replaced has to be one that the window had seen, or be in the answer.
/// </summary>
public class SaveOverNewerHistoryTests : IDisposable
{
    private static readonly Guid FieldId = CustomFieldDefinition.MakeId("LexSense", "MultiUnicode", "extra");
    private static readonly Guid SingleFieldId = CustomFieldDefinition.MakeId("LexSense", "String", "single");
    private readonly string _projectPath = Directory.CreateTempSubdirectory("fwlite-over-newer-").FullName;
    private readonly List<ServiceProvider> _devices = [];
    private readonly ProjectSaveQueue _queue = new(NullLogger<ProjectSaveQueue>.Instance);

    public void Dispose()
    {
        _devices.ForEach(device => device.Dispose());
        Directory.Delete(_projectPath, recursive: true);
    }

    private sealed record Field(string Name, Func<Entry, string?> Get, Action<Entry, string> Set)
    {
        public static Field Plain(string name, string ws, Func<Entry, MultiString> of) =>
            new($"{name} {ws}", e => of(e)[ws], (e, text) => { of(e)[ws] = text; if (text == "") of(e).Values.Remove(ws); });
        public static Field Rich(string name, string ws, Func<Entry, RichMultiString> of) =>
            new($"{name} {ws}", e => of(e).TryGetValue(ws, out var text) ? text.GetPlainText() : "", (e, text) => { of(e)[ws] = new RichString(text, ws); if (text == "") of(e).Remove(ws); });
    }

    private static readonly Field[] Fields =
    [
        .. new[] { "en", "fr" }.SelectMany(ws => new[]
        {
            Field.Plain("lexeme", ws, e => e.LexemeForm),
            Field.Rich("note", ws, e => e.Note),
            Field.Plain("gloss", ws, e => e.Senses[0].Gloss),
            Field.Rich("definition", ws, e => e.Senses[0].Definition),
            Field.Rich("sentence", ws, e => e.Senses[0].ExampleSentences[0].Sentence),
            Field.Rich("translation", ws, e => e.Senses[0].ExampleSentences[0].Translations[0].Text),
            Field.Rich("custom", ws, e => e.Senses[0].CustomFields!.Texts.TryGetValue(FieldId, out var texts) ? texts : e.Senses[0].CustomFields!.Texts[FieldId] = new()),
        }),
        // One text, in whatever language it was typed last
        new("single", e => e.Senses[0].CustomFields!.Texts.GetValueOrDefault(SingleFieldId)?.Values.Single().GetPlainText(), (e, text) =>
        {
            e.Senses[0].CustomFields!.Texts.Remove(SingleFieldId);
            if (text == "") return;
            var ws = text[^1] % 2 == 0 ? "en" : "fr";
            e.Senses[0].CustomFields!.Texts[SingleFieldId] = new() { [ws] = new RichString(text, ws) };
        }),
        new("reference", e => e.Senses[0].ExampleSentences[0].Reference?.GetPlainText(), (e, text) => e.Senses[0].ExampleSentences[0].Reference = text == "" ? null : new RichString(text, "en")),
    ];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task EachReplacedTextWasSeenOrIsInTheAnswer(int seed)
    {
        var random = new Random(seed);
        var fields = Fields.ToArray();
        random.Shuffle(fields);
        fields = [.. fields.Take(6), Fields.Single(f => f.Name == "single")]; // few, so that they meet
        var projectId = Guid.NewGuid();
        var here = await Open("here", projectId);
        var there = await Open("there", projectId);
        foreach (var ws in new[] { "en", "fr" })
        {
            foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
                await here.Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = ws, Type = type, Name = ws, Abbreviation = ws, Font = "" });
        }
        await here.Api.CreateCustomFieldDefinition(new() { Id = FieldId, Class = "LexSense", Type = "MultiUnicode", Name = "extra", Label = "extra" });
        await here.Api.CreateCustomFieldDefinition(new() { Id = SingleFieldId, Class = "LexSense", Type = "String", Name = "single", Label = "single" });
        var entryId = (await here.Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            Senses = [new() { Id = Guid.NewGuid(), CustomFields = new(), ExampleSentences = [new() { Id = Guid.NewGuid(), Translations = [new() { Id = Guid.NewGuid(), Text = new() }] }] }],
        })).Id;
        await here.Data.SyncWith(there.Data);
        // the clock of the other device is ahead
        there.Services.GetRequiredService<IHybridDateTimeProvider>().TakeLatestTime([new(DateTimeOffset.UtcNow.AddHours(1), 0)]);

        MiniLcmJsInvokable[] windows = [JsApi(here), JsApi(here)];
        Entry[] shown = [await Load(), await Load()];
        var (texts, replacedUnseen, synced) = (0, 0, 0);
        for (var step = 0; step < 60; step++)
        {
            var window = random.Next(2);
            switch (random.Next(6))
            {
                case 0:
                    shown[window] = await Load();
                    break;
                case 1:
                    var before = await there.Api.GetEntry(entryId) ?? throw new InvalidOperationException();
                    await there.Api.UpdateEntry(before, Edited(before), null, null);
                    await here.Data.SyncWith(there.Data);
                    synced++;
                    break;
                default:
                    await Save(window);
                    break;
            }
        }
        foreach (var window in windows) window.Dispose();
        replacedUnseen.Should().BeGreaterThan(5);
        synced.Should().BeGreaterThan(3);

        async Task Save(int window)
        {
            var (before, after, stored) = (shown[window], Edited(shown[window]), await Load());
            var (saved, replaced) = await windows[window].UpdateEntryOverNewer(before, after);
            shown[window] = random.Next(2) == 0 ? saved : after; // the page can be behind
            foreach (var field in Fields)
            {
                var (from, to, was, isNow) = (Text(before), Text(after), Text(stored), Text(saved));
                isNow.Should().Be(from == to ? was : to, field.Name);
                if (from == to || was == from || was == to) continue;
                replacedUnseen++;
                replaced.Should().NotBeNull(field.Name);
                Text(replaced!).Should().Be(was, field.Name);

                string Text(Entry entry) => field.Get(entry) ?? "";
            }
        }

        async Task<Entry> Load() => (await here.Api.GetEntry(entryId))!;

        Entry Edited(Entry entry)
        {
            var edited = entry.Copy();
            foreach (var field in random.GetItems(fields, random.Next(1, 4))) field.Set(edited, random.Next(8) == 0 ? "" : $"text {++texts}");
            return edited;
        }
    }

    private sealed record Device(IServiceProvider Services, CrdtProject Project, IMiniLcmApi Api, DataModel Data);

    private async Task<Device> Open(string code, Guid projectId)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationRoot([]))
            .AddLcmCrdtClient()
            .AddSingleton(Mock.Of<IServerHttpClientProvider>())
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .BuildServiceProvider();
        _devices.Add(services);
        var scope = services.CreateAsyncScope().ServiceProvider;
        var project = await scope.GetRequiredService<CrdtProjectsService>().CreateProject(new(code, code, projectId));
        return new(scope, project, await scope.OpenCrdtProject(project), scope.GetRequiredService<DataModel>());
    }

    private MiniLcmJsInvokable JsApi(Device device)
    {
        var bus = new ProjectEventBus(new GlobalEventBus(NullLogger<GlobalEventBus>.Instance), NullLogger<ProjectEventBus>.Instance);
        return ActivatorUtilities.CreateInstance<MiniLcmJsInvokable>(device.Services, device.Api, Mock.Of<IBackgroundSyncService>(), device.Project,
            new MiniLcmApiNotifyWrapperFactory(bus), _queue);
    }
}
