using System.Text.Json;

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

    private record Project(string Name, string[] WritingSystems, string[] Missing);
    private record Cases(Dictionary<string, string> SpokenForms, Dictionary<string, string> AudioIds, Project[] Projects);

    // The viewer reads the same file, so both rules stay the same
    private static readonly Cases Shared = JsonSerializer.Deserialize<Cases>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AudioWritingSystemCases.json")), JsonSerializerOptions.Web)!;

    public static IEnumerable<object[]> SpokenForms => Shared.SpokenForms.Select(pair => new object[] { pair.Key, pair.Value });
    public static IEnumerable<object[]> AudioIds => Shared.AudioIds.Select(pair => new object[] { pair.Key, pair.Value });
    public static TheoryData<string> Projects => new(Shared.Projects.Select(project => project.Name));

    [Theory]
    [MemberData(nameof(SpokenForms))]
    public void SpokenForm(string wsId, string expected) => AudioWritingSystems.SpokenForm(wsId).Should().Be(expected);

    [Theory]
    [MemberData(nameof(AudioIds))]
    public void AudioIdFor(string text, string expected) => AudioWritingSystems.AudioIdFor(text)!.Value.Code.Should().Be(expected);

    [Theory]
    [MemberData(nameof(Projects))]
    public void FindMissing_OffersOneForEachTextWithout(string name)
    {
        var project = Shared.Projects.Single(project => project.Name == name);
        WritingSystem[] vernacular = [.. project.WritingSystems.Select(ws => Ws(ws))];

        var missing = AudioWritingSystems.FindMissing(new WritingSystems { Vernacular = vernacular });

        missing.Select(ws => ws.WsId.Code).Should().Equal(project.Missing);
        missing.Should().OnlyContain(ws => ws.IsAudio && ws.Type == WritingSystemType.Vernacular);
        AudioWritingSystems.FindMissing(new WritingSystems { Vernacular = [.. vernacular, .. missing] }).Should().BeEmpty();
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

    [Fact]
    public void FindMissing_CopiesTheOrdinaryTextThoughIpaComesFirst()
    {
        var missing = AudioWritingSystems.FindMissing(new WritingSystems { Vernacular = [Ws("seh-fonipa", name: "IPA"), Ws("seh", name: "Sena")] });

        missing.Should().ContainSingle().Which.Name.Should().Be("Sena");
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
