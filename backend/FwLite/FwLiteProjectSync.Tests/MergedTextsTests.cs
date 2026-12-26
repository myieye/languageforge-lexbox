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

        MergedTexts.CarryOver(new(Of(editBefore), Of(edited)), new MergedTexts.Target<Sense>(Of(before), Of(merged), fwData), new HashSet<Guid>());

        fwData.Gloss[Audio].Should().Be(expected);
        fwData.Definition[Audio].GetPlainText().Should().Be(expected);
    }
}
