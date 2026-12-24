using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using SyncChecks.Projects;

namespace SyncChecks.FlexJudge;

/// <summary>Lets FieldWorks' own code decide whether a project is all right. Each judge gets a copy, because each of them changes the project.</summary>
public static class FlexJudges
{
    public static async Task<IReadOnlyList<Complaint>> Judge(Workspace workspace, FlexProject flex, FwLiteProject fwLite)
    {
        var snapshot = await fwLite.Read();
        var judges = new (string Name, Func<FwDataProject, IReadOnlyList<Complaint>> Judge)[]
        {
            ("repair tool", RepairTool.Judge),
            ("FLEx Bridge", FlexBridge.Judge),
            ("liblcm", copy =>
            {
                using var cache = workspace.OpenCache(copy);
                return LiblcmRules.Judge(cache, snapshot);
            }),
        };
        var complaints = await Task.WhenAll(judges.Select(judge => Task.Run(() =>
        {
            var copy = CopyFiles(workspace, flex);
            try
            {
                return judge.Judge(copy);
            }
            // They do on some broken projects, and so would FLEx
            catch (Exception e)
            {
                return [new Complaint($"{judge.Name}{Crashed}: {e.GetBaseException().GetType().Name}", $"{e}")];
            }
        })));
        return [.. complaints.SelectMany(c => c)];
    }

    /// <summary>In the rule of the complaint that takes the place of all the others a judge would have had.</summary>
    public const string Crashed = " crashed";

    // Without media files, which no judge looks at
    private static FwDataProject CopyFiles(Workspace workspace, FlexProject flex)
    {
        var copy = new FwDataProject(flex.Project.Name, Path.Combine(workspace.Folder, "judged", Guid.NewGuid().ToString("N")));
        foreach (var file in Directory.EnumerateFiles(flex.Project.ProjectFolder, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(flex.Project.ProjectFolder, file);
            if (name.StartsWith("LinkedFiles") || Path.GetExtension(name) is ".lock" or ".bak") continue;
            var target = Path.Combine(copy.ProjectFolder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        return copy;
    }
}
