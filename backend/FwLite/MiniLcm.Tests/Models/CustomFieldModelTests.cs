using System.Text.Json;

namespace MiniLcm.Tests.Models;

public class CustomFieldModelTests
{
    private static CustomFieldDefinition Field(string type) => new()
    {
        Id = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, type, "Test"), Class = CustomFieldClass.Sense, Type = type, Name = "Test", Label = "Test"
    };

    // Made with another implementation (Python's uuid5). Stored in every project: if this fails, fix the code
    [Theory]
    [InlineData("LexSense", "MultiUnicode", "Speaker", "bce3ca36-fddd-5539-8cd4-5c70ecbbf8fc")]
    [InlineData("LexEntry", "String", "Parsing Note", "bdb4f15e-dfbe-5e90-bf66-a7ad75307418")]
    [InlineData("LexExampleSentence", "MultiString", "Caf\u00e9", "1f655acd-9483-5822-a154-c7409588e54f")]
    [InlineData("LexExampleSentence", "MultiString", "Cafe\u0301", "1f655acd-9483-5822-a154-c7409588e54f")]
    public void IdsNeverChange(string @class, string type, string name, string expected)
    {
        CustomFieldDefinition.MakeId(@class, type, name).Should().Be(new Guid(expected));
    }

    // Stored in changes and part of the ids
    [Fact]
    public void FieldWorksNamesNeverChange()
    {
        CustomFieldClass.Of<Entry>().Should().Be("LexEntry");
        CustomFieldClass.Of<Sense>().Should().Be("LexSense");
        CustomFieldClass.Of<ExampleSentence>().Should().Be("LexExampleSentence");
        CustomFieldType.SingleText.Should().Be("String");
        CustomFieldType.PlainMultiText.Should().Be("MultiUnicode");
        CustomFieldType.RichMultiText.Should().Be("MultiString");
    }

    [Theory]
    [InlineData("String", true)]
    [InlineData("MultiUnicode", true)]
    [InlineData("MultiString", true)]
    [InlineData("GenDate", false)]
    [InlineData("Unicode", false)]
    [InlineData("FromTheFuture", false)]
    public void IsText(string type, bool isText)
    {
        Field(type).IsText.Should().Be(isText);
    }

    private static RichString Formatted() => new([
        new RichSpan { Text = "a ", Ws = "en" }, new RichSpan { Text = "b", Ws = "fr", Bold = RichTextToggle.On }
    ]);

    [Fact]
    public void SetText_PlainText_DropsFormatting()
    {
        var field = Field(CustomFieldType.PlainMultiText);
        var values = new CustomFieldValues();
        values.SetText(field, "en", Formatted());
        values.Texts[field.Id]["en"].Should().Be(new RichString("a b", "en"));
    }

    [Theory]
    [InlineData(CustomFieldType.SingleText)]
    [InlineData(CustomFieldType.RichMultiText)]
    public void SetText_FormattedText_KeepsFormatting(string type)
    {
        var field = Field(type);
        var values = new CustomFieldValues();
        values.SetText(field, "en", Formatted());
        values.Texts[field.Id]["en"].Should().Be(Formatted());
    }

    [Theory]
    [InlineData(CustomFieldType.SingleText, "fr")]
    [InlineData(CustomFieldType.PlainMultiText, "en,fr")]
    [InlineData(CustomFieldType.RichMultiText, "en,fr")]
    public void SetText_OnlyASingleTextLosesItsOtherLanguage(string type, string expected)
    {
        var field = Field(type);
        var values = new CustomFieldValues();
        values.SetText(field, "en", new RichString("one", "en"));
        values.SetText(field, "fr", new RichString("un", "fr"));
        string.Join(",", values.Texts[field.Id].Keys).Should().Be(expected);
    }

    private static RichString Text(params (string Text, string? Ws)[] spans) =>
        new([.. spans.Select(s => new RichSpan { Text = s.Text, Ws = s.Ws ?? default(WritingSystemId) })]);

    // FieldWorks returns it like this, so anything else would be written again by every sync, or stop it
    public static TheoryData<RichString, string, RichString> SingleTexts => new()
    {
        { Text(("un", "fr")), "fr", Text(("un", "fr")) },
        { Text(("", "en"), ("un", "fr")), "fr", Text(("un", "fr")) },
        { Text(("", "fr"), ("one", "en")), "en", Text(("one", "en")) },
        { Text(("un", "fr"), ("", "en"), (" deux", "fr")), "fr", Text(("un deux", "fr")) },
        { Text(("one", null)), "en", Text(("one", "en")) },
    };

    [Theory]
    [MemberData(nameof(SingleTexts))]
    public void SetText_ASingleTextIsInTheLanguageItStartsIn(RichString text, string expectedWs, RichString expected)
    {
        var field = Field(CustomFieldType.SingleText);
        var values = new CustomFieldValues();
        values.SetText(field, "en", text);
        values.Texts[field.Id].Should().ContainSingle();
        values.Texts[field.Id][expectedWs].Should().Be(expected);
    }

    [Fact]
    public void SetText_OtherTextsStayInTheLanguageOfTheChange()
    {
        var field = Field(CustomFieldType.RichMultiText);
        var values = new CustomFieldValues();
        values.SetText(field, "en", Text(("", "en"), ("un", "fr")));
        values.Texts[field.Id]["en"].Should().Be(Text(("", "en"), ("un", "fr")));
    }

    [Theory]
    [InlineData(CustomFieldType.SingleText)]
    [InlineData(CustomFieldType.PlainMultiText)]
    public void SetText_ClearingAnotherLanguage_KeepsTheText(string type)
    {
        var field = Field(type);
        var values = new CustomFieldValues();
        values.SetText(field, "en", new RichString("one", "en"));
        values.SetText(field, "fr", null);
        values.Texts[field.Id].Should().ContainKey("en");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void SetText_ClearingTheLastText_LeavesNoTraceOfTheField(string? empty)
    {
        var field = Field(CustomFieldType.PlainMultiText);
        var values = new CustomFieldValues();
        values.SetText(field, "en", new RichString("one", "en"));
        values.SetText(field, "en", empty is null ? null : new RichString(empty, "en"));
        values.Texts.Should().BeEmpty();
        values.GetReferences().Should().BeEmpty();
    }

    [Fact]
    public void Diff_FindsNewChangedAndRemovedTexts()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var before = new CustomFieldValues { Texts = { [a] = new() { ["en"] = new("same"), ["fr"] = new("old") }, [b] = new() { ["en"] = new("gone") } } };
        var after = new CustomFieldValues { Texts = { [a] = new() { ["en"] = new("same"), ["fr"] = new("new") }, [c] = new() { ["en"] = new("added") } } };

        CustomFieldValues.Diff(before, after).Should().BeEquivalentTo([
            new CustomFieldText(a, "fr", new("new", "fr")),
            new CustomFieldText(b, "en", null),
            new CustomFieldText(c, "en", new("added", "en"))
        ]);
        CustomFieldValues.Diff(before, before.Copy()).Should().BeEmpty();
        CustomFieldValues.Diff(before, new()).Should().HaveCount(3).And.OnlyContain(t => t.Text == null);
    }

    [Fact]
    public void Diff_WithAnUnknownSide_IsNothing()
    {
        var values = new CustomFieldValues { Texts = { [Guid.NewGuid()] = new() { ["en"] = new("text") } } };
        CustomFieldValues.Diff(values, null).Should().BeEmpty();
        CustomFieldValues.Diff(null, values).Should().BeEmpty();
        CustomFieldValues.Diff(null, null).Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"Id":"b01cfae0-fd4b-4b4a-97b1-1b5a46e8dcf2"}""", false)]
    [InlineData("""{"Id":"b01cfae0-fd4b-4b4a-97b1-1b5a46e8dcf2","CustomFields":null}""", false)]
    [InlineData("""{"Id":"b01cfae0-fd4b-4b4a-97b1-1b5a46e8dcf2","CustomFields":{}}""", true)]
    [InlineData("""{"Id":"b01cfae0-fd4b-4b4a-97b1-1b5a46e8dcf2","CustomFields":{"Texts":null}}""", true)]
    [InlineData("""{"Id":"b01cfae0-fd4b-4b4a-97b1-1b5a46e8dcf2","CustomFields":{"Texts":{"11111111-1111-1111-1111-111111111111":null}}}""", true)]
    public void Json_LeftOutIsNullAndEmptyIsEmpty(string json, bool empty)
    {
        foreach (var obj in new IHasCustomFields[]
                 {
                     JsonSerializer.Deserialize<Entry>(json)!, JsonSerializer.Deserialize<Sense>(json)!, JsonSerializer.Deserialize<ExampleSentence>(json)!
                 })
        {
            (obj.CustomFields is not null).Should().Be(empty);
            obj.CustomFields?.Texts.Should().BeEmpty();
        }
    }

    [Fact]
    public void DeletingAField_RemovesItsValuesFromEveryClass()
    {
        var (field, other) = (Guid.NewGuid(), Guid.NewGuid());
        CustomFieldValues Values() => new() { Texts = { [field] = new() { ["en"] = new("x") }, [other] = new() { ["en"] = new("y") } } };
        foreach (var obj in new IObjectWithId[] { new Entry { CustomFields = Values() }, new Sense { CustomFields = Values() }, new ExampleSentence { CustomFields = Values() } })
        {
            obj.GetReferences().Should().Contain([field, other]);
            obj.RemoveReference(field, DateTimeOffset.UtcNow);
            ((IHasCustomFields)obj).CustomFields!.Texts.Keys.Should().Equal(other);
            obj.DeletedAt.Should().BeNull();
        }
    }
}
