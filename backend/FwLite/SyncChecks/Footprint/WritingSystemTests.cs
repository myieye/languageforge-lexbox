using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.DomainServices;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

public class WritingSystemTests(ITestOutputHelper output) : FootprintTests(output)
{
    /// <summary>Sync leaves the font of a new writing system to FLEx on purpose</summary>
    private const string FontFromFlex = "Charis SIL";

    /// <summary>Moving the last one needs three or more: with two, sync puts it where it already is.</summary>
    [Fact]
    public Task Order_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        files.Vernacular.Length.Should().BeGreaterThanOrEqualTo(3);
        string[] order = [files.Vernacular[0], files.Vernacular[^1], .. files.Vernacular[1..^1]];
        return new()
        {
            InFlex = flex =>
            {
                var current = flex.Cache.LangProject.CurrentVernacularWritingSystems;
                var last = current.Last();
                current.Remove(last);
                current.Insert(1, last);
            },
            Edited = new(files.LangProject.Id, "LangProject.CurVernWss", string.Join(' ', order)),
            Expected = [new("Vernacular", "WritingSystems.Vernacular", string.Join(' ', order))],
            StoredChanges = new Dictionary<string, int> { ["SetOrderChange:WritingSystem"] = 1 },
        };
    });

    [Fact]
    public Task WritingSystemInBothLists_EditedInFwLite() => Check(SyncedProject.Untidy, _ => new()
    {
        InFwLite = api => api.UpdateWritingSystem(UntidyProject.InBothLists, WritingSystemType.Vernacular,
            new UpdateObjectInput<WritingSystem>().Set(ws => ws.Abbreviation, "edited")),
        Edited = new($"Vernacular {UntidyProject.InBothLists}", "WritingSystem.Abbreviation", "edited"),
        Expected = [new($"SharedSettings/LexiconSettings.plsx {UntidyProject.InBothLists}", "(shared settings).Abbreviation", "<Values><Abbreviation>edited</Abbreviation></Values>")],
        ExpectedInFwLite = [new($"Analysis {UntidyProject.InBothLists}", "WritingSystem.Abbreviation", "edited")],
        StoredChanges = new Dictionary<string, int> { ["jsonPatch:WritingSystem"] = 1 },
    });

    internal static string OnlyFont(string name) =>
        $"<Values><external-resources xmlns=\"urn://www.sil.org/ldml/0.1\"><font name=\"{name}\" types=\"default\" /></external-resources></Values>";

    /// <summary>The file of this writing system has the new font as its default, and no other file changes.</summary>
    [Fact]
    public Task Font_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var ws = files.Vernacular[0];
        return new()
        {
            InFwLite = api => api.UpdateWritingSystem(ws, WritingSystemType.Vernacular, new UpdateObjectInput<WritingSystem>().Set(w => w.Font, "Arial")),
            Edited = new($"Vernacular {ws}", "WritingSystem.Font", "Arial"),
            Expected = [new($"WritingSystemStore/{ws}.ldml", "(writing system file).special/external-resources", OnlyFont("Arial"))],
        };
    });

    /// <summary>Is the only one of these in which the retry creates something that is already there.</summary>
    [Fact]
    public Task Abbreviation_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var ws = files.Vernacular[1];
        return new()
        {
            InFlex = flex => WritingSystem(flex, ws).Abbreviation = "edited",
            Edited = new($"SharedSettings/LexiconSettings.plsx {ws}", "(shared settings).Abbreviation", "<Values><Abbreviation>edited</Abbreviation></Values>"),
            Expected = [new($"Vernacular {ws}", "WritingSystem.Abbreviation", "edited")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:WritingSystem"] = 1 },
        };
    });

    [Fact]
    public Task WritingSystem_AddedInFlex() => Check(SyncedProject.Untidy, files => new()
    {
        InFlex = flex =>
        {
            flex.Cache.ServiceLocator.WritingSystemManager.GetOrSet("pt", out var added);
            flex.Cache.LangProject.AddToCurrentAnalysisWritingSystems(added);
        },
        Edited = new(files.LangProject.Id, "LangProject.CurAnalysisWss", $"{string.Join(' ', files.Analysis)} pt"),
        Expected = null,
    });

    /// <summary>It goes between two others, not to the end.</summary>
    [Fact]
    public Task WritingSystem_AddedInTheMiddleInFlex() => Check(SyncedProject.Untidy, files =>
    {
        string[] order = [files.Analysis[0], "pt", .. files.Analysis[1..]];
        return new()
        {
            InFlex = flex =>
            {
                flex.Cache.ServiceLocator.WritingSystemManager.GetOrSet("pt", out var added);
                flex.Cache.LangProject.AddToCurrentAnalysisWritingSystems(added);
                var current = flex.Cache.LangProject.CurrentAnalysisWritingSystems;
                current.Remove(added);
                current.Insert(1, added);
            },
            Edited = new(files.LangProject.Id, "LangProject.CurAnalysisWss", string.Join(' ', order)),
            Expected = null,
        };
    });

    [Theory]
    [InlineData(WritingSystemType.Vernacular)]
    [InlineData(WritingSystemType.Analysis)]
    public Task WritingSystem_CreatedInFwLite(WritingSystemType type) => Check(SyncedProject.Untidy, files =>
    {
        var isVernacular = type == WritingSystemType.Vernacular;
        var current = string.Join(' ', (isVernacular ? files.Vernacular : files.Analysis).Append("pt"));
        // FLEx sorts the list of all of them
        var all = files.LangProject.Value(isVernacular ? "VernWss" : "AnalysisWss").Split(' ').Append("pt").Order(StringComparer.Ordinal);
        return new()
        {
            InFwLite = api => api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "pt", Type = type, Name = "Portuguese", Abbreviation = "Ptg", Font = "Arial" }),
            Edited = new($"{type}", $"WritingSystems.{type}", current),
            Expected =
            [
                new(files.LangProject.Id, isVernacular ? "LangProject.CurVernWss" : "LangProject.CurAnalysisWss", current),
                new(files.LangProject.Id, isVernacular ? "LangProject.VernWss" : "LangProject.AnalysisWss", string.Join(' ', all)),
                new("SharedSettings/LexiconSettings.plsx pt", "(shared settings).Abbreviation", "<Values><Abbreviation>Ptg</Abbreviation></Values>"),
            ],
            ExpectedInFwLite = [new($"{type} pt", "WritingSystem.Font", FontFromFlex)],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:WritingSystem"] = 1 },
        };
    }, $"WritingSystem_CreatedInFwLite({type})");

    [Fact]
    public Task PrivateWritingSystem_AddedInFwLite() => Check(SyncedProject.Untidy, files => new()
    {
        InFwLite = api => api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "qaa-x-new", Name = "New", Abbreviation = "New", Font = "Arial", Type = WritingSystemType.Vernacular }),
        Edited = null,
        Expected =
        [
            new(files.LangProject.Id, "LangProject.CurVernWss", $"{string.Join(' ', files.Vernacular)} qaa-x-new"),
            new(files.LangProject.Id, "LangProject.VernWss", string.Join(' ', files.LangProject.Value("VernWss").Split(' ').Append("qaa-x-new").Order(StringComparer.Ordinal))),
            new("new (writing system file)", "(writing system file).(created)", ""),
            new("new (shared settings)", "(shared settings).(created)", ""),
        ],
        ExpectedInFwLite = [new("Vernacular qaa-x-new", "WritingSystem.Font", FontFromFlex)],
        StoredChanges = new Dictionary<string, int> { ["jsonPatch:WritingSystem"] = 1 },
    });

    [Fact]
    public Task WritingSystem_HiddenInFlex() => Check(SyncedProject.Untidy, files => new()
    {
        InFlex = Hide(files.Vernacular[1]),
        Edited = new(files.LangProject.Id, "LangProject.CurVernWss", string.Join(' ', files.Vernacular.Where((_, i) => i != 1))),
    });

    [Fact]
    public Task WritingSystem_ShownAgainInFlex() => Check(SyncedProject.Untidy, files => new()
    {
        FirstInFlex = Hide(files.Vernacular[1]),
        InFlex = flex => flex.Cache.LangProject.CurrentVernacularWritingSystems.Insert(1, flex.Cache.ServiceLocator.WritingSystemManager.Get(files.Vernacular[1])),
        Edited = new(files.LangProject.Id, "LangProject.CurVernWss", string.Join(' ', files.Vernacular)),
    });

    [Fact]
    public Task DefaultWritingSystem_HiddenInFlex() => Check(SyncedProject.Untidy, files => new()
    {
        InFlex = Hide(files.Vernacular[0]),
        Edited = new(files.LangProject.Id, "LangProject.CurVernWss", string.Join(' ', files.Vernacular[1..])),
    });

    [Fact]
    public Task DefaultWritingSystem_MovedToTheEndInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var order = string.Join(' ', [.. files.Vernacular[1..], files.Vernacular[0]]);
        return new()
        {
            InFlex = flex =>
            {
                var current = flex.Cache.LangProject.CurrentVernacularWritingSystems;
                var first = current.First();
                current.Remove(first);
                current.Add(first);
            },
            Edited = new(files.LangProject.Id, "LangProject.CurVernWss", order),
            Expected = [new("Vernacular", "WritingSystems.Vernacular", order)],
            StoredChanges = new Dictionary<string, int> { ["SetOrderChange:WritingSystem"] = 1 },
        };
    });

    [Fact]
    public Task WritingSystem_DeletedInFlex() => Check(SyncedProject.Untidy, files => new()
    {
        InFlex = Delete(files.Vernacular[1]),
        Edited = new(files.LangProject.Id, "LangProject.CurVernWss", string.Join(' ', files.Vernacular.Where((_, i) => i != 1))),
        Expected = TextDeletedWithTheWritingSystem(files),
        StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 2 },
    });

    [Fact]
    public Task WritingSystem_DeletedInFlexWhileTextInItIsEditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var ws = files.Vernacular[1];
        var entry = files.Entry("translations");
        return new()
        {
            InFlex = Delete(ws),
            InFwLite = api => api.EditEntry(entry, e => e.LexemeForm[ws] = "edited"),
            Edited = new(entry.Id, $"Entry.LexemeForm[{ws}]", "edited"),
            ExpectedInFwLite = TextDeletedWithTheWritingSystem(files),
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 2 },
        };
    });

    private static ObjectChange[] TextDeletedWithTheWritingSystem(RawProject files)
    {
        var (ws, entry) = (files.Vernacular[1], files.Entry("right to left"));
        return
        [
            new(entry.Id, $"Entry.LexemeForm[{ws}]", ""),
            new(entry.Id, $"Entry.CitationForm[{ws}]", ""),
            // A part of this text was in the deleted writing system
            new(files.Entry("mixed languages").Id, "Entry.Note[en]", "English <ws=qaa-x-alpha>vernacular<ws=fr> franc\u0327ais"),
        ];
    }

    private static Action<ProjectEditor> Hide(string tag) => flex =>
        flex.Cache.LangProject.CurrentVernacularWritingSystems.Remove(WritingSystem(flex, tag));

    private static Action<ProjectEditor> Delete(string tag) => flex =>
        WritingSystemServices.DeleteWritingSystem(flex.Cache, WritingSystem(flex, tag));

    private static CoreWritingSystemDefinition WritingSystem(ProjectEditor flex, string tag) => flex.Cache.ServiceLocator.WritingSystemManager.Get(tag);
}
