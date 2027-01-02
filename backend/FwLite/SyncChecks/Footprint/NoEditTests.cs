using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>Without edits, sync has nothing to do. FLEx data that is new to it must reach FwLite and stay as it is in FLEx.</summary>
public class NoEditTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string Homographs = "homographs with the same number";

    private static readonly Scenario NoEdit = new() { Edited = null };

    [Fact]
    public Task Sena3() => Check(SyncedProject.Sena3, _ => NoEdit);

    [Fact]
    public Task FilledIn() => Check(SyncedProject.FilledIn, _ => NoEdit);

    [Fact]
    public Task Untidy() => Check(SyncedProject.Untidy, _ => NoEdit);

    [Fact]
    public Task FilledIn_AddedAfterTheImport() => Check(SyncedProject.New, _ =>
        new() { InFlex = flex => FilledInProject.AddTo(flex.Cache), Edited = null, Expected = null });

    /// <summary>
    /// Two oddities have a scenario of their own, because the retry goes wrong with them:
    /// <see cref="Homographs_AddedAfterTheImport"/> and <see cref="WritingSystemTests.WritingSystem_AddedInFlex"/>.
    /// </summary>
    [Fact]
    public Task Untidy_AddedAfterTheImport() => Check(SyncedProject.New, _ =>
        Add([.. UntidyProject.Oddities.Keys.Except([.. UntidyProject.OwnScenario, Homographs, "writing system in both lists"])]));

    [Fact]
    public Task Homographs_AddedAfterTheImport() => Check(SyncedProject.New, _ => Add(Homographs));

    public static TheoryData<string> OwnScenario => [.. UntidyProject.OwnScenario];

    [Theory, MemberData(nameof(OwnScenario))]
    public Task Oddity_Imported(string oddity) => Check(SyncedProject.NewWith(oddity), _ => NoEdit, $"{nameof(Oddity_Imported)}({oddity})");

    [Theory, MemberData(nameof(OwnScenario))]
    public Task Oddity_AddedAfterTheImport(string oddity) => Check(SyncedProject.New, _ => Add(oddity), $"{nameof(Oddity_AddedAfterTheImport)}({oddity})");

    private static Scenario Add(params string[] oddities) =>
        new() { InFlex = flex => UntidyProject.AddTo(flex.Cache, oddities), Edited = null, Expected = null };
}
