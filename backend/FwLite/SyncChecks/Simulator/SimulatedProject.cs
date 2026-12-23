using System.Diagnostics;
using FwDataMiniLcmBridge;
using FwHeadless.Services;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SyncChecks.Projects;

namespace SyncChecks.Simulator;

/// <summary>
/// The project every simulation starts with: a small real one, plus entries whose contents the tests know.
/// Setting it up takes a while, so each test process does it once and simulations get copies.
/// </summary>
public static class SimulatedProject
{
    public const string Code = "small";
    public const string ModelVersion = "7000072";
    private const string Branch = "7500002." + ModelVersion;
    public static readonly Guid Id = new("5b000000-0000-4000-8000-000000000000");
    private const int EntryCount = 24;
    private const int SensesPerEntry = 3;

    private static Task<string>? _repository;

    public static Guid EntryId(int entry) => new($"e0000000-0000-4000-8000-{entry:D12}");

    public static Guid SenseId(int entry, int sense) => new($"5e000000-0000-4000-8000-{entry:D11}{sense}");

    /// <summary>What the log and the oracle call an object. For the known entries it says which one it is.</summary>
    public static string NameOf(string className, Guid id) =>
        KnownNames.TryGetValue(id, out var known) ? $"{className} {known}" : $"{className} {id}";

    private static readonly Dictionary<Guid, string> KnownNames = Enumerable.Range(0, EntryCount)
        .SelectMany(entry => Enumerable.Range(0, SensesPerEntry).Select(sense => (Id: SenseId(entry, sense), Name: $"{entry}.{sense}")).Prepend((Id: EntryId(entry), Name: $"{entry}")))
        .ToDictionary(known => known.Id, known => known.Name);

    public static async Task AddTo(HgHub hub) => ProjectFiles.Copy(await (_repository ??= CreateRepository()), hub.RepositoryFolder(Code));

    private static async Task<string> CreateRepository()
    {
        // Kept until the process ends
        var folder = Path.Combine(TestData.WorkspacesFolder, $"simulated-project-{Guid.NewGuid():N}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(folder, true);
        var project = new FwDataProject(Code, folder);
        await SendReceiveHelpers.InitRepo(project.ProjectFolder);
        ProjectFiles.Copy(ProjectFiles.SmallProject + "/.", project.ProjectFolder);
        await AddKnownEntries(project);
        RepairLikeAMerge(project);

        // Chorus tells projects apart by their first commit, which has to be on the default branch
        var firstFile = Path.Combine(project.ProjectFolder, "FLExProject.CustomProperties");
        await File.WriteAllTextAsync(firstFile, """
            <?xml version="1.0" encoding="utf-8"?>
            <AdditionalFields/>
            """);
        await SendReceiveHelpers.CommitFile(firstFile, "Create project");
        await SendReceiveHelpers.SwitchBranch(project.ProjectFolder, Branch);

        using var hub = new HgHub(Path.Combine(folder, "hub"));
        await SendReceiveHelpers.InitRepo(hub.RepositoryFolder(Code));
        var result = await SendReceiveHelpers.SendReceive(project, Code, hub.Url, FlexUser.HubLogin);
        if (!result.Success) throw new InvalidOperationException($"Couldn't send the project to the hub: {result.Output}");
        return hub.RepositoryFolder(Code);
    }

    // FLEx Bridge repairs the whole project after a merge. This one has old errors, and their repair would look like damage done by the merge.
    private static void RepairLikeAMerge(FwDataProject project)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, BrokenTool.RepairTool), [project.FilePath]) { RedirectStandardOutput = true, RedirectStandardError = true };
        using var repair = Process.Start(start)!;
        repair.ErrorDataReceived += (_, _) => { };
        repair.BeginErrorReadLine();
        repair.StandardOutput.ReadToEnd();
        repair.WaitForExit();
        File.Delete(Path.ChangeExtension(project.FilePath, ".bak"));
    }

    private static async Task AddKnownEntries(FwDataProject project)
    {
        await using var services = FlexServices.Create();
        await using var scope = services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<FwDataFactory>();
        using (var api = factory.GetFwDataMiniLcmApi(project, saveOnDispose: false))
        {
            for (var entry = 0; entry < EntryCount; entry++) await api.CreateEntry(KnownEntry(entry));
            api.Save();
        }
        await factory.CloseProjectAsync(project);
    }

    private static Entry KnownEntry(int entry) => new()
    {
        Id = EntryId(entry),
        // FLEx's repair takes "entry 1" and "entry 10" for homographs, and numbers them
        LexemeForm = { ["seh"] = $"{entry} entry" },
        Senses = [.. Enumerable.Range(0, SensesPerEntry).Select(sense => new Sense
        {
            Id = SenseId(entry, sense),
            Gloss = { ["en"] = $"gloss {entry}.{sense}", ["pt"] = $"glosa {entry}.{sense}" },
            Definition = { ["en"] = new RichString([
                new RichSpan { Text = "plain ", Ws = "en" },
                new RichSpan { Text = "bold", Ws = "en", Bold = RichTextToggle.On },
                new RichSpan { Text = " end", Ws = "en" },
            ]) },
        })],
    };
}
