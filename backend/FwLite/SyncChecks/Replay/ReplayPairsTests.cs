using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Replay;

public class ReplayPairsTests
{
    private static RevisionPair Pair(string after, params string[] changes) => new("before", after, changes);

    [Fact]
    public void ChooseVaried_StartsWithTheRarestKindAndPrefersCommitsThatCoverMore()
    {
        const string gloss = "LexSense.Gloss changed";
        const string definition = "LexSense.Definition changed";
        const string comment = "LexEntry.Comment changed";
        RevisionPair[] pairs = [Pair("a", gloss), Pair("b", gloss), Pair("c", comment), Pair("d", comment, gloss), Pair("e", definition)];
        ReplayPairs.ChooseVaried(pairs, 3).Select(p => p.After).Should().Equal("e", "d", "c");
        ReplayPairs.ChooseVaried(pairs, 100).Should().BeEquivalentTo(pairs);
    }

    [Fact]
    public void VariedPairs_CoverEveryKindOfSupportedChange()
    {
        ReplayPairs.Varied.Should().HaveCount(ReplayPairs.PairsPerRun).And.OnlyHaveUniqueItems();
        ReplayPairs.Varied.SelectMany(p => p.SupportedChanges).Distinct()
            .Should().BeEquivalentTo(ReplayPairs.All.SelectMany(p => p.SupportedChanges).Distinct());
    }

    // Sync could stop carrying these and replay would still pass. Take one off when the list of commits has a change to it.
    [Fact]
    public void SupportedPropertiesThatNoCommitChanges_AreKnown()
    {
        var changed = ReplayPairs.All.SelectMany(p => p.SupportedChanges).Select(ChangeKinds.Subject);
        FwLiteSupport.SupportedSubjects.Except(changed).Should().BeEquivalentTo(
        [
            "LexEntry.CitationForm",
            "LexEntry.LexemeForm",
            "LexEntry.LiteralMeaning",
            "MoStemAllomorph.(owner)",
            "MoAffixAllomorph.(deleted)",
            "MoAffixAllomorph.(owner)",
            "MoAffixAllomorph.Form",
            "MoAffixAllomorph.MorphType",
            "LexSense.Pictures",
            "LexExampleSentence.Reference",
            "CmPicture.(created)",
            "CmPicture.(deleted)",
            "CmPicture.(owner)",
            "CmPicture.Caption",
            "CmPicture.PictureFile",
            "CmTranslation.(owner)",
            "CmTranslation.Translation",
            "LexEntryRef.ComponentLexemes",
            "LexEntryRef(variant).(created)",
            "LexEntryRef(variant).(deleted)",
            "LexEntryRef(variant).ComponentLexemes",
            "LexEntryRef(variant).HideMinorEntry",
            "LexEntryRef(variant).Summary",
            "LexEntryRef(variant).VariantEntryTypes",
            "PartOfSpeech.Name",
            "MoMorphType.Abbreviation",
            "MoMorphType.Name",
            "CmPossibility(publication).(created)",
            "CmPossibility(publication).Name",
        ]);
    }

    [Fact]
    public void KnownFailures_AreForCommitsInTheList() =>
        ReplayKnownFailures.All.SelectMany(k => k.Scenarios.Keys).Should().BeSubsetOf(ReplayPairs.All.Select(p => p.Scenario));
}
