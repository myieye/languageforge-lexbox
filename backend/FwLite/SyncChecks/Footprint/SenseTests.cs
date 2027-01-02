using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

public class SenseTests(ITestOutputHelper output) : FootprintTests(output)
{
    [Fact]
    public Task Gloss_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.PlainEntries()[0];
        var sense = files.Senses(entry)[0].Id;
        var ws = files.Analysis[0];
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Senses[0].Gloss[ws] = "edited"),
            Edited = new(sense, $"Sense.Gloss[{ws}]", "edited"),
            Expected = [new(sense, $"LexSense.Gloss[{ws}]", "edited")],
        };
    });

    [Fact]
    public Task Gloss_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var sense = files.Senses(files.PlainEntries()[0])[0].Id;
        var ws = files.Analysis[0];
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<ILexSense>(sense), "Gloss", (ws, "edited")),
            Edited = new(sense, $"LexSense.Gloss[{ws}]", "edited"),
            Expected = [new(sense, $"Sense.Gloss[{ws}]", "edited")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Sense"] = 1 },
        };
    });

    [Fact]
    public Task Gloss_EditedOnBothSidesInDifferentWritingSystems() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("both lists");
        var sense = files.Senses(entry)[0].Id;
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Senses[0].Gloss["en"] = "edited in FwLite"),
            InFlex = flex =>
            {
                flex.Set(flex.Get<ILexSense>(sense), "Gloss", ("fr", "edited in FLEx"));
                flex.Set(flex.Get<ILexSense>(sense), "Definition", ("en", "edited in FLEx"));
            },
            Edited = new(sense, "Sense.Gloss[en]", "edited in FwLite"),
            Expected = [new(sense, "LexSense.Gloss[en]", "edited in FwLite")],
            ExpectedInFwLite = [new(sense, "Sense.Gloss[fr]", "edited in FLEx"), new(sense, "Sense.Definition[en]", "edited in FLEx")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Sense"] = 1 },
        };
    });

    // People type composed text. FLEx keeps it decomposed in memory and composed in the file.
    [Fact]
    public Task AccentedGloss_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations");
        var sense = files.Senses(entry)[0].Id;
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Senses[0].Gloss["en"] = "caf\u00e9"),
            Edited = new(sense, "Sense.Gloss[en]", "cafe\u0301"),
            Expected = [new(sense, "LexSense.Gloss[en]", "caf\u00e9")],
        };
    });

    [Fact]
    public Task Gloss_ClearedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("both lists");
        var sense = files.Senses(entry)[0].Id;
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Senses[0].Gloss.Values.Remove("fr")),
            Edited = new(sense, "Sense.Gloss[fr]", ""),
            Expected = [new(sense, "LexSense.Gloss[fr]", "")],
        };
    });

    [Fact]
    public Task TextInAWritingSystemThatEndsInADigit_ClearedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        const string ws = "es-419";
        var sense = files.Senses(files.Entry($"text in {ws}"))[0].Id;
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<ILexSense>(sense), "Gloss", (ws, "")),
            Edited = new(sense, $"LexSense.Gloss[{ws}]", ""),
            Expected = [new(sense, $"Sense.Gloss[{ws}]", "")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Sense"] = 1 },
        };
    });

    [Fact]
    public Task StyledNote_ExtendedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("styled");
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Note["en"] = new([.. e.Note["en"].Spans, new() { Text = " added", Ws = "en" }])),
            Edited = new(entry.Id, "Entry.Note[en]", "plain <namedStyle=Strong>strong<bold=On> bold<italic=Invert> italic added"),
            Expected = [new(entry.Id, "LexEntry.Comment[en]", "plain <namedStyle=Strong>strong<bold=on> bold<italic=invert> italic added")],
        };
    });

    [Fact]
    public Task SemanticDomain_AddedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var sense = files.Senses(files.Entry("translations"))[0];
        var domain = files.All("CmSemanticDomain").First();
        return new()
        {
            InFwLite = async api => await api.AddSemanticDomainToSense(sense.Guid, (await api.GetSemanticDomain(domain.Guid))!),
            Edited = new(sense.Id, "Sense.SemanticDomains", domain.Id),
            Expected = [new(sense.Id, "LexSense.SemanticDomains", domain.Id)],
        };
    });

    [Fact]
    public Task SemanticDomain_RemovedInFlex() => Check(SyncedProject.FilledIn, files =>
    {
        var sense = files.All("LexSense").First(s => s.Has("SemanticDomains"));
        var domains = sense.References("SemanticDomains");
        var rest = string.Join(' ', domains[1..]);
        return new()
        {
            InFlex = flex => flex.Get<ILexSense>(sense.Id).SemanticDomainsRC.Remove(flex.Get<ICmSemanticDomain>(domains[0])),
            Edited = new(sense.Id, "LexSense.SemanticDomains", rest),
            Expected = [new(sense.Id, "Sense.SemanticDomains", rest)],
            StoredChanges = new Dictionary<string, int> { ["RemoveSemanticDomainChange"] = 1 },
        };
    });

    [Fact]
    public Task Sense_CreatedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations");
        var id = Guid.NewGuid();
        return new()
        {
            ChosenIds = [id],
            InFwLite = api => api.EditEntry(entry, e => e.Senses.Add(new Sense { Id = id, Gloss = { ["en"] = "added" } })),
            Edited = new(id.ToString(), "Sense.(created)", entry.Id),
            Expected =
            [
                new(entry.Id, "LexEntry.Senses", $"{files.Senses(entry)[0].Id} {id}"),
                new(id.ToString(), "LexSense.(created)", entry.Id),
                new(id.ToString(), "LexSense.Gloss[en]", "added"),
                new("new MoStemMsa", "MoStemMsa.(created)", entry.Id),
                new(entry.Id, "LexEntry.MorphoSyntaxAnalyses", $"{string.Join(' ', entry.References("MorphoSyntaxAnalyses"))} new MoStemMsa".Trim()),
                new(id.ToString(), "LexSense.MorphoSyntaxAnalysis", "new MoStemMsa"),
            ],
        };
    });

    [Fact]
    public Task Senses_ReorderedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("grammatical info with gaps");
        var (first, second) = files.Senses(entry) switch { [var a, var b] => (a.Id, b.Id), _ => throw new InvalidOperationException() };
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Senses.Reverse()),
            Edited = new(entry.Id, "Entry.Senses", $"{second} {first}"),
            Expected = [new(entry.Id, "LexEntry.Senses", $"{second} {first}")],
        };
    });

    [Fact]
    public Task Sense_MovedToAnotherEntryInFwLite() => Check(SyncedProject.Sena3, files =>
    {
        var (from, to, moved) = SenseToMove(files);
        return new()
        {
            InFwLite = api => api.MoveSense(to.Guid, moved.Guid, new(files.Senses(to)[^1].Guid, null), MoveKind.Reparent),
            Edited = new(moved.Id, "Sense.(owner)", to.Id),
            Expected = SenseListsAfterMove(files, from, to, moved, "LexSense.(owner)", "LexEntry.Senses"),
            // The sense's grammatical info and form belong to its old entry, so liblcm copies them to the new one. It does so only on an insert.
            ControlInFlex = flex => flex.Get<ILexEntry>(to.Id).SensesOS.Insert(files.Senses(to).Length, flex.Get<ILexSense>(moved.Id)),
        };
    });

    [Fact]
    public Task Sense_MovedToAnotherEntryInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var (from, to, moved) = SenseToMove(files);
        return new()
        {
            InFlex = flex => flex.Get<ILexEntry>(to.Id).SensesOS.Add(flex.Get<ILexSense>(moved.Id)),
            Edited = new(moved.Id, "LexSense.(owner)", to.Id),
            Expected = SenseListsAfterMove(files, from, to, moved, "Sense.(owner)", "Entry.Senses"),
            StoredChanges = new Dictionary<string, int> { ["MoveSenseToEntryChange"] = 1 },
        };
    });

    private static (RawObject From, RawObject To, RawObject Moved) SenseToMove(RawProject files)
    {
        var from = files.PlainEntries().First(e => files.Senses(e).Length == 2);
        return (from, files.PlainEntries().First(e => e.Id != from.Id), files.Senses(from)[1]);
    }

    private static ObjectChange[] SenseListsAfterMove(RawProject files, RawObject from, RawObject to, RawObject moved, string owner, string list) =>
    [
        new(moved.Id, owner, to.Id),
        new(from.Id, list, files.Senses(from)[0].Id),
        new(to.Id, list, string.Join(' ', files.Senses(to).Append(moved).Select(s => s.Id))),
    ];
}
