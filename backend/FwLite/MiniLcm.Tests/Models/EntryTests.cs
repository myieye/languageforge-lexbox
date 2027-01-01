namespace MiniLcm.Tests.Models;

public class EntryTests
{
    [Fact]
    public void Headword_SameResultForDifferentOrderedMultiStrings()
    {
        var entry = new Entry()
        {
            LexemeForm = new MultiString() { { "en", "test" }, { "fr", "test2" } }
        };
        var entry2 = new Entry()
        {
            LexemeForm = new MultiString() { { "fr", "test2" }, { "en", "test" } }
        };
        entry.Headword().Should().Be(entry2.Headword());
    }

    private const string Recording = "sil-media://lexbox.org/11111111-1111-1111-1111-111111111111";

    [Fact]
    public void Headword_IsTheTypedLexemeForm_WhenOnlyTheCitationFormIsRecorded()
    {
        var entry = new Entry
        {
            CitationForm = new MultiString { { "en-Zxxx-x-audio", Recording } },
            LexemeForm = new MultiString { { "en", "test" } }
        };
        entry.Headword().Should().Be("test");
    }

    [Fact]
    public void Headword_IsTheTypedForm_WhenTheRecordingSortsFirst()
    {
        var entry = new Entry
        {
            LexemeForm = new MultiString { { "en-Zxxx-x-audio", Recording }, { "seh", "test" } }
        };
        entry.Headword().Should().Be("test");
    }

    [Fact]
    public void Headword_IsUnknown_WhenThereAreOnlyRecordings()
    {
        var entry = new Entry
        {
            LexemeForm = new MultiString { { "en-Zxxx-x-audio", Recording } }
        };
        entry.Headword().Should().Be(Entry.UnknownHeadword);
    }

    [Fact]
    public void Headword_IsTheNextTypedForm_WhenTheFirstOneWasEmptied()
    {
        var entry = new Entry
        {
            CitationForm = new MultiString { { "en", " " }, { "seh", "test" } }
        };
        entry.Headword().Should().Be("test");
    }
}
