using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;

namespace SyncChecks.Replay;

public static class SortingRules
{
    /// <summary>
    /// In how many writing systems the sync had to replace FwLite's sorting rules with those of the FLEx project.
    /// Zero if one of them has other rules than FLEx after it, so that the changes are reported.
    /// </summary>
    public static int TakenBack(ProjectSnapshot before, SyncStepResult sync)
    {
        var (old, flex, fwLite) = (Of(before), Of(sync.FlexRead), Of(sync.FwLiteRead));
        if (flex.Any(ws => fwLite.GetValueOrDefault(ws.Key) != ws.Value)) return 0;
        return flex.Count(ws => old.TryGetValue(ws.Key, out var rules) && rules != ws.Value);
    }

    // Sync leaves out those of audio, which nothing uses
    private static Dictionary<(WritingSystemType, WritingSystemId), (string?, string?)> Of(ProjectSnapshot project) =>
        project.WritingSystems.Vernacular.Concat(project.WritingSystems.Analysis).Where(ws => !ws.IsAudio)
            .ToDictionary(ws => (ws.Type, ws.WsId), ws => (ws.IcuCollationRules, ws.SystemCollationLocale));
}
