using LcmCrdt.Merging;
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

    /// <summary>FieldWorks merged "cat" into one without a text, and in Lite somebody wrote its first one</summary>
    [Theory]
    [InlineData(null, "cat", "cat", "dog", false, "dog; cat")]
    [InlineData(null, "cat", "uno", "dog", false, "dog; uno")] // the merged one's text was changed in Lite as well
    [InlineData(null, "cat", "cat", "cat food", false, "cat food; cat")]
    [InlineData(null, "cat", "cat", "food and cat", true, "food and cat")] // merged in Lite too, and joined there
    [InlineData(null, "cat", "cat", "dog", true, "dog; cat")]
    [InlineData(null, "cat", "cat", "dog; cat", false, "dog; cat")] // a sync that was killed had joined them
    [InlineData(null, "cat", "cat; cow", "cat; dog", false, "cat; dog; cow")] // nothing is there twice
    [InlineData(null, "cat; cow", "cat; cow", "dog; cow", false, "dog; cow; cat")]
    [InlineData(null, "cat; cow", "cat; horse; cow", "cow; cat; dog", false, "cow; cat; dog; horse")]
    [InlineData(null, "cat cow", "cat cow", "cow; cat", true, "cow; cat")] // both merged both. FieldWorks joins some texts with a space
    [InlineData(null, "cat cow", "cat cow", "cow", true, "cat cow")] // merged one of them in Lite
    [InlineData(null, "cat", "cat", null, false, "cat")]
    [InlineData(null, "horse", "horse", "dog", false, "horse")] // somebody wrote another one in FieldWorks, which wins as always
    [InlineData("old", "old; cat", "old; cat", "dog", false, "old; cat")] // not the first one
    [InlineData(null, null, null, "dog", false, null)] // for the ordinary diff
    public void TheFirstText_StaysBesideTheOneThatTheMergeBrought(string? before, string? merged, string? current, string? edited, bool mergedInLite, string? expected)
    {
        static Sense Of(string? text) => new()
        {
            Id = Guid.NewGuid(),
            Gloss = text is null ? [] : new() { ["en"] = text },
            Definition = text is null ? [] : new() { ["en"] = new RichString(text, "en") },
        };
        var fwData = Of(current);
        Sense[] sources = [Of("cat"), Of("cow")];

        MergedTexts.KeepFirstTexts(sources, mergedInLite ? sources : [], new MergedTexts.Target<Sense>(Of(before), Of(merged), fwData, Of(edited)), new HashSet<Guid>())
            .Should().Be(expected != current);

        (fwData.Gloss.Values.TryGetValue("en", out var gloss) ? gloss : null).Should().Be(expected);
        (fwData.Definition.TryGetValue("en", out var definition) ? definition.GetPlainText() : null).Should().Be(expected);
    }

    /// <summary>In "cat food" from Lite, "cat" is only taken for the text of a word that was merged there too</summary>
    [Fact]
    public void TheFirstText_BesideOneMergedOnBothSides_AndOneOnlyInFieldWorks()
    {
        static Entry Of(string text) => new() { Id = Guid.NewGuid(), Note = text == "" ? [] : new() { ["en"] = new RichString(text, "en") } };
        var (cat, cow, fwData) = (Of("cat"), Of("cow"), Of("cow; cat"));

        MergedTexts.KeepFirstTexts([cat, cow], [cow], new MergedTexts.Target<Entry>(Of(""), Of("cow; cat"), fwData, Of("cat food for a cow")), new HashSet<Guid>()).Should().BeTrue();

        fwData.Note["en"].GetPlainText().Should().Be("cat food for a cow; cat");
    }

    [Fact]
    public void TheFirstText_LeavesTheOtherOneAsItWas()
    {
        static Entry Of(params RichSpan[] spans) => new() { Id = Guid.NewGuid(), Note = spans.Length == 0 ? [] : new() { ["en"] = new RichString([.. spans]) } };
        RichSpan[] cat = [new() { Text = "cat food; \u2029", Ws = "en" }, new() { Text = "cat", Ws = "en", Bold = RichTextToggle.On }];
        var fwData = Of(cat);

        MergedTexts.KeepFirstTexts([Of(cat)], [], new MergedTexts.Target<Entry>(Of(), Of(cat), fwData, Of(new RichSpan { Text = "dog", Ws = "en" })), new HashSet<Guid>()).Should().BeTrue();

        fwData.Note["en"].GetPlainText().Should().Be("dog; cat food; \u2029cat");
        fwData.Note["en"].Spans[^1].Should().Be(cat[1]);
    }

    /// <summary>Two names of files in one text lead to none</summary>
    [Fact]
    public void TheFirstRecording_IsntJoined()
    {
        static Sense Of(string? recording) => new()
        {
            Id = Guid.NewGuid(),
            Gloss = recording is null ? [] : new() { [Audio] = recording },
            Definition = recording is null ? [] : new() { [Audio] = new RichString(recording, Audio) },
        };
        var fwData = Of("a");

        MergedTexts.KeepFirstTexts([Of("a")], [], new MergedTexts.Target<Sense>(Of(null), Of("a"), fwData, Of("b")), new HashSet<Guid>()).Should().BeFalse();

        fwData.Gloss[Audio].Should().Be("a");
        fwData.Definition[Audio].GetPlainText().Should().Be("a");
    }

    /// <summary>
    /// Another way to change both. <paramref name="merged"/> is the text on the side that merged, and <paramref name="current"/> the one in FieldWorks:
    /// the same when FieldWorks merged, and what FieldWorks wrote meanwhile when Lite did. <paramref name="edited"/> is the other side's text of the one that stays
    /// </summary>
    [Theory]
    // The merged one's text changed
    [InlineData(null, "a", null, "", "c", null, "a; c")] // Lite chose "a"
    [InlineData(null, null, "b", "", "a", null, "b; a")] // Lite chose no text, FieldWorks wrote both
    [InlineData("a", "a", "c", "a", "c", null, "c")] // FieldWorks changed both to the same
    [InlineData("b", "b", "b", "b", "c", null, "b; c")] // both had the same, only one of them changed
    [InlineData("c", "a", "a", "", "b", null, "a; b")] // FieldWorks changed the other one, Lite took that away
    // It didn't
    [InlineData(null, "b", "c", "b", "b", null, "c; b")] // FieldWorks wrote another text over the one that the merge had put there
    [InlineData("b", "b", "a", "b", "b", "b", "a")] // that one was there before the merge
    [InlineData(null, "a", "b", "c", "c", null, "b")] // Lite left it out
    [InlineData(null, null, null, "b", "b", null, null)]
    // The text of the one that stays changed
    [InlineData("a", "b; a", "c", null, "c", "c", "b; c")]
    [InlineData("b", "a b", "c", null, "c", "c", "c")] // Lite chose another text, so FieldWorks wins as always
    [InlineData("c", "c", "c", null, "b", "b", "c")] // not joined, so this is for the ordinary diff
    [InlineData(null, "c", "c", null, "a", "a", "c")]
    [InlineData(null, null, null, null, "b", "b", null)]
    public void TextsThatBothSidesChanged(string? before, string? merged, string? current, string? editBefore, string editNow, string? edited, string? expected)
    {
        static Sense Of(string? text) => new()
        {
            Id = Guid.NewGuid(),
            Gloss = string.IsNullOrEmpty(text) ? [] : new() { ["en"] = text },
            Definition = string.IsNullOrEmpty(text) ? [] : new() { ["en"] = new RichString(text, "en") },
        };
        var (into, fwData) = (Of(before), Of(current));

        // Null: the edit is of the one that stays
        MergedTexts.CarryOver(new(editBefore is null ? into : Of(editBefore), Of(editNow)), new MergedTexts.Target<Sense>(into, Of(merged), fwData, Of(edited)), new HashSet<Guid>());

        (fwData.Gloss.Values.TryGetValue("en", out var gloss) ? gloss : null).Should().Be(expected);
        (fwData.Definition.TryGetValue("en", out var definition) ? definition.GetPlainText() : null).Should().Be(expected);
    }
}
