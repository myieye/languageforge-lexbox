using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>What counts as a merge that somebody made in FieldWorks. A meaning keeps its id when it only moves</summary>
public class MergedEntriesTests
{
    private static readonly Sense A1 = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "a1" } };
    private static readonly Sense B1 = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "b1" } };
    private static readonly Sense B2 = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "b2" } };
    private static readonly Sense Joined = B1.With(s => s.Gloss["en"] = "b1; a1");

    private static MergedEntries Find(Sense[] a, Sense[] b, Sense[] bAfter)
    {
        Entry Word(string form, Sense[] senses) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = form }, Senses = [.. senses] };
        var (entryA, entryB) = (Word("a", a), Word("b", b));
        var merges = MergedEntries.Find([entryA, entryB], [entryB with { Senses = [.. bAfter] }], _ => [entryB.LexemeForm, entryA.LexemeForm], (_, _) => true);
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

    /// <summary>Nothing tells it from an example that was moved before its meaning was deleted</summary>
    [Fact]
    public void AMeaningWithoutTexts_DoesntCount()
    {
        var example = new ExampleSentence { Id = Guid.NewGuid() };

        var merges = Find([new Sense { Id = A1.Id, ExampleSentences = [example] }], [B1], [B1.With(s => s.ExampleSentences = [example])]);

        merges.IsEmpty.Should().BeTrue();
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

    /// <summary>One without examples and pictures is only known by its texts. It isn't in the result, but the word still counts</summary>
    [Theory]
    [InlineData("b1; a1", true)]
    [InlineData("b1", false)]
    public void AMeaningThatOnlyHasTexts_WasCombined(string glossAfter, bool isMerge)
    {
        var movedWithoutTexts = new Sense { Id = Guid.NewGuid() };

        var merges = Find([A1, movedWithoutTexts], [B1], [B1.With(s => s.Gloss["en"] = glossAfter), movedWithoutTexts]);

        merges.Senses.Should().BeEmpty();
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
