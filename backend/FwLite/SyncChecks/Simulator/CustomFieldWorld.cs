using System.Xml.Linq;
using LexCore.Sync;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;
using SyncChecks.RawFwData;
using SIL.LCModel.DomainServices;
using Xunit.Abstractions;

namespace SyncChecks.Simulator;

/// <summary>One project with custom fields: a FieldWorks user, a second one, FW Lite, and the server between them</summary>
public sealed class CustomFieldWorld(ITestOutputHelper output) : IAsyncDisposable
{
    public const string SingleText = "Parsing Note";
    public const string MultiText = "Speaker";

    private static readonly Dictionary<string, int> Classes = new()
    {
        ["LexEntry"] = LexEntryTags.kClassId, ["LexSense"] = LexSenseTags.kClassId, ["LexExampleSentence"] = LexExampleSentenceTags.kClassId
    };

    public Simulation Simulation { get; private set; } = null!;
    public FlexUser X { get; private set; } = null!;
    public FlexUser Y { get; private set; } = null!;
    public FwLiteUser Lite { get; private set; } = null!;
    /// <summary>What the server logged as an error on the way</summary>
    public List<string> ServerErrors { get; } = [];

    /// <summary>Senses 0.0 to 2.0 have a text in both fields, and everybody has them</summary>
    public static async Task<CustomFieldWorld> Start(ITestOutputHelper output, CellarPropertyType multiType = CellarPropertyType.MultiUnicode)
    {
        var world = new CustomFieldWorld(output) { Simulation = await Simulation.Start() };
        world.X = await world.Simulation.AddFlexUser("x");
        world.X.Edit(cache =>
        {
            AddField(cache, "LexSense", MultiText, multiType);
            for (var entry = 0; entry < 3; entry++)
            {
                SetSingle(cache, entry, "old");
                if (multiType is CellarPropertyType.MultiUnicode) SetMulti(cache, entry, "old");
            }
        });
        await world.X.SendReceive();
        await world.Merge();
        world.Lite = await world.Simulation.AddFwLiteUser("lite");
        world.Y = await world.Simulation.AddFlexUser("y");
        (await world.LiteText(0, SingleText)).Should().Be("en=old");
        return world;
    }

    /// <summary>Goes on where the other build stopped</summary>
    public static async Task<CustomFieldWorld> Import(ITestOutputHelper output)
    {
        var world = new CustomFieldWorld(output) { Simulation = await Simulation.Import() };
        world.Lite = await world.Simulation.AddFwLiteUser("lite");
        world.X = await world.Simulation.AddFlexUser("x");
        world.Y = await world.Simulation.AddFlexUser("y");
        return world;
    }

    public async Task UseNewFlexUsers()
    {
        X = await Simulation.AddFlexUser("x2");
        Y = await Simulation.AddFlexUser("y2");
    }

    public static void AddField(LcmCache cache, string @class, string name, CellarPropertyType type, int ws = WritingSystemServices.kwsAnals) =>
        new FieldDescription(cache)
        {
            Class = Classes[@class], Name = name, Userlabel = name, HelpString = "", Type = type,
            WsSelector = type is CellarPropertyType.String ? WritingSystemServices.kwsAnal : type is CellarPropertyType.MultiUnicode ? ws : 0
        }.UpdateCustomField();

    public static void DeleteField(LcmCache cache, string @class, string name)
    {
        FieldDescription.ClearDataAbout();
        var field = FieldDescription.FieldDescriptors(cache).Single(f => f.IsCustomField && f.Class == Classes[@class] && f.Name == name);
        field.MarkForDeletion = true;
        field.UpdateCustomField();
    }

    private static int Field(LcmCache cache, string name) => cache.MetaDataCacheAccessor.GetFieldId("LexSense", name, true);

    public static void SetSingle(LcmCache cache, int entry, string? text, string ws = "en") =>
        cache.DomainDataByFlid.SetString(cache.Sense(entry, 0).Hvo, Field(cache, SingleText), text is null ? null : TsStringUtils.MakeString(text, cache.WritingSystemFactory.GetWsFromStr(ws)));

    public static void SetMulti(LcmCache cache, int entry, string? text, string ws = "en", string field = MultiText) =>
        cache.DomainDataByFlid.get_MultiStringProp(cache.Sense(entry, 0).Hvo, Field(cache, field))
            .set_String(cache.WritingSystemFactory.GetWsFromStr(ws), text is null ? null : TsStringUtils.MakeString(text, cache.WritingSystemFactory.GetWsFromStr(ws)));

    public static void Set(LcmCache cache, string field, int entry, string? text, string ws = "en")
    {
        if (field == SingleText) SetSingle(cache, entry, text, ws);
        else SetMulti(cache, entry, text, ws);
    }

    public async Task SetInLite(string field, int entry, string? text, string ws = "en")
    {
        var definition = await Lite.Api.GetCustomFieldDefinitions().SingleAsync(f => f.Class == "LexSense" && f.Name == field);
        await Lite.Api.SetCustomFieldTexts<Sense>(SimulatedProject.EntryId(entry), SimulatedProject.SenseId(entry, 0),
            [new(definition.Id, ws, text is null ? null : new RichString(text, ws))]);
    }

    public Task<string> LiteText(int entry, string field) => LiteText(Lite, entry, field);

    private static async Task<string> LiteText(FwLiteUser user, int entry, string field) =>
        string.Join(", ", (await LiteTexts(user)).Where(t => t.Key.Object == SimulatedProject.SenseId(entry, 0) && t.Key.Field == field)
            .OrderBy(t => t.Key.Ws, StringComparer.Ordinal).Select(t => $"{t.Key.Ws}={t.Value}"));

    public string FlexText(int entry, string field) => string.Join(", ", FlexTexts(Simulation.ReadHub().Files)
        .Where(t => t.Key.Object == SimulatedProject.SenseId(entry, 0) && t.Key.Field == field)
        .OrderBy(t => t.Key.Ws, StringComparer.Ordinal).Select(t => $"{t.Key.Ws}={t.Value}"));

    public async Task<SyncJobResult> Merge()
    {
        var result = await Simulation.Server.Merge();
        var errors = Simulation.Server.TakeLoggedErrors().Select(e => e.ToString()).ToArray();
        ServerErrors.AddRange(errors);
        output.WriteLine($"merge: {result.Status} {result.SyncResult} {result.Error} {string.Join(" | ", errors)}");
        return result;
    }

    /// <summary>Everybody syncs until nothing changes, then all copies must be the same, and further syncs do nothing</summary>
    public async Task SettleAndCompare()
    {
        for (var round = 1; ; round++)
        {
            var before = CountCommits();
            await Lite.Sync();
            var x = await TrySendReceive(X);
            var y = await TrySendReceive(Y);
            (await Merge()).Error.Should().BeNull();
            output.WriteLine($"round {round}: {before} -> {CountCommits()}");
            if (CountCommits() == before && x && y) break;
            round.Should().BeLessThan(6, "syncing has to come to an end");
        }
        await Lite.Sync();

        var hub = Simulation.ReadHub().Files;
        var expected = FlexTexts(hub);
        foreach (var (name, files) in new[] { ("x", X.ReadFiles()), ("y", Y.ReadFiles()), ("server", Simulation.Server.ReadFlexFiles()) })
        {
            FlexTexts(files).Should().BeEquivalentTo(expected, $"{name} has the texts of the hub");
            FlexFields(files).Should().BeEquivalentTo(FlexFields(hub), $"{name} has the fields of the hub");
        }
        var device = await Simulation.AddFwLiteUser($"new device {Guid.NewGuid():N}");
        await Compare(Lite, "FW Lite");
        await Compare(device, "a new device");
        await device.ReplayHistory();
        await Compare(device, "a full replay");
        // FieldWorks can still open and save it
        X.Edit(cache => cache.SetGloss(20, 0, "still works"));
    }

    /// <summary>Compares a device with what a new clone would get</summary>
    public async Task Compare(FwLiteUser user, string name)
    {
        await user.Sync();
        var hub = Simulation.ReadHub().Files;
        (await user.Api.GetCustomFieldDefinitions().Select(f => $"{f.Class} {f.Name} {f.Type}").ToArrayAsync()).Should().BeEquivalentTo(FlexFields(hub), $"{name} has FieldWorks' fields");
        (await LiteTexts(user)).Should().BeEquivalentTo(FlexTexts(hub), $"{name} has FieldWorks' texts");
    }

    private async Task<bool> TrySendReceive(FlexUser user)
    {
        try
        {
            await user.SendReceive();
            return true;
        }
        catch (InvalidOperationException e)
        {
            output.WriteLine(e.Message);
            return false;
        }
    }

    private (int, int) CountCommits() => (Simulation.Lexbox.Commits.Count, Simulation.HgHub.CountCommits(SimulatedProject.Code));

    public static string[] FlexFields(RawProject files) => [.. files.All(RawProject.CustomFieldClass).Select(f => $"{f.Value("class")} {f.Value("name")} {f.Value("type")}")
        .Where(f => f.StartsWith("LexEntry ") || f.StartsWith("LexSense ") || f.StartsWith("LexExampleSentence "))];

    private static Dictionary<(Guid Object, string Field, string Ws), string> FlexTexts(RawProject files)
    {
        var texts = new Dictionary<(Guid, string, string), string>();
        foreach (var obj in files.Objects.Values.Where(o => o.Class is "LexEntry" or "LexSense" or "LexExampleSentence"))
        foreach (var (part, value) in obj.Parts.Where(p => p.Key.Property.StartsWith(PropertyPart.CustomFieldPrefix)))
        {
            var name = part.Property[PropertyPart.CustomFieldPrefix.Length..];
            // A single text that liblcm hasn't rewritten yet
            var text = value.Element("Str") ?? value;
            var ws = part.WritingSystem ?? text.Elements("Run").FirstOrDefault()?.Attribute("ws")?.Value;
            if (ws is not null && text.Value.Length > 0) texts.Add((obj.Guid, name, ws), text.Value);
        }
        return texts;
    }

    private static async Task<Dictionary<(Guid Object, string Field, string Ws), string>> LiteTexts(FwLiteUser user)
    {
        var names = await user.Api.GetCustomFieldDefinitions().ToDictionaryAsync(f => f.Id, f => f.Name);
        return (await user.Entries())
            .SelectMany(e => new (Guid Id, IHasCustomFields Object)[] { (e.Id, e) }
                .Concat(e.Senses.Select(s => (s.Id, Object: (IHasCustomFields)s)))
                .Concat(e.Senses.SelectMany(s => s.ExampleSentences).Select(s => (s.Id, Object: (IHasCustomFields)s))))
            .SelectMany(o => o.Item2.CustomFields!.Texts.SelectMany(f => f.Value.Select(t => (Key: (o.Item1, names[f.Key], t.Key.Code), Text: t.Value.GetPlainText()))))
            .ToDictionary(t => t.Key, t => t.Text);
    }

    public async ValueTask DisposeAsync() => await Simulation.DisposeAsync();
}
