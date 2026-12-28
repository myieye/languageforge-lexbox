using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using FwDataMiniLcmBridge.Api;
using MiniLcm;
using SyncChecks.Checks;
using SyncChecks.Footprint;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.FlexJudge;

/// <summary>The writes of FwLite that a test compares with FLEx. <see cref="EveryWriteTests"/> makes sure that none is forgotten.</summary>
[AttributeUsage(AttributeTargets.Method)]
public class ComparesAttribute(params string[] writes) : Attribute
{
    public IReadOnlyList<string> Writes => writes;
}

/// <summary>
/// Makes the same edit three times: with the code that FLEx's own screens call, in FwLite on a FieldWorks project, and in FwLite on a synced project, which is then synced.
/// All three must then hold the same, also in what FwLite doesn't know of.
/// </summary>
public abstract class SameEditComparison(ITestOutputHelper output)
{
    /// <summary>Added to the name of a test in the known failures, for what differs when FwLite edits the FieldWorks project itself.</summary>
    public const string FieldWorksProject = " (FieldWorks project)";

    private static readonly bool ShowText = Environment.GetEnvironmentVariable(ScenarioRunner.ShowTextVariable) == "1";

    /// <summary>Set to the current time by both sides, so they are equal if they are this close.</summary>
    private static readonly HashSet<string> Times = ["DateCreated", "DateModified"];
    private static readonly TimeSpan SameTime = TimeSpan.FromMinutes(30);

    /// <param name="inFlex">Makes the edit in FLEx, and returns the same edit for FwLite. FLEx goes first because it gives new entries an id of its own choice.</param>
    /// <param name="first">Is made in FLEx and synced before the edit</param>
    /// <param name="onlyInFieldWorksProject">For edits whose way into a synced project isn't part of the sync</param>
    protected async Task Check(SyncedProject project, Func<ProjectEditor, RawProject, Func<IMiniLcmApi, Task>> inFlex, Action<ProjectEditor>? first = null, bool onlyInFieldWorksProject = false, [CallerMemberName] string name = "")
    {
        await using var workspace = new Workspace();
        await using var flexWorkspace = new Workspace();
        await using var directWorkspace = new Workspace();
        var (fwLite, synced) = await project.CopyTo(workspace);
        if (first is not null)
        {
            await synced.Edit(first);
            await SyncStep.Run(fwLite, synced);
        }
        // Copied only now, so that what the first edit makes has the same ids on all sides
        var (editedInFlex, editedDirectly) = (flexWorkspace.AddCopy(synced), directWorkspace.AddCopy(synced));
        var before = synced.ReadFiles();
        var inFwLite = (IMiniLcmApi _) => Task.CompletedTask;
        await editedInFlex.Edit(flex => inFwLite = inFlex(flex, before));
        var target = editedInFlex.ReadFiles();

        var missing = (GetType().GetMethod(name)!.GetCustomAttribute<ComparesAttribute>()?.Writes ?? []).ToHashSet();
        var problems = new List<string>();
        if (!onlyInFieldWorksProject) problems.AddRange(await Problems("", async () =>
        {
            await inFwLite(WriteRecorder.Wrap(fwLite.UserApi, write => missing.Remove(write)));
            return (await SyncStep.Run(fwLite, synced)).FlexAfter;
        }));
        problems.AddRange(await Problems(FieldWorksProject, async () =>
        {
            using (var api = editedDirectly.Open())
            {
                await inFwLite(WriteRecorder.Wrap(fwLite.UserApiOf(api), write => missing.Remove(write)));
                api.Save();
            }
            await editedDirectly.CloseAndWaitUntilWritten();
            return editedDirectly.ReadFiles();
        }));
        problems.AddRange(missing.Select(write => $"The test says that it compares {write}, but never calls it"));
        if (problems.Count > 0) Assert.Fail(string.Join(Environment.NewLine, problems));

        async Task<IReadOnlyList<string>> Problems(string side, Func<Task<RawProject>> edit)
        {
            var scenario = $"{GetType().Name}.{name}{side}";
            output.WriteLine(scenario);
            IReadOnlyList<Finding> findings;
            try
            {
                findings = Compare(before, target, await edit());
            }
            catch (Exception e)
            {
                output.WriteLine($"{(ShowText ? e : e.GetType().Name)}");
                findings = [CrashFinding.From("Sync", e)];
            }
            output.WriteLine($"Findings: {string.Join("; ", findings)}");
            return [.. Verdict.Problems(scenario, findings, FlexJudgeKnownFailures.All).Select(p => $"{scenario}: {p}")];
        }
    }

    private IReadOnlyList<Finding> Compare(RawProject before, RawProject target, RawProject result)
    {
        var (matched, ambiguous) = NewObjectMatcher.UseTargetIds(before, target, result);
        var (targetObjects, resultObjects) = (NameGrammaticalInfoByContent(target.Objects), NameGrammaticalInfoByContent(matched));
        var findings = ambiguous.Select(c => new Finding(FindingKind.AmbiguousMatch, c)).ToList();
        if (RawChanges.Between(before, target, new HashSet<string>()).Count == 0) findings.Add(new(FindingKind.NothingToActOn, "FLEx"));
        foreach (var id in targetObjects.Keys.Union(resultObjects.Keys).Order(StringComparer.Ordinal))
        {
            var (inFlex, bySync) = (targetObjects.GetValueOrDefault(id), resultObjects.GetValueOrDefault(id));
            if (inFlex is null) Add(bySync!, "(extra)");
            else if (bySync is null) Add(inFlex, "(missing)");
            else
            {
                if (inFlex.OwnerId != bySync.OwnerId) Add(inFlex, "(owner)");
                foreach (var part in inFlex.Parts.Keys.Union(bySync.Parts.Keys))
                {
                    var (expected, found) = (inFlex.Parts.GetValueOrDefault(part), bySync.Parts.GetValueOrDefault(part));
                    // liblcm doesn't date the project in every minute of the hour, see RawComparison
                    if (Times.Contains(part.Property) && (inFlex.Class == "LangProject" || AreAtTheSameTime(expected, found))) continue;
                    var difference = PropertyValue.Compare(expected, found);
                    if (difference is Difference.None or Difference.EmptyVsMissing || IgnoredDifferences.IsIgnored($"{inFlex.Class}.{part.Property}", difference)) continue;
                    Add(inFlex, part.ReportedName, $": '{expected}' in FLEx, '{found}' by sync");
                }
            }
        }
        return Finding.Sum(findings);

        void Add(RawObject obj, string what, string values = "")
        {
            findings.Add(new(FindingKind.DiffersFromFlex, $"{obj.Class}.{what}"));
            output.WriteLine($"{obj.Class}.{what} of {obj.Id}{(ShowText ? values : "")}");
        }
    }

    private static bool AreAtTheSameTime(XElement? x, XElement? y) => TimeOf(x) is { } a && TimeOf(y) is { } b && (a - b).Duration() < SameTime;

    private static DateTime? TimeOf(XElement? date) =>
        DateTime.TryParse(date?.Attribute("val")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time : null;

    /// <summary>
    /// FLEx makes new grammatical info where sync changes the old one. Which object it is matters to nobody, only what it says and who uses it.
    /// So references name its content instead of its id, and the objects themselves are left out.
    /// </summary>
    private static Dictionary<string, RawObject> NameGrammaticalInfoByContent(IReadOnlyDictionary<string, RawObject> objects)
    {
        var contents = objects.Values.Where(o => o.Class.EndsWith("Msa")).ToDictionary(o => o.Id, o => Describe(o.Id));
        var named = new Dictionary<string, RawObject>();
        foreach (var obj in objects.Values.Where(o => !IsInGrammaticalInfo(o)))
            named.Add(obj.Id, obj with { Parts = obj.Parts.ToDictionary(p => p.Key, p => Rename(p.Value)) });
        return named;

        bool IsInGrammaticalInfo(RawObject obj) =>
            contents.ContainsKey(obj.Id) || (obj.OwnerId is not null && objects.TryGetValue(obj.OwnerId, out var owner) && IsInGrammaticalInfo(owner));

        string Describe(string id) => !objects.TryGetValue(id, out var obj) ? "missing" : $"{obj.Class}({string.Join("; ", obj.Parts
            .Where(p => !Times.Contains(p.Key.Property))
            .Select(p => $"{p.Key.Property}{p.Key.WritingSystem}={string.Join(' ', p.Value.DescendantsAndSelf().SelectMany(e => e.Attributes().Where(a => a.Name != "t").Select(a => IsOwned(e) ? Describe(a.Value) : a.Value).Append(e.HasElements ? "" : e.Value)))}")
            .Order(StringComparer.Ordinal))})";

        static bool IsOwned(XElement reference) => reference.Attribute("t")?.Value == "o";

        XElement Rename(XElement value)
        {
            if (!value.Elements("objsur").Any(o => contents.ContainsKey(o.Attribute("guid")!.Value))) return value;
            var copy = new XElement(value);
            foreach (var reference in copy.Elements("objsur").Select(o => o.Attribute("guid")!)) reference.Value = contents.GetValueOrDefault(reference.Value, reference.Value);
            copy.ReplaceNodes(copy.Elements().OrderBy(e => e.Attribute("guid")!.Value, StringComparer.Ordinal).ToArray());
            return copy;
        }
    }
}
