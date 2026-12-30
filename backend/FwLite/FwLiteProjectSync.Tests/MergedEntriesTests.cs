using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>What counts as a merge that somebody made in FieldWorks. A meaning keeps its id when it only moves</summary>
public class MergedEntriesTests
{
    private static readonly Sense A1 = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "a1" } };
    private static readonly Sense B1 = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "b1" } };
    private static readonly Sense B2 = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "b2" } };
    private static readonly Sense Joined = B1.With(s => s.Gloss["en"] = "b1; a1");

    /// <param name="homographs">Both have the same headword. Otherwise the one of A is an allomorph of B afterwards, as FieldWorks leaves it</param>
    private static MergedEntries Find(Sense[] a, Sense[] b, Sense[] bAfter, bool homographs = false)
    {
        Entry Word(string form, Sense[] senses) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = form }, Senses = [.. senses] };
        var (entryA, entryB) = (Word("a", a), Word(homographs ? "a" : "b", b));
        var merges = MergedEntries.Find([entryA, entryB], [entryB with { Senses = [.. bAfter] }], _ => homographs ? [entryB.LexemeForm] : [entryB.LexemeForm, entryA.LexemeForm], (_, _) => true);
        merges.Entries.Should().BeSubsetOf(new Dictionary<Guid, Guid> { [entryA.Id] = entryB.Id });
        return merges;
    }

    [Fact]
    public void AMeaningWithOnlyAPicture()
    {
        var picture = new Picture { Id = Guid.NewGuid() };

        var merges = Find([A1.With(s => s.Pictures = [picture])], [B1], [Joined.With(s => s.Pictures = [picture])]);

        merges.Senses.Should().Equal(new Dictionary<Guid, Guid> { [A1.Id] = B1.Id });
        merges.Entries.Should().ContainSingle();
    }

    [Fact]
    public void AMeaningWithOnlyADefinition()
    {
        var example = new ExampleSentence { Id = Guid.NewGuid() };
        var a1 = new Sense { Id = A1.Id, Definition = { ["en"] = new RichString("a1", "en") }, ExampleSentences = [example] };

        var merges = Find([a1], [B1], [B1.With(s => (s.Definition, s.ExampleSentences) = (a1.Definition, [example]))]);

        merges.Senses.Should().ContainKey(A1.Id);
    }

    /// <summary>People also copy a text and delete the meaning, or write one that has its words. Only a merge joins them like this</summary>
    [Theory]
    [InlineData("b1; b2", true)]
    [InlineData("b1", false)]
    [InlineData("b1, b2", false)]
    [InlineData("b2; b1", false)]
    [InlineData("b2", false)]
    [InlineData("b1; not b2", false)]
    [InlineData("b1; b2; more", false)]
    public void AMeaningWithOnlyTexts_WasMerged_IfAnotherTextIsExactlyTheTwo(string glossAfter, bool isMerge)
    {
        Find([], [B1, B2], [B1.With(s => s.Gloss["en"] = glossAfter)]).Senses
            .Should().Equal(isMerge ? new Dictionary<Guid, Guid> { [B2.Id] = B1.Id } : []);
    }

    [Fact]
    public void AMeaningWithOnlyTexts_WasDeleted_IfTheOtherHadItsTextsBefore()
    {
        var same = B1.With(s => s.Gloss["en"] = "b1; b2");
        Find([], [same, B2], [same]).Senses.Should().BeEmpty();
        Find([], [B1, B1.With(s => s.Id = B2.Id)], [B1]).Senses.Should().BeEmpty();
        Find([], [B1.With(s => s.Gloss.Values.Clear()), B2], [B1.With(s => s.Gloss["en"] = "b2")]).Senses.Should().BeEmpty();
    }

    [Theory]
    [InlineData("b3", "b1; b2; b3", true)]
    [InlineData("b3", "b1; b3; b2", true)]
    [InlineData("b3", "b1; b2; b2", false)]
    [InlineData("b2", "b1; b2; b2", true)]
    [InlineData("b2", "b1; b2", false)]
    public void TwoMeaningsWithOnlyTexts_InTheSameOne(string second, string glossAfter, bool areBothMerged)
    {
        var b3 = new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = second } };
        Find([], [B1, B2, b3], [B1.With(s => s.Gloss["en"] = glossAfter)]).Senses.Keys.Should().BeEquivalentTo(areBothMerged ? [B2.Id, b3.Id] : Array.Empty<Guid>());
    }

    /// <summary>One gloss can be several words, which other deleted meanings had each</summary>
    [Fact]
    public void ATextThatSeveralCanHaveMade_TellsNothing()
    {
        Sense[] gone = [.. new[] { "x; y", "x", "y" }.Select(gloss => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss } })];
        Find([], [B1, .. gone], [B1.With(s => s.Gloss["en"] = "b1; x; y")]).Senses.Should().BeEmpty();
    }

    [Fact]
    public void ManyMeaningsWithTheSameText_AreQuick()
    {
        Sense[] gone = [.. Enumerable.Range(0, 30).Select(_ => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "x" } })];
        Find([], [B1, .. gone], [B1.With(s => s.Gloss["en"] = "b1; " + string.Join("; ", Enumerable.Repeat("x", 29)))]).Senses.Should().BeEmpty();
    }

    /// <summary>A merge takes all of them along. When somebody tidied one text up, another one still tells</summary>
    [Theory]
    [InlineData("b1, b2", "one; two", true, true)]
    [InlineData("b1; b2", "one", true, false)]
    [InlineData("b1; b2", "one; two", false, false)]
    public void AMeaningWithOnlyTexts_WasDeleted_IfSomethingOfItIsMissing(string gloss, string definition, bool withDomain, bool isMerge)
    {
        var domain = new SemanticDomain { Id = Guid.NewGuid(), Code = "1" };
        Sense b1 = B1.With(s => s.Definition["en"] = new RichString("one", "en")),
            b2 = B2.With(s => (s.Definition["en"], s.SemanticDomains) = (new RichString("two", "en"), [domain]));

        var merges = Find([], [b1, b2], [b1.With(s => (s.Gloss["en"], s.Definition["en"], s.SemanticDomains) = (gloss, new RichString(definition, "en"), withDomain ? [domain] : []))]);

        merges.Senses.Should().HaveCount(isMerge ? 1 : 0);
    }

    /// <summary>
    /// Somebody moved its meanings to another word and deleted it. "snow" isn't a form of "snow storm". In a second writing system
    /// FieldWorks joins the two texts with a space when the first one is the same in both.
    /// </summary>
    [Theory]
    [InlineData("snow", null, "snow", null, true)]
    [InlineData("snow", null, "snow storm", null, false)]
    [InlineData("storm", null, "snow storm", null, false)]
    [InlineData("snow", "neige", "snow storm", "tempête de neige", false)]
    [InlineData("snow", "neige", "snow", "blanc neige", true)]
    [InlineData("snow", "neige", "snow", "blanc", false)]
    public void AWordIsOnlyMergedIntoOneThatHasItsWholeForm(string form, string? second, string formOfTheOther, string? secondOfTheOther, bool isMerge)
    {
        Entry Word(string text, string? other, params Sense[] senses)
        {
            var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = text }, Senses = [.. senses] };
            if (other is not null) entry.LexemeForm["fr"] = other;
            return entry;
        }
        var (gone, stays) = (Word(form, second, A1), Word(formOfTheOther, secondOfTheOther, B1));

        var merges = MergedEntries.Find([gone, stays], [stays with { Senses = [B1, A1] }], _ => [stays.LexemeForm], (_, _) => true);

        merges.Entries.Should().HaveCount(isMerge ? 1 : 0);
    }

    /// <summary>After the merge somebody went on working in FieldWorks. The form of the word that is gone still tells where it went</summary>
    [Theory]
    [InlineData("a meaning was moved on")]
    [InlineData("the combined meaning was edited")]
    [InlineData("a meaning was deleted")]
    [InlineData("nothing of it is left")]
    public void AWordWhoseFormTheOtherHas_WasMerged_WhateverCameAfter(string since)
    {
        var example = new ExampleSentence { Id = Guid.NewGuid() };
        Sense a1 = A1.With(s => s.ExampleSentences = [example]), a2 = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "a2" } };
        Entry Word(string form, params Sense[] senses) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = form }, Senses = [.. senses] };
        var (gone, stays, other) = (Word("a", a1, a2), Word("b", B1), Word("c", B2));
        Entry[] after = since switch
        {
            "a meaning was moved on" => [stays with { Senses = [B1, a1] }, other with { Senses = [B2, a2] }],
            "the combined meaning was edited" => [stays with { Senses = [B1.With(s => (s.Gloss["en"], s.ExampleSentences) = ("edited", [example])), a2] }, other],
            "a meaning was deleted" => [stays with { Senses = [B1, a1] }, other],
            _ => [stays, other],
        };

        var merges = MergedEntries.Find([gone, stays, other], after, id => id == stays.Id ? [stays.LexemeForm, gone.LexemeForm] : [other.LexemeForm], (_, _) => true);

        merges.Entries.Should().Equal(since == "nothing of it is left" ? [] : new Dictionary<Guid, Guid> { [gone.Id] = stays.Id });
        merges.Senses.Should().BeEmpty();
    }

    /// <summary>Its meanings went to two words that both have its form as an allomorph. Then nothing tells which one it was merged into, if any</summary>
    [Fact]
    public void AWordWhoseFormTwoOthersHave_IsntTakenForMerged()
    {
        Sense a1 = A1.Copy(), a2 = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "a2" } };
        Entry Word(string form, params Sense[] senses) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = form }, Senses = [.. senses] };
        var (gone, one, other) = (Word("a", a1, a2), Word("b", B1), Word("c", B2));

        var merges = MergedEntries.Find([gone, one, other], [one with { Senses = [B1, a1] }, other with { Senses = [B2, a2] }],
            id => [id == one.Id ? one.LexemeForm : other.LexemeForm, gone.LexemeForm], (_, _) => true);

        merges.Entries.Should().BeEmpty();
    }

    /// <summary>
    /// Nothing tells it from an example that was moved before its meaning was deleted. The word itself was merged if its headword is an allomorph now
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMeaningWithoutTexts_DoesntCount(bool homographs)
    {
        var example = new ExampleSentence { Id = Guid.NewGuid() };

        var merges = Find([new Sense { Id = A1.Id, ExampleSentences = [example] }], [B1], [B1.With(s => s.ExampleSentences = [example])], homographs);

        merges.Senses.Should().BeEmpty();
        merges.Entries.Should().HaveCount(homographs ? 0 : 1);
    }

    /// <summary>Its headword isn't in the other word, so nothing tells whether they were merged or only the meaning was moved</summary>
    [Fact]
    public void AWordWithoutAHeadword_DoesntCount()
    {
        var a = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "" }, Senses = [A1] };
        var b = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "b" }, Senses = [B1] };

        MergedEntries.Find([a, b], [b with { Senses = [B1, A1] }], _ => [b.LexemeForm], (_, _) => true).IsEmpty.Should().BeTrue();
    }

    /// <summary>Both have its text, but a merge takes everything to one</summary>
    [Fact]
    public void ExamplesThatWentToTwoMeanings_ArentAMerge()
    {
        ExampleSentence first = new() { Id = Guid.NewGuid() }, second = new() { Id = Guid.NewGuid() };

        var merges = Find([A1.With(s => s.ExampleSentences = [first, second])], [B1, B2],
            [Joined.With(s => s.ExampleSentences = [first]), B2.With(s => (s.Gloss["en"], s.ExampleSentences) = ("b2; a1", [second]))]);

        merges.Senses.Should().BeEmpty();
    }

    /// <summary>
    /// One without examples and pictures is only known by its texts, if the other one has got them.
    /// Without the texts only when its headword is an allomorph now: then somebody edited them after the merge
    /// </summary>
    [Theory]
    [InlineData("b1; a1", true, true)]
    [InlineData("b1", true, false)]
    [InlineData("b1; a1", false, true)]
    [InlineData("b1", false, true)]
    public void AMeaningThatOnlyHasTexts_WasCombined(string glossAfter, bool homographs, bool isMerge)
    {
        var movedWithoutTexts = new Sense { Id = Guid.NewGuid() };

        var merges = Find([A1, movedWithoutTexts], [B1], [B1.With(s => s.Gloss["en"] = glossAfter), movedWithoutTexts], homographs);

        merges.Senses.Should().Equal(glossAfter == "b1" ? [] : new Dictionary<Guid, Guid> { [A1.Id] = B1.Id });
        merges.Entries.Should().HaveCount(isMerge ? 1 : 0);
    }
}

file static class SenseExtensions
{
    public static Sense With(this Sense sense, Action<Sense> change)
    {
        var copy = sense.Copy();
        change(copy);
        return copy;
    }
}
