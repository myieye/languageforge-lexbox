using System.Diagnostics;
using System.Runtime.CompilerServices;
using SyncChecks.Checks;
using SyncChecks.Footprint;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.FlexJudge;

/// <summary>
/// Makes every kind of edit in FwLite, and asks FieldWorks' own code after each sync whether something is wrong with the project now.
/// Only that: other problems of the same syncs are for the other checks to find.
/// </summary>
public abstract class FlexJudgeTests(ITestOutputHelper output)
{
    private static readonly bool ShowText = Environment.GetEnvironmentVariable(ScenarioRunner.ShowTextVariable) == "1";

    /// <summary>What FwLite supports but these edits don't change in FLEx, each with the reason.</summary>
    private static readonly Dictionary<string, string> NotEdited = new()
    {
        ["CmTranslation.(owner)"] = "Sync refuses to move a translation",
        ["MoStemAllomorph.(owner)"] = MovedLexemeForm,
        ["MoAffixAllomorph.(owner)"] = MovedLexemeForm,
    };

    private const string MovedLexemeForm = "Only FLEx can move a form to another entry, by merging the two";

    protected async Task<IReadOnlyList<string>> Check(SyncedProject project, bool canAddPublications = true, bool judgeChanges = true, [CallerMemberName] string name = "")
    {
        await using var workspace = new Workspace();
        var (fwLite, flex) = await project.CopyTo(workspace);
        var findings = new List<Finding>();
        var changed = new HashSet<string>();
        var judging = new Stopwatch();
        var before = await Judge();
        Log("Before any edit", before);
        // It couldn't tell what sync does to the project either
        before.Where(c => c.Rule.Contains(FlexJudges.Crashed)).Should().BeEmpty("every judge has to cope with the project as it was");

        foreach (var (step, edit) in EveryEdit.Steps(canAddPublications))
        {
            IReadOnlyList<Complaint>? after;
            try
            {
                await edit(fwLite.UserApi);
                var sync = await SyncStep.Run(fwLite, flex);
                changed.UnionWith(RawChanges.Between(sync.FlexBefore, sync.FlexAfter, new HashSet<string>()).Select(c => c.SubjectWithoutWritingSystem.Split(" (")[0]));
                // Judging takes longest, so what is moved is judged together with what is deleted.
                // What is created can't wait: the next sync corrects some of it.
                after = step == "Move" || (step == "Change" && !judgeChanges) ? null : await Judge();
            }
            catch (Exception e)
            {
                output.WriteLine($"{step}: {(ShowText ? e : e.GetType().Name)}");
                findings.Add(CrashFinding.From(step, e));
                break;
            }
            if (after is null) continue;
            var complaints = Complaint.New(before, after);
            Log(step, complaints);
            findings.AddRange(complaints.Select(c => c.ToFinding() with { Subject = $"{step}, {c.Rule}" }));
            before = after;
        }

        var summed = Finding.Sum(findings);
        output.WriteLine($"Judging took {judging.Elapsed.TotalSeconds:F0} s");
        output.WriteLine($"Findings: {string.Join("; ", summed)}");
        var notEdited = FwLiteSupport.SupportedSubjects.Except(changed).Order().ToArray();
        output.WriteLine($"Not edited: {string.Join(", ", notEdited)}");
        Verdict.AssertOnlyKnownFailures($"{GetType().Name}.{name}", summed, FlexJudgeKnownFailures.All);
        return notEdited;

        async Task<IReadOnlyList<Complaint>> Judge()
        {
            judging.Start();
            var complaints = await FlexJudges.Judge(workspace, flex, fwLite);
            judging.Stop();
            return complaints;
        }
    }

    protected static void AssertEverythingEdited(IReadOnlyList<string> notEdited) => notEdited.Should().BeEquivalentTo(NotEdited.Keys);

    private void Log(string title, IReadOnlyList<Complaint> complaints)
    {
        output.WriteLine($"{title}: {(complaints.Count == 0 ? "no complaint" : "")}");
        foreach (var rule in complaints.GroupBy(c => c.Rule))
        {
            output.WriteLine($"  {rule.Key} x{rule.Count()}");
            if (ShowText) foreach (var complaint in rule.Take(8)) output.WriteLine($"    {complaint.About}");
        }
    }
}

public class FlexJudgeGeneratedTests(ITestOutputHelper output) : FlexJudgeTests(output)
{
    [Fact]
    public async Task Untidy() => AssertEverythingEdited(await Check(SyncedProject.Untidy));

    [Fact]
    // Its entries are left out of an item below a publication. liblcm then throws when anyone adds a publication.
    public Task FilledIn() => Check(SyncedProject.FilledIn, canAddPublications: false);
}

public class FlexJudgeSena3Tests(ITestOutputHelper output) : FlexJudgeTests(output)
{
    // Judging this project takes several times as long, so its changed entries are judged after the last step only
    [Fact]
    public Task Sena3() => Check(SyncedProject.Sena3, judgeChanges: false);
}
