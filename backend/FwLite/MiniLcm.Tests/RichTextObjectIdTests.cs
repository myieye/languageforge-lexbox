using MiniLcm.RichText;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

public class RichTextObjectIdTests
{
    // the 8 UTF-16 units of d8001234-1234-4321-8765-123456789abc
    private const string RawWithHalfAPair = "\u1234\uD800\u1234\u4321\u6587\u3412\u7856\uBC9A";
    private const string RawWithPair = "\uD800\uDC00\u1234\u4321\u6587\u3412\u7856\uBC9A";

    // Not a theory: attributes can't hold half a surrogate pair either
    [Fact]
    public void IdsThatCantBeStoredRaw_BecomeText()
    {
        (string Raw, string Text)[] cases =
        [
            (RawWithHalfAPair, "d8001234-1234-4321-8765-123456789abc"),
            ("\u1234\u0000\u1234\u4321\u6587\u3412\u7856\uBC9A", "00001234-1234-4321-8765-123456789abc"),
            ("\u1234\u1234\u1234\u4321\u6587\u3412\u7856\uD800", "12341234-1234-4321-8765-1234567800d8"),
        ];
        foreach (var (raw, text) in cases)
        {
            RichTextObjectId.FromRaw(raw).Should().Be(text);
            RichTextObjectId.ToRaw(text).Should().Be(raw);
        }
    }

    [Theory]
    [InlineData(RawWithPair)]
    [InlineData("\u1234\uFFFD\u1234\u4321\u6587\u3412\u7856\uBC9A")] // damaged by an older version
    public void OtherIds_StayRaw(string raw)
    {
        RichTextObjectId.FromRaw(raw).Should().Be(raw);
        RichTextObjectId.ToRaw(raw).Should().Be(raw);
    }

    [Fact]
    public void EveryId_SurvivesJson()
    {
        for (var i = 0; i < 10_000; i++)
        {
            var bytes = Guid.NewGuid().ToByteArray();
            var raw = string.Concat(Enumerable.Range(0, 8).Select(unit => (char)BitConverter.ToUInt16(bytes, unit * 2)));
            var stored = System.Text.Json.JsonSerializer.Deserialize<string>(
                System.Text.Json.JsonSerializer.Serialize(RichTextObjectId.FromRaw(raw)))!;
            RichTextObjectId.ToRaw(stored).Should().Be(raw);
        }
    }

    [Fact]
    public void DamagedIds_AreRestoredEachFromItsOwn()
    {
        const string otherRaw = "\u1111\uDFFF\u1234\u4321\u6587\u3412\u7856\uBC9A";
        var good = Text("one ", RawWithHalfAPair, otherRaw);
        // the text and the order of the objects were edited
        var damaged = Text("two ", Damage(otherRaw), Damage(RawWithHalfAPair));

        MultiStringDiff.HasChanged(good, damaged, out var newValue).Should().BeTrue();

        newValue!.Spans[0].Text.Should().Be("two ");
        newValue.Spans.Skip(1).Select(s => RichTextObjectId.ToRaw(s.ObjData!.Value)).Should().Equal(otherRaw, RawWithHalfAPair);
    }

    [Fact]
    public void DamagedId_IsLeftAloneWhenItCouldBeEither()
    {
        const string similarRaw = "\u1234\uD801\u1234\u4321\u6587\u3412\u7856\uBC9A";

        MultiStringDiff.HasChanged(Text("one ", RawWithHalfAPair, similarRaw), Text("two ", Damage(similarRaw)), out var newValue);

        newValue!.Spans[1].ObjData!.Value.Should().Be(Damage(similarRaw));
    }

    [Fact]
    public void AnotherObject_IsAChange()
    {
        MultiStringDiff.HasChanged(Text("one ", RawWithHalfAPair), Text("one ", RawWithPair), out var newValue).Should().BeTrue();

        newValue!.Spans[1].ObjData!.Value.Should().Be(RawWithPair);
    }

    [Fact]
    public void AnObjectThatIsNotTheDamagedOne_IsAChange()
    {
        // only half a surrogate pair is ever damaged, and here the good id has another unit in that place
        var otherObject = RawWithHalfAPair.Replace(RawWithHalfAPair.Single(char.IsSurrogate), '\u5678');

        MultiStringDiff.HasChanged(Text("one ", Damage(RawWithHalfAPair)), Text("one ", otherObject), out var newValue).Should().BeTrue();
        newValue!.Spans[1].ObjData!.Value.Should().Be(otherObject);
        MultiStringDiff.HasChanged(Text("one ", otherObject), Text("one ", Damage(RawWithHalfAPair)), out newValue).Should().BeTrue();
        newValue!.Spans[1].ObjData!.Value.Should().Be(Damage(RawWithHalfAPair));
    }

    [Fact]
    public void DamagedId_IsRestoredWhenTheTextHasThatObjectTwice()
    {
        var one = Text("one ", RawWithHalfAPair);
        var good = new RichString([.. one.Spans, .. one.Spans]);

        MultiStringDiff.HasChanged(good, Text("two ", Damage(RawWithHalfAPair)), out var newValue);

        RichTextObjectId.ToRaw(newValue!.Spans[1].ObjData!.Value).Should().Be(RawWithHalfAPair);
    }

    [Fact]
    public void ChangedText_HasIdsThatCanBeStored()
    {
        const string rawWithZero = "\u1234\u0000\u1234\u4321\u6587\u3412\u7856\uBC9A";

        MultiStringDiff.HasChanged(Text("one ", rawWithZero, RawWithHalfAPair), Text("two ", rawWithZero, Damage(RawWithHalfAPair)), out var newValue);

        newValue!.Spans.Skip(1).Select(s => s.ObjData!.Value).Should()
            .Equal(RichTextObjectId.FromRaw(rawWithZero), RichTextObjectId.FromRaw(RawWithHalfAPair));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DamagedId_IsNoChange(bool damagedBefore)
    {
        var good = Text("one ", RichTextObjectId.FromRaw(RawWithHalfAPair));
        var damaged = Text("one ", Damage(RawWithHalfAPair));

        MultiStringDiff.HasChanged(damagedBefore ? damaged : good, damagedBefore ? good : damaged, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("a\uFFFCb", new[] { "a", "\uFFFC", "b" }, 1)]
    [InlineData("\uFFFC b", new[] { "\uFFFC", " b" }, 0)]
    [InlineData("\uFFFC", new[] { "\uFFFC" }, 0)]
    [InlineData("the object was deleted", new[] { "the object was deleted" }, -1)]
    public void TextInTheSpanOfAnObject_GetsItsOwnSpan(string text, string[] expected, int objectIndex)
    {
        var data = new RichTextObjectData { Type = RichTextObjectDataType.OwnNameGuid, Value = RawWithPair };

        var result = new RichString([new RichSpan { Text = text, Ws = "en", Bold = RichTextToggle.On, ObjData = data }]);

        result.Spans.Should().Equal(expected.Select((part, i) => new RichSpan
        {
            Text = part,
            Ws = "en",
            Bold = RichTextToggle.On,
            ObjData = i == objectIndex ? data : null
        }));
    }

    [Fact]
    public void TextOfALink_StaysInItsSpan()
    {
        var link = new RichSpan
        {
            Text = "our website",
            ObjData = new RichTextObjectData { Type = RichTextObjectDataType.ExternalPathName, Value = "https://example.com" }
        };

        new RichString([link]).Spans.Should().Equal(link);
    }

    private static string Damage(string raw)
    {
        return string.Concat(raw.Select(c => char.IsSurrogate(c) ? '\uFFFD' : c));
    }

    private static RichString Text(string text, params string[] objectValues)
    {
        return new RichString([
            new RichSpan { Text = text, Ws = "en" },
            .. objectValues.Select(value => new RichSpan
            {
                Text = "\uFFFC",
                Ws = "en",
                ObjData = new RichTextObjectData { Type = RichTextObjectDataType.NameGuid, Value = value }
            })
        ]);
    }
}
