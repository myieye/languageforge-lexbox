using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>
/// Edits in FwLite beside data that FwLite doesn't show, or shows as something simpler.
/// liblcm writes a changed object again in full, so these need to know what it changes by itself.
/// </summary>
public class HiddenNeighbourTests(ITestOutputHelper output) : FootprintTests(output)
{
    [Fact]
    public Task CustomFieldBesideAGloss() => Check(SyncedProject.Sena3, files =>
        GlossEdit(files, files.All("LexSense").First(s => s.HasCustomFields && files.Objects[s.OwnerId!].Class == "LexEntry")));

    [Fact]
    public Task SubsensesBesideAGloss() => Check(SyncedProject.Sena3, files =>
        GlossEdit(files, files.All("LexSense").First(s => s.References("Senses").Length > 0)));

    [Fact]
    public Task GlossOfASubsense() => Check(SyncedProject.Sena3, files =>
        GlossEdit(files, files.All("LexSense").First(s => files.Objects[s.OwnerId!].Class == "LexSense")));

    /// <summary>FwLite shows senses and subsenses in one list. A new one after the last subsense goes to the top level.</summary>
    [Fact]
    public Task SenseCreatedAfterSubsenses() => Check(SyncedProject.Sena3, files =>
    {
        var parent = files.All("LexSense").First(s => s.References("Senses").Length > 0 && files.Senses(files.Objects[s.OwnerId!])[^1] == s);
        var entry = files.Objects[parent.OwnerId!];
        var id = Guid.NewGuid();
        var ws = files.Analysis[0];
        return new()
        {
            ChosenIds = [id],
            InFwLite = api => api.EditEntry(entry, e => e.Senses.Add(new() { Id = id, Gloss = { [ws] = "added" } })),
            Edited = new($"{id}", "Sense.(created)", entry.Id),
            Expected =
            [
                new(entry.Id, "LexEntry.Senses", $"{string.Join(' ', entry.References("Senses"))} {id}"),
                new($"{id}", "LexSense.(created)", entry.Id),
                new($"{id}", $"LexSense.Gloss[{ws}]", "added"),
                // As in FLEx, it shares the empty one that the entry already has
                new($"{id}", "LexSense.MorphoSyntaxAnalysis", files.Owned(entry, "MorphoSyntaxAnalyses").Single(m => m.Class == "MoStemMsa" && !m.Has("PartOfSpeech")).Id),
            ],
            ControlInFlex = flex => flex.Set(flex.Create<ILexSense>(flex.Get<ILexEntry>(entry.Id), "Senses"), "Gloss", (ws, "added")),
        };
    });

    [Fact]
    public Task VariantBesideACitationForm() => Check(SyncedProject.Sena3, files =>
        CitationFormEdit(files, files.Objects[files.All(RawObject.VariantClass).First().OwnerId!]));

    [Fact]
    public Task AllomorphsBesideACitationForm() => Check(SyncedProject.Sena3, files =>
        CitationFormEdit(files, files.All("LexEntry").First(e => e.References("AlternateForms").Length > 1 && e.Value("HomographNumber") == "0")));

    /// <summary>The first entry of the filled-in project has a value for every property an entry has.</summary>
    [Fact]
    public Task EveryOtherFieldBesideACitationForm() => Check(SyncedProject.FilledIn, files => CitationFormEdit(files, files.Entry("stem (qaa-x-alpha)")));

    [Fact]
    public Task EveryOtherFieldBesideAGloss() => Check(SyncedProject.FilledIn, files => GlossEdit(files, files.Senses(files.Entry("stem (qaa-x-alpha)"))[0]));

    [Fact]
    public Task TwoComplexFormReferencesBesideACitationForm() => Check(SyncedProject.FilledIn, files =>
        CitationFormEdit(files, files.Entry("complex form with two references (qaa-x-alpha)")));

    /// <summary>FwLite merges the two references into one list, but each has to keep its own components.</summary>
    [Fact]
    public Task ComponentAddedBesideTwoComplexFormReferences() => Check(SyncedProject.FilledIn, files =>
    {
        var complexForm = files.Entry("complex form with two references (qaa-x-alpha)");
        var component = files.Entry("prefix (qaa-x-alpha)");
        // Both references have the stem, which FwLite shows once and first. So the last one in FwLite is the suffix, in the second reference.
        var second = files.Owned(complexForm, "EntryRefs")[1];
        var (suffix, stem) = (files.Entry("suffix (qaa-x-alpha)").Id, files.Entry("stem (qaa-x-alpha)").Id);
        return new()
        {
            InFwLite = api => api.CreateComplexFormComponent(new() { ComplexFormEntryId = complexForm.Guid, ComponentEntryId = component.Guid }),
            Edited = new(component.Id, "Entry.ComplexForms", $"{complexForm.Id}={component.Id}"),
            Expected =
            [
                new(second.Id, "LexEntryRef.ComponentLexemes", $"{suffix} {component.Id} {stem}"),
                new(second.Id, "LexEntryRef.ShowComplexFormsIn", $"{string.Join(' ', second.References("ShowComplexFormsIn"))} {component.Id}"),
            ],
        };
    });

    [Fact]
    public Task ComponentOfOneOfTwoReferences_Removed() => Check(SyncedProject.FilledIn, files =>
    {
        var complexForm = files.Entry("complex form with two references (qaa-x-alpha)");
        var second = files.Owned(complexForm, "EntryRefs")[1];
        var component = files.Entry("suffix (qaa-x-alpha)");
        return new()
        {
            InFwLite = api => api.DeleteComplexFormComponent(new() { ComplexFormEntryId = complexForm.Guid, ComponentEntryId = component.Guid }),
            Edited = new(component.Id, "Entry.ComplexForms", ""),
            Expected = [new(second.Id, "LexEntryRef.ComponentLexemes", string.Join(' ', second.References("ComponentLexemes").Where(id => id != component.Id)))],
            ControlInFlex = flex => flex.Get<ILexEntryRef>(second.Id).ComponentLexemesRS.Remove(flex.Get<ILexEntry>(component.Id)),
        };
    });

    private static Scenario GlossEdit(RawProject files, RawObject sense)
    {
        var entry = sense;
        while (entry.Class != "LexEntry") entry = files.Objects[entry.OwnerId!];
        var ws = files.Analysis[0];
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Senses.Single(s => s.Id == sense.Guid).Gloss[ws] = "edited"),
            Edited = new(sense.Id, $"Sense.Gloss[{ws}]", "edited"),
            Expected = [new(sense.Id, $"LexSense.Gloss[{ws}]", "edited")],
            ControlInFlex = flex => flex.Set(flex.Get<ILexSense>(sense.Id), "Gloss", (ws, "edited")),
        };
    }

    private static Scenario CitationFormEdit(RawProject files, RawObject entry)
    {
        var ws = files.Vernacular[0];
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.CitationForm[ws] = "edited"),
            Edited = new(entry.Id, $"Entry.CitationForm[{ws}]", "edited"),
            Expected = [new(entry.Id, $"LexEntry.CitationForm[{ws}]", "edited")],
            ControlInFlex = flex => flex.Set(flex.Get<ILexEntry>(entry.Id), "CitationForm", (ws, "edited")),
        };
    }
}
