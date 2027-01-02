using System.Runtime.CompilerServices;
using SyncChecks.Checks;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>Each test makes one edit and names all that syncing it may change, see <see cref="ScenarioRunner"/>.</summary>
public abstract class FootprintTests(ITestOutputHelper output)
{
    /// <param name="createScenario">Gets the FLEx project's files, to find something suitable to edit</param>
    /// <param name="repeatsMerges">Whether the sync repeats merges made in FLEx in FwLite</param>
    protected async Task Check(SyncedProject project, Func<RawProject, Scenario> createScenario, [CallerMemberName] string name = "", bool? repeatsMerges = null)
    {
        var findings = await new ScenarioRunner(project, createScenario, output.WriteLine, repeatsMerges).Run();
        AssertOnlyKnownFailures(findings, name);
    }

    protected void AssertOnlyKnownFailures(IReadOnlyList<Finding> findings, string name)
    {
        output.WriteLine($"Findings: {string.Join("; ", findings)}");
        Verdict.AssertOnlyKnownFailures($"{GetType().Name}.{name}", findings, FootprintKnownFailures.All);
    }
}
