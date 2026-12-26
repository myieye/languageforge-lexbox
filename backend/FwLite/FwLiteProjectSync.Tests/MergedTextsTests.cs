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

        MergedTexts.CarryOver(new(Of(editBefore), Of(edited)), new MergedTexts.Target<Sense>(Of(before), Of(merged), fwData, Of(before)));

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
    public void TheOwnText_TakesThePlaceOfAJoinedOne_ThatItHasAllOf(bool mergedInLite, string before, string merged, string edited, string expected)
    {
        static Sense Of(string text) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = text }, Definition = new() { ["en"] = new RichString(text, "en") } };
        var (own, fwData) = (Of(before), Of(merged));

        MergedTexts.CarryOver(new(own, Of(edited), mergedInLite), new MergedTexts.Target<Sense>(own, Of(merged), fwData, Of(edited)));

        fwData.Gloss["en"].Should().Be(expected);
        fwData.Definition["en"].GetPlainText().Should().Be(expected);
    }

    /// <summary>The other side wrote a text for each of the two, and the one that stays has none after the merge</summary>
    [Theory]
    [InlineData(null, "dog", "dog; cat")]
    [InlineData("old", "old", "cat")] // FieldWorks took it away, and nobody wrote it again
    [InlineData("old", "dog", "dog; cat")]
    public void AnEditedText_GoesAfterTheOneThatTheSameSideWrote(string? before, string? edited, string expected)
    {
        static Sense Of(string? text) => new()
        {
            Id = Guid.NewGuid(),
            Gloss = text is null ? [] : new() { ["en"] = text },
            Definition = text is null ? [] : new() { ["en"] = new RichString(text, "en") },
        };
        var fwData = Of(null);

        MergedTexts.CarryOver(new(Of(null), Of("cat")), new MergedTexts.Target<Sense>(Of(before), Of(null), fwData, Of(edited)));

        fwData.Gloss["en"].Should().Be(expected);
        fwData.Definition["en"].GetPlainText().Should().Be(expected);
    }
}
