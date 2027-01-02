using SyncChecks.Checks;

namespace SyncChecks.FlexJudge;

/// <summary>Something that FieldWorks' own code finds wrong with a project.</summary>
/// <param name="Rule">The judge and the rule it applied. Never project content, because it ends up in public CI logs.</param>
/// <param name="About">What it is about, usually ids. It can quote the project.</param>
public record Complaint(string Rule, string About)
{
    /// <summary>Real projects have faults of their own, so only what wasn't there before counts.</summary>
    public static IReadOnlyList<Complaint> New(IReadOnlyList<Complaint> before, IReadOnlyList<Complaint> after)
    {
        var known = before.CountBy(c => c).ToDictionary();
        return
        [
            .. after.CountBy(c => c).SelectMany(c => Enumerable.Repeat(c.Key, Math.Max(0, c.Value - known.GetValueOrDefault(c.Key)))),
        ];
    }

    public Finding ToFinding() => new(FindingKind.RejectedByFlex, Rule);
}
