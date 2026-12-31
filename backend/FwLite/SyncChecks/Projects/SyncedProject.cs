using SyncChecks.GeneratedProjects;

namespace SyncChecks.Projects;

/// <summary>
/// A FLEx project and the FwLite project imported from it. Each process makes it once,
/// and every scenario starts from a copy, because importing takes longer than all the rest.
/// </summary>
public class SyncedProject(Func<Workspace, Task<FlexProject>> addFlexProject)
{
    /// <summary>About 1500 entries with subsenses, variants, custom fields, allomorphs and shared grammatical info. Two vernacular writing systems.</summary>
    public static SyncedProject Sena3 { get; } = new(async workspace =>
    {
        var history = new ProjectHistory(await SeedProject.Sena3.GetRepository());
        return await workspace.AddFlexProject("sena-3", project => history.CheckOut("tip", project));
    });

    /// <summary>Sena 3, in which <see cref="HiddenData"/> gives some of the words everything that FwLite doesn't show.</summary>
    public static SyncedProject Sena3WithHiddenData { get; } = new(async workspace =>
    {
        var flex = workspace.AddCopy((await Sena3.GetOriginal()).Flex);
        File.Delete(flex.SyncedStatePath);
        var files = flex.ReadFiles();
        await flex.Edit(project => HiddenData.AddTo(project, files));
        return flex;
    });

    public static SyncedProject FilledIn { get; } = new(workspace => workspace.AddGeneratedProject("filled-in",
        FilledInProject.AnalysisWritingSystems, FilledInProject.VernacularWritingSystems, cache => FilledInProject.Fill(cache)));

    /// <summary>A new project with the writing systems of the generated ones and nothing else. FLEx takes long to create a project, so others start from it.</summary>
    public static SyncedProject New { get; } = new(workspace => workspace.AddGeneratedProject("new",
        UntidyProject.AnalysisWritingSystems, UntidyProject.VernacularWritingSystems,
        cache => UntidyProject.Fill(cache, without: [.. UntidyProject.Oddities.Keys])));

    /// <summary>Has every oddity except those that stop or damage a sync all by themselves, see <see cref="UntidyProject.OwnScenario"/>.</summary>
    public static SyncedProject Untidy { get; } = NewWith([.. UntidyProject.Oddities.Keys.Except(UntidyProject.OwnScenario)]);

    /// <summary>Has some of the <see cref="UntidyProject.Oddities"/> before it is imported.</summary>
    public static SyncedProject NewWith(params string[] oddities) => new(async workspace =>
    {
        var flex = workspace.AddCopy((await New.GetOriginal()).Flex);
        File.Delete(flex.SyncedStatePath);
        await flex.Edit(project => UntidyProject.AddTo(project.Cache, oddities));
        return flex;
    });

    private readonly Lock _lock = new();
    private Task<(FwLiteProject FwLite, FlexProject Flex)>? _original;

    public async Task<(FwLiteProject FwLite, FlexProject Flex)> CopyTo(Workspace workspace)
    {
        var original = await GetOriginal();
        return (await workspace.AddCopy(original.FwLite), workspace.AddCopy(original.Flex));
    }

    private Task<(FwLiteProject FwLite, FlexProject Flex)> GetOriginal()
    {
        lock (_lock) return _original ??= Create();
    }

    private async Task<(FwLiteProject FwLite, FlexProject Flex)> Create()
    {
        // Kept until the process ends
        var workspace = new Workspace();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(workspace.Folder, true);
        var flex = await addFlexProject(workspace);
        var fwLite = await workspace.Import(flex, "project");
        // Now, because scenarios that run at the same time share what this reads
        flex.ReadFiles();
        return (fwLite, flex);
    }
}
