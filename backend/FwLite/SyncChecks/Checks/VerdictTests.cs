namespace SyncChecks.Checks;

public class VerdictTests
{
    private const string Scenario = "scenario";
    private static readonly Finding Found = new(FindingKind.Damaged, "LexSense.Gloss", 2);

    private static KnownFailure Known(Finding finding, string scenario = Scenario) =>
        new(finding.Kind, finding.Subject, "#1", "situation") { Scenarios = new Dictionary<string, int> { [scenario] = finding.Count } };

    [Fact]
    public void ListedFinding_Passes() => Verdict.Problems(Scenario, [Found], [Known(Found)]).Should().BeEmpty();

    [Fact]
    public void UnlistedFinding_Fails() => Verdict.Problems(Scenario, [Found], []).Should().ContainSingle();

    [Fact]
    public void FindingListedForAnotherScenario_Fails() =>
        Verdict.Problems(Scenario, [Found], [Known(Found, "other")]).Should().ContainSingle();

    [Fact]
    public void ListedFindingThatIsGone_Fails() => Verdict.Problems(Scenario, [], [Known(Found)]).Should().ContainSingle();

    [Fact]
    public void AnotherCount_Fails() => Verdict.Problems(Scenario, [Found with { Count = 3 }], [Known(Found)]).Should().HaveCount(2);

    [Fact]
    public void NewFindingBesideAListedOne_Fails() =>
        Verdict.Problems(Scenario, [Found, new(FindingKind.Damaged, "LexSense.Definition")], [Known(Found)]).Should().ContainSingle();

    [Fact]
    public void NothingToActOn_FailsEvenWhenListed()
    {
        var nothing = new Finding(FindingKind.NothingToActOn, "");
        Verdict.Problems(Scenario, [nothing], [Known(nothing)]).Should().NotBeEmpty();
    }
}
