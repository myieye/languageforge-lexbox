using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

public class MergedTextsTests
{
    private const string Audio = "en-Zxxx-x-audio";

    /// <summary>
    /// The text of a recording is the name of its file, and two names in one text lead to none. FieldWorks joins them too, but we don't add to that:
    /// the recording that stays is still there, and so is the other one's file.
    /// </summary>
    [Theory]
    [InlineData("b", "b", "a", "a2", "b")]
    [InlineData(null, "a", "a", "a2", "a2")]
    [InlineData(null, null, null, "a2", "a2")]
    public void ARecording_IsReplacedOrKept_ButNeverJoined(string? before, string? merged, string? editBefore, string edited, string expected)
    {
        Sense Of(string? recording) => new()
        {
            Id = Guid.NewGuid(),
            Gloss = recording is null ? [] : new() { [Audio] = recording },
            Definition = recording is null ? [] : new() { [Audio] = new RichString(recording, Audio) },
        };
        var fwData = Of(merged);

        MergedTexts.CarryOver(new(Of(editBefore), Of(edited)), new MergedTexts.Target<Sense>(Of(before), Of(merged), fwData, Of(before)), new HashSet<Guid>());

        fwData.Gloss[Audio].Should().Be(expected);
        fwData.Definition[Audio].GetPlainText().Should().Be(expected);
    }

    /// <summary>FieldWorks merged the two. In Lite, somebody merged them as well and joined the texts, or only changed the text of the one that stays</summary>
    [Theory]
    [InlineData(true, "dog", "dog cat", "dog, cat", "dog, cat")]
    [InlineData(true, "dog", "dog; cat; cow", "cow and cat and dog", "cow and cat and dog")]
    [InlineData(true, "dog", "dog; cat", "cats", "cats; cat")]
    [InlineData(true, "dog", "dog; cat", "concat, my cat", "concat, my cat")]
    [InlineData(true, "dog", "dog; cat; cow", "dog; cat", "dog; cat; cow")]
    [InlineData(false, "dog", "dog; cat", "my cat", "my cat; cat")]
    [InlineData(false, "dog", "dog; cat food", "food", "food; cat food")]
    public void TheOwnText_TakesThePlaceOfAJoinedOne_ThatItHasAllOf(bool mergedInLite, string before, string merged, string edited, string expected)
    {
        static Sense Of(string text) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = text }, Definition = new() { ["en"] = new RichString(text, "en") } };
        var (own, fwData) = (Of(before), Of(merged));

        MergedTexts.CarryOver(new(own, Of(edited), mergedInLite, mergedInLite), new MergedTexts.Target<Sense>(own, Of(merged), fwData, Of(edited)), new HashSet<Guid>());

        fwData.Gloss["en"].Should().Be(expected);
        fwData.Definition["en"].GetPlainText().Should().Be(expected);
    }

    /// <summary>The other side wrote a text for each of the two, and the one that stays has none after the merge</summary>
    [Theory]
    [InlineData(null, "dog", "dog; cat")]
    [InlineData("old", "old", "cat")] // FieldWorks took it away, and nobody wrote it again
    [InlineData("old", "dog", "dog; cat")]
    [InlineData(null, "not a cat", "not a cat; cat")] // nothing was joined yet, so this isn't a part of it
    public void AnEditedText_GoesAfterTheOneThatTheSameSideWrote(string? before, string? edited, string expected)
    {
        static Sense Of(string? text) => new()
        {
            Id = Guid.NewGuid(),
            Gloss = text is null ? [] : new() { ["en"] = text },
            Definition = text is null ? [] : new() { ["en"] = new RichString(text, "en") },
        };
        var fwData = Of(null);

        MergedTexts.CarryOver(new(Of(null), Of("cat")), new MergedTexts.Target<Sense>(Of(before), Of(null), fwData, Of(edited)), new HashSet<Guid>());

        fwData.Gloss["en"].Should().Be(expected);
        fwData.Definition["en"].GetPlainText().Should().Be(expected);
    }

    /// <summary>
    /// The text of the merged word changed on the side that didn't join any texts, so what else is in the joined one isn't in the changed one, even if it has the same words
    /// </summary>
    [Theory]
    [InlineData(false, null, "dog; cat", "dog food", "dog; dog food")]
    [InlineData(false, null, "cat; dog", "dog food", "dog food; dog")]
    [InlineData(false, null, "cat", "dog food", "dog food")]
    [InlineData(false, "dog", "dog; cat", "dog food", "dog; dog food")]
    [InlineData(false, "dog food", "dog food; cat", "dog", "dog food; dog")] // and the other way round
    [InlineData(false, "dog food", "cat; dog food", "food", "food; dog food")]
    [InlineData(false, "dog", "dog uno", "uno", "dog uno")] // a sync that was killed had put it there
    [InlineData(true, null, "dog; cat", "dog food", "dog; dog food")] // merged there the same way, for example by a sync that was killed
    [InlineData(true, "dog", "dog; cat", "dog food", "dog; dog food")]
    public void ATextOfTheMergedOne_OnlyTakesThePlaceOfItsOldOne(bool isMergedToo, string? before, string merged, string edited, string expected)
    {
        static Sense Of(string? text) => new()
        {
            Id = Guid.NewGuid(),
            Gloss = text is null ? [] : new() { ["en"] = text },
            Definition = text is null ? [] : new() { ["en"] = new RichString(text, "en") },
        };
        var (into, fwData) = (Of(before), Of(merged));

        MergedTexts.CarryOver(new(Of("cat"), Of(edited), isMergedToo), new MergedTexts.Target<Sense>(into, Of(merged), fwData, into), new HashSet<Guid>());

        fwData.Gloss["en"].Should().Be(expected);
        fwData.Definition["en"].GetPlainText().Should().Be(expected);
    }

    /// <summary>Merged the other way round there: the text of the one that is merged here is the joined one there</summary>
    [Theory]
    [InlineData(null, "dog; cat", "dog, cat")]
    [InlineData("dog", "dog; cat", "cat and dog")]
    public void AJoinedTextOfTheMergedOne_TakesThePlaceOfAll(string? before, string merged, string edited)
    {
        static Sense Of(string? text) => new()
        {
            Id = Guid.NewGuid(),
            Gloss = text is null ? [] : new() { ["en"] = text },
            Definition = text is null ? [] : new() { ["en"] = new RichString(text, "en") },
        };
        var (into, fwData) = (Of(before), Of(merged));

        MergedTexts.CarryOver(new(Of("cat"), Of(edited), true, true), new MergedTexts.Target<Sense>(into, Of(merged), fwData, into), new HashSet<Guid>());

        fwData.Gloss["en"].Should().Be(edited);
        fwData.Definition["en"].GetPlainText().Should().Be(edited);
    }

    /// <summary>Also when that has formatting. The rest keeps its own</summary>
    [Fact]
    public void AnEditedText_TakesThePlaceOfTheOldOne_WithItsFormatting()
    {
        static Sense Of(params (string Text, string Style)[] spans) => new() { Id = Guid.NewGuid(), Definition = new() { ["en"] = new RichString([.. spans.Select(s => new RichSpan { Text = s.Text, Ws = "en", NamedStyle = s.Style })]) } };
        var merged = Of(("two; on", "Strong"), ("e", "Emphasized Text"), ("; three", "Strong"));
        var (before, fwData) = (Of(("two", "Strong")), merged.Copy());

        MergedTexts.CarryOver(new(Of(("one", "Strong")), Of(("uno", "Hyperlink"))), new MergedTexts.Target<Sense>(before, merged, fwData, before), new HashSet<Guid>());

        fwData.Definition["en"].Spans.Select(s => (s.Text, s.NamedStyle)).Should().Equal(("two; ", "Strong"), ("uno", "Hyperlink"), ("; three", "Strong"));
    }

    [Fact]
    public void TwoTextsOfTheSameSide_KeepTheirFormatting()
    {
        static Sense Of(string text, string style) => new() { Id = Guid.NewGuid(), Definition = new() { ["en"] = new RichString([new RichSpan { Text = text, Ws = "en", NamedStyle = style }]) } };
        var (none, fwData) = (new Sense { Id = Guid.NewGuid() }, new Sense { Id = Guid.NewGuid() });

        MergedTexts.CarryOver(new(new Sense(), Of("cat", "Strong")), new MergedTexts.Target<Sense>(none, none, fwData, Of("dog", "Emphasized Text")), new HashSet<Guid>());

        fwData.Definition["en"].GetPlainText().Should().Be("dog; cat");
        fwData.Definition["en"].Spans[0].NamedStyle.Should().Be("Emphasized Text");
        fwData.Definition["en"].Spans[^1].NamedStyle.Should().Be("Strong");
    }
}
