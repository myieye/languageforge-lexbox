using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.Replay;

public class SortingRulesTests
{
    private static ProjectSnapshot Project(string? rules, string code = "de") => ProjectSnapshot.Empty with
    {
        WritingSystems = new WritingSystems
        {
            Vernacular = [new WritingSystem { Id = Guid.Empty, Type = WritingSystemType.Vernacular, WsId = code, Name = "", Abbreviation = "", Font = "", IcuCollationRules = rules }],
            Analysis = [],
        },
    };

    private static (string[] Findings, int TakenBack) Judge(ProjectSnapshot before, ProjectSnapshot flex, ProjectSnapshot fwLite, int stored)
    {
        var files = new RawProject(new Dictionary<string, RawObject>());
        var findings = SortingRules.Judge(before, new(files, files, flex, fwLite, new Dictionary<string, int> { [FwLiteProject.SortingRulesChange] = stored }, []), out var takenBack);
        return ([.. findings.Select(f => f.ToString())], takenBack);
    }

    [Fact]
    public void TheRulesOfTheOlderProject_AreTakenOver() =>
        Judge(Project("&b < a"), Project(null), Project(null), 1).Should().BeEquivalentTo((Array.Empty<string>(), 1));

    [Fact]
    public void RulesThatStayDifferent_AreAFinding() =>
        Judge(Project("&b < a"), Project(null), Project("&b < a"), 0).Findings.Should().Equal("SidesDiffer: WritingSystems, sorting rules x1");

    [Fact]
    public void AChangeThatNobodyNeeded_IsAFinding() =>
        Judge(Project("&b < a"), Project("&b < a"), Project("&b < a"), 1).Findings.Should().Equal("Echo: Backward, jsonPatch:WritingSystem (sorting rules) x1");

    [Fact]
    public void TheRulesOfAudio_DoNotCount() =>
        Judge(Project("&b < a", "de-Zxxx-x-audio"), Project(null, "de-Zxxx-x-audio"), Project("&b < a", "de-Zxxx-x-audio"), 0).Should().BeEquivalentTo((Array.Empty<string>(), 0));
}
