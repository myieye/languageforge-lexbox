namespace MiniLcm.Tests;

public class AudioWritingSystemsTests
{
    private static WritingSystem Ws(string wsId, WritingSystemType type = WritingSystemType.Vernacular, string? name = null) => new()
    {
        Id = Guid.NewGuid(),
        WsId = wsId,
        Type = type,
        Name = name ?? wsId,
        Abbreviation = "abbr",
        Font = "Font",
        Exemplars = ["a"],
        IcuCollationRules = "&z < a",
    };

    [Theory]
    [InlineData("seh", "seh-Zxxx-x-audio")]
    [InlineData("seh-Latn", "seh-Zxxx-x-audio")]
    [InlineData("pt-BR", "pt-Zxxx-x-audio")]
    [InlineData("seh-fonipa-x-etic", "seh-Zxxx-x-audio")]
    [InlineData("seh-x-north", "seh-Zxxx-x-audio")]
    [InlineData("qaa-x-abc", "qaa-Zxxx-x-abc-audio")]
    [InlineData("qaa-Latn-x-abc-north", "qaa-Zxxx-x-abc-audio")]
    // written forms and dialects share one
    [InlineData("seh,seh-fonipa,seh-Arab", "seh-Zxxx-x-audio")]
    [InlineData("seh,pt,qaa-x-abc,qaa-x-def", "seh-Zxxx-x-audio,pt-Zxxx-x-audio,qaa-Zxxx-x-abc-audio,qaa-Zxxx-x-def-audio")]
    // already there
    [InlineData("seh,seh-Zxxx-x-audio", "")]
    [InlineData("seh,SEH-zxxx-x-audio", "")]
    [InlineData("seh,seh-Zxxx-MZ-x-north-audio", "")]
    [InlineData("qaa-x-abc,qaa-Zxxx-x-abc-audio", "")]
    [InlineData("qaa-x-abc,qaa-Zxxx-x-def-audio", "qaa-Zxxx-x-abc-audio")]
    public void FindMissing_GivesEachLanguageOne(string vernacular, string expected)
    {
        var missing = AudioWritingSystems.FindMissing(new WritingSystems { Vernacular = [.. vernacular.Split(',').Select(ws => Ws(ws))] });

        string.Join(",", missing.Select(ws => ws.WsId.Code)).Should().Be(expected);
        missing.Should().OnlyContain(ws => ws.IsAudio && ws.Type == WritingSystemType.Vernacular);
    }

    [Fact]
    public void FindMissing_CopiesTheFirstWrittenForm()
    {
        var missing = AudioWritingSystems.FindMissing(new WritingSystems { Vernacular = [Ws("seh", name: "Sena"), Ws("seh-fonipa", name: "Other")] });

        var audio = missing.Should().ContainSingle().Subject;
        (audio.Name, audio.Abbreviation, audio.Font).Should().Be(("Sena", "abbr", "Font"));
        audio.Exemplars.Should().BeEmpty();
        audio.IcuCollationRules.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("qaa-x-abc")]
    // FwData leaves out a name only if it is the writing system's own code
    public void FindMissing_NamesANamelessLanguageByItsOwnCode(string name)
    {
        var nameless = Ws("qaa-x-abc", name: name);
        nameless.Abbreviation = "";

        var audio = AudioWritingSystems.FindMissing(new WritingSystems { Vernacular = [nameless] }).Should().ContainSingle().Subject;

        (audio.Name, audio.Abbreviation).Should().Be(("qaa-Zxxx-x-abc-audio", "qaa-x-abc"));
    }

    [Fact]
    public void FindMissing_TakesTheDetailsOfAnAnalysisOneWithTheSameId()
    {
        var missing = AudioWritingSystems.FindMissing(new WritingSystems
        {
            Vernacular = [Ws("seh", name: "Sena")],
            Analysis = [Ws("en", WritingSystemType.Analysis), Ws("seh-Zxxx-x-audio", WritingSystemType.Analysis, "Spoken Sena")],
        });

        missing.Should().ContainSingle().Which.Name.Should().Be("Spoken Sena");
    }
}
