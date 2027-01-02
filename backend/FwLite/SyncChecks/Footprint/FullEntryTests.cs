using System.Runtime.CompilerServices;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>
/// The same kind of edit in every text or list that FwLite has, in a <see cref="FullEntry"/>.
/// The other tests edit one property each. These notice when one of all the others isn't synced.
/// </summary>
public class FullEntryInFwLiteTests(ITestOutputHelper output) : FootprintTests(output)
{
    [Fact]
    public Task Created() => Check(SyncedProject.Untidy, files =>
    {
        var full = new FullEntry(files);
        return new()
        {
            FirstInFlex = PictureTests.AddMissingFile,
            InFwLite = async api => await api.CreateAndCheckEntry(await full.Create(api)),
            Edited = null,
            Expected = null,
        };
    });

    [Fact]
    public Task EveryText_Edited() => Edit((full, entry) => full.EditTexts(entry));

    [Fact]
    public Task EveryText_Cleared() => Edit((full, entry) => full.ClearTexts(entry));

    [Fact]
    public Task EveryText_Formatted() => Edit((_, entry) => FullEntry.FormatTexts(entry));

    [Fact]
    public Task EveryList_Reordered() => Edit((_, entry) =>
    {
        entry.Senses = [.. FullEntry.Reorder(entry.Senses)];
        entry.Components = [.. FullEntry.Reorder(entry.Components)];
        var sense = entry.Senses.Single(s => s.Pictures.Count > 1);
        sense.ExampleSentences = [.. FullEntry.Reorder(sense.ExampleSentences)];
        sense.Pictures = [.. FullEntry.Reorder(sense.Pictures)];
    });

    [Fact]
    public Task EveryList_ItemRemoved() => Edit((_, entry) =>
    {
        entry.Senses.RemoveAt(1);
        entry.Components.RemoveAt(1);
        entry.ComplexFormTypes.RemoveAt(0);
        entry.PublishIn.RemoveAt(1);
        entry.VariantOf.RemoveAt(0);
        entry.VariantOf[0].Types.RemoveAt(0);
        entry.Variants.RemoveAt(0);
        var sense = entry.Senses[0];
        sense.ExampleSentences.RemoveAt(1);
        sense.ExampleSentences[0].Translations.RemoveAt(0);
        sense.Pictures.RemoveAt(1);
        sense.SemanticDomains.RemoveAt(0);
    });

    /// <summary>An edit of what was moved has to come along, and so do the things below it.</summary>
    [Fact]
    public Task Sense_MovedAndEdited() => Check(SyncedProject.Untidy, files =>
    {
        var full = new FullEntry(files);
        var target = files.Entry("translations");
        return FullEntryInFlexTests.AfterCreating(full) with
        {
            // so that no other sense has the same grammatical info
            FirstInFwLite = async api =>
            {
                var entry = await full.Create(api);
                (entry.Senses[0].PartOfSpeech, entry.Senses[0].PartOfSpeechId) = (null, null);
                await api.CreateAndCheckEntry(entry);
            },
            InFwLite = async api =>
            {
                var sense = (await api.GetEntry(full.Id))!.Senses[0].Id;
                await api.MoveSense(target.Guid, sense, new BetweenPosition(null, files.Senses(target)[0].Guid), MoveKind.Reparent);
                await api.EditEntry(target, e =>
                {
                    e.Senses[0].Gloss["en"] = "edited";
                    e.Senses[0].ExampleSentences[1].Reference = new RichString("edited", "en");
                });
            },
            // As in FLEx, it gets grammatical info in the new entry, and what nobody uses any more goes
            ExpectedUnseen = before =>
            {
                var entry = before.Objects[$"{full.Id}"];
                var info = before.Reference(before.Senses(entry)[0], "MorphoSyntaxAnalysis")!.Id;
                return
                [
                    new(before.Senses(entry)[0].Id, "LexSense.MorphoSyntaxAnalysis", "new MoStemMsa"),
                    new(target.Id, "LexEntry.MorphoSyntaxAnalyses", string.Join(' ', target.References("MorphoSyntaxAnalyses").Append("new MoStemMsa"))),
                    new(info, "MoStemMsa.(deleted)", $"{full.Id}"),
                    new($"{full.Id}", "LexEntry.MorphoSyntaxAnalyses", string.Join(' ', entry.References("MorphoSyntaxAnalyses").Where(i => i != info))),
                ];
            },
        };
    });

    private Task Edit(Action<FullEntry, Entry> edit, [CallerMemberName] string name = "") => Check(SyncedProject.Untidy, files =>
    {
        var full = new FullEntry(files);
        return FullEntryInFlexTests.AfterCreating(full) with { InFwLite = api => api.EditEntry(full.Id, e => edit(full, e)) };
    }, name);
}

/// <summary>The same as <see cref="FullEntryInFwLiteTests"/>, the other way round.</summary>
public class FullEntryInFlexTests(ITestOutputHelper output) : FootprintTests(output)
{
    [Fact]
    public Task EveryText_Edited() => Edit((full, flex, _) => full.EditTexts(flex));

    [Fact]
    public Task EveryText_Cleared() => Edit((full, flex, _) => full.ClearTexts(flex));

    [Fact]
    public Task EveryText_Formatted() => Edit((full, flex, _) => full.FormatTexts(flex));

    [Fact]
    public Task EveryList_Reordered() => Edit((_, flex, entry) =>
    {
        Reorder(entry.SensesOS);
        Reorder(entry.SensesOS.Single(s => s.PicturesOS.Count > 1).ExamplesOS);
        Reorder(entry.SensesOS.Single(s => s.PicturesOS.Count > 1).PicturesOS);
        var reference = entry.ComplexFormEntryRefs.Single();
        flex.SetReferences(reference, LexEntryRefTags.kflidComponentLexemes, FullEntry.Reorder(reference.ComponentLexemesRS));

        static void Reorder<T>(ILcmOwningSequence<T> items) where T : class, ICmObject
        {
            foreach (var (i, item) in FullEntry.Reorder(items).Index()) items.Insert(i, item);
        }
    });

    [Fact]
    public Task EveryList_ItemRemoved() => Edit((_, _, entry) =>
    {
        entry.SensesOS[1].Delete();
        var reference = entry.ComplexFormEntryRefs.Single();
        reference.ComponentLexemesRS.RemoveAt(1);
        reference.ComplexEntryTypesRS.RemoveAt(0);
        var variantReferences = entry.VariantEntryRefs.ToArray();
        variantReferences[0].Delete();
        variantReferences[1].VariantEntryTypesRS.RemoveAt(0);
        entry.VariantFormEntryBackRefs.First().Delete();
        entry.DoNotPublishInRC.Add(entry.PublishIn.Last());
        var sense = entry.SensesOS[0];
        sense.ExamplesOS[1].Delete();
        sense.ExamplesOS[0].TranslationsOC.First().Delete();
        sense.PicturesOS[1].Delete();
        sense.SemanticDomainsRC.Remove(sense.SemanticDomainsRC.First());
    });

    [Fact]
    public Task EveryList_ItemAdded() => Edit((_, flex, entry) =>
    {
        entry.SensesOS.Insert(1, flex.Create<ILexSense>(entry, "Senses"));
        flex.Set(entry.SensesOS[1], "Gloss", ("en", "added"));
        var reference = entry.ComplexFormEntryRefs.Single();
        reference.ComplexEntryTypesRS.Add(flex.Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS.OfType<ILexEntryType>().Except(reference.ComplexEntryTypesRS).First());
        var sense = entry.SensesOS[0];
        sense.ExamplesOS.Insert(1, flex.Create<ILexExampleSentence>(sense, "Examples"));
        flex.Set(sense.ExamplesOS[1], "Example", ("qaa-x-alpha", "added"));
        // They have no order in FLEx, so a second one could come before or after the first
        foreach (var old in sense.ExamplesOS[0].TranslationsOC.ToArray()) old.Delete();
        var translation = flex.Create<ICmTranslation>(sense.ExamplesOS[0], "Translations");
        flex.Set(translation, "Translation", ("en", "added"));
        var picture = flex.Create<ICmPicture>(sense, "Pictures");
        picture.PictureFileRA = sense.PicturesOS[0].PictureFileRA;
        sense.PicturesOS.Insert(1, picture);
        sense.SemanticDomainsRC.Add(flex.Cache.LangProject.SemanticDomainListOA.PossibilitiesOS.OfType<ICmSemanticDomain>().Except(sense.SemanticDomainsRC).MaxBy(d => $"{d.Guid}", StringComparer.Ordinal));
    });

    /// <summary>Merging in FLEx moves an object and changes texts at the same time.</summary>
    [Fact]
    public Task EverythingMovedAndEdited() => Edit((full, flex, entry) =>
    {
        full.EditTexts(flex);
        var (sense, target) = (entry.SensesOS[0], entry.SensesOS[1]);
        target.ExamplesOS.Insert(0, sense.ExamplesOS[1]);
        target.PicturesOS.Insert(0, sense.PicturesOS[1]);
        flex.Get<ILexEntry>(entry.ComplexFormEntryRefs.Single().ComponentLexemesRS[0].Guid.ToString()).SensesOS.Insert(0, entry.SensesOS[2]);
    });

    private Task Edit(Action<FullEntry, ProjectEditor, ILexEntry> edit, [CallerMemberName] string name = "") => Check(SyncedProject.Untidy, files =>
    {
        var full = new FullEntry(files);
        return AfterCreating(full) with { InFlex = flex => edit(full, flex, flex.Get<ILexEntry>($"{full.Id}")) };
    }, name);

    internal static Scenario AfterCreating(FullEntry full) => new()
    {
        FirstInFlex = PictureTests.AddMissingFile,
        FirstInFwLite = async api => await api.CreateAndCheckEntry(await full.Create(api)),
        Edited = null,
        Expected = null,
    };
}
