using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.Projects;

namespace SyncChecks.Replay;

/// <summary>
/// FwLite can't edit sorting rules, so sync doesn't bring them to FLEx. FwLite has to take over those of the FLEx project it is synced with, also when they are older.
/// </summary>
public static class SortingRules
{
    /// <param name="before">FwLite before the sync</param>
    /// <param name="takenBack">In how many writing systems the sync had to replace the rules in FwLite</param>
    public static IEnumerable<Finding> Judge(ProjectSnapshot before, SyncStepResult sync, out int takenBack)
    {
        var (old, flex, fwLite) = (Of(before), Of(sync.FlexRead), Of(sync.FwLiteRead));
        var different = flex.Count(ws => fwLite.TryGetValue(ws.Key, out var rules) && rules != ws.Value);
        takenBack = flex.Count(ws => old.TryGetValue(ws.Key, out var rules) && rules != ws.Value);
        var stored = sync.StoredChanges.GetValueOrDefault(FwLiteProject.SortingRulesChange);
        List<Finding> findings = [];
        if (different > 0) findings.Add(new(FindingKind.SidesDiffer, "WritingSystems, sorting rules", different));
        if (stored > takenBack) findings.Add(new(FindingKind.Echo, $"Backward, {FwLiteProject.SortingRulesChange}", stored - takenBack));
        return findings;
    }

    // Sync leaves out those of audio, which nothing uses
    private static Dictionary<(WritingSystemType, WritingSystemId), (string?, string?)> Of(ProjectSnapshot project) =>
        project.WritingSystems.Vernacular.Concat(project.WritingSystems.Analysis).Where(ws => !ws.IsAudio)
            .ToDictionary(ws => (ws.Type, ws.WsId), ws => (ws.IcuCollationRules, ws.SystemCollationLocale));
}
