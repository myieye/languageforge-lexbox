using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>FLEx has one class for the forms of stems and another for those of affixes. FwLite shows both as the same field.</summary>
public class LexemeFormTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string Vernacular = "qaa-x-alpha";
    private const string Affix = "infix (qaa-x-alpha)";

    [Fact]
    public Task Affix_EditedInFwLite() => Check(SyncedProject.FilledIn, files =>
    {
        var entry = files.Entry(Affix);
        var form = files.Owned(entry, "LexemeForm")[0].Id;
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.LexemeForm[Vernacular] = "edited"),
            Edited = new(entry.Id, $"Entry.LexemeForm[{Vernacular}]", "edited"),
            Expected = [new(form, $"MoAffixAllomorph.Form[{Vernacular}]", "edited")],
            ControlInFlex = flex => flex.Set(flex.Get<IMoForm>(form), "Form", (Vernacular, "edited")),
        };
    });

    [Fact]
    public Task Affix_EditedInFlex() => Check(SyncedProject.FilledIn, files =>
    {
        var entry = files.Entry(Affix);
        var form = files.Owned(entry, "LexemeForm")[0].Id;
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<IMoForm>(form), "Form", (Vernacular, "edited")),
            Edited = new(form, $"MoAffixAllomorph.Form[{Vernacular}]", "edited"),
            Expected = [new(entry.Id, $"Entry.LexemeForm[{Vernacular}]", "edited")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 1 },
        };
    });

    [Fact]
    public Task MorphTypeOfAnAffix_EditedInFlex() => Check(SyncedProject.FilledIn, files =>
    {
        var entry = files.Entry(Affix);
        var form = files.Owned(entry, "LexemeForm")[0].Id;
        return new()
        {
            InFlex = flex => flex.Get<IMoForm>(form).MorphTypeRA = flex.Get<IMoMorphType>($"{MoMorphTypeTags.kguidMorphPrefix}"),
            Edited = new(form, "MoAffixAllomorph.MorphType", $"{MoMorphTypeTags.kguidMorphPrefix}"),
            Expected = [new(entry.Id, "Entry.MorphType", nameof(MorphTypeKind.Prefix))],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 1 },
        };
    });

    /// <summary>FLEx replaces the form with one of the other class.</summary>
    [Fact]
    public Task Stem_BecomesAnAffixInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations").Id;
        return new()
        {
            InFlex = flex =>
            {
                var (stem, affix) = (flex.Get<ILexEntry>(entry), flex.Cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create());
                stem.ReplaceMoForm(stem.LexemeFormOA, affix);
                affix.MorphTypeRA = flex.Get<IMoMorphType>($"{MoMorphTypeTags.kguidMorphPrefix}");
            },
            Edited = new(entry, "LexEntry.LexemeForm", "new MoAffixAllomorph"),
            Expected = [new(entry, "Entry.MorphType", nameof(MorphTypeKind.Prefix))],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 1 },
        };
    });

    [Fact]
    public Task AffixEntry_DeletedInFwLite() => Check(SyncedProject.FilledIn, files =>
    {
        var entry = files.Entry(Affix);
        return new()
        {
            InFwLite = api => api.DeleteEntry(entry.Guid),
            Edited = new(entry.Id, "Entry.(deleted)", ""),
            Expected = [.. files.WithOwned(entry).Select(o => new ObjectChange(o.Id, $"{o.Class}.(deleted)", o.OwnerId ?? ""))],
            // Rules and texts refer to its form too
            ControlInFlex = flex => flex.Get<ILexEntry>(entry.Id).Delete(),
        };
    });

    [Fact]
    public Task AffixEntry_DeletedInFlex() => Check(SyncedProject.FilledIn, files =>
    {
        var entry = files.Entry(Affix);
        var form = files.Owned(entry, "LexemeForm")[0].Id;
        return new()
        {
            InFlex = flex => flex.Get<ILexEntry>(entry.Id).Delete(),
            Edited = new(form, "MoAffixAllomorph.(deleted)", entry.Id),
            Expected = [new(entry.Id, "Entry.(deleted)", ""), .. files.Senses(entry).Select(s => new ObjectChange(s.Id, "Sense.(deleted)", entry.Id))],
            StoredChanges = new Dictionary<string, int> { ["delete:Entry"] = 1 },
        };
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Stem_MergedIntoAnEntryWithoutAFormInFlex(bool repeatsMerges) => Check(SyncedProject.Untidy, files => MergedIntoAnEntryWithoutAForm(files, "translations", repeatsMerges), repeatsMerges: repeatsMerges);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Affix_MergedIntoAnEntryWithoutAFormInFlex(bool repeatsMerges) => Check(SyncedProject.FilledIn, files => MergedIntoAnEntryWithoutAForm(files, Affix, repeatsMerges), repeatsMerges: repeatsMerges);

    /// <summary>The only case in which a lexeme form gets another entry and stays a lexeme form.</summary>
    private static Scenario MergedIntoAnEntryWithoutAForm(RawProject files, string lexemeForm, bool repeatsMerges)
    {
        var merged = files.Entry(lexemeForm);
        var form = files.Owned(merged, "LexemeForm")[0];
        var kind = form.Class == "MoStemAllomorph" ? MorphTypeKind.Stem : MorphTypeKind.Infix;
        var into = Guid.NewGuid();
        var senses = files.Senses(merged);
        return new()
        {
            FirstInFlex = flex => flex.Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(into, flex.Cache.LangProject.LexDbOA),
            InFlex = flex => flex.Get<ILexEntry>($"{into}").MergeObject(flex.Get<ILexEntry>(merged.Id), true),
            Edited = new(form.Id, $"{form.Class}.(owner)", $"{into}"),
            Expected =
            [
                .. files.Vernacular.Where(ws => form.Text("Form", ws) != "").Select(ws => new ObjectChange($"{into}", $"Entry.LexemeForm[{ws}]", form.Text("Form", ws))),
                new($"{into}", "Entry.MorphType", $"{kind}"),
                new($"{into}", "Entry.Senses", string.Join(' ', senses.Select(s => s.Id))),
                new(merged.Id, "Entry.(deleted)", ""),
                .. senses.Select(s => new ObjectChange(s.Id, "Sense.(owner)", $"{into}")),
            ],
            StoredChanges = repeatsMerges
                ? new Dictionary<string, int> { ["jsonPatch:Entry"] = 1, ["Merge:Entry"] = 1 }
                : new Dictionary<string, int> { ["jsonPatch:Entry"] = 1, ["MoveSenseToEntryChange"] = senses.Count(), ["delete:Entry"] = 1 },
        };
    }
}
