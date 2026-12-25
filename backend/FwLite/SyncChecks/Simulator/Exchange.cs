using System.Text.Json;
using LcmCrdt;
using MiniLcm.Models;
using SIL.Harmony.Core;
using SyncChecks.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace SyncChecks.Simulator;

// The same file is in a build from before custom fields, so that an old server or app can go on where a new one stopped, and the other way round
public sealed partial class Simulation
{
    /// <summary>Where the two builds leave their files for each other</summary>
    public static string? ExchangeFolder => Environment.GetEnvironmentVariable("SYNC_CHECKS_EXCHANGE");

    /// <summary>The server and the devices have to be closed, or they still write</summary>
    public async Task Export(params string[] devices)
    {
        foreach (var user in _fwLiteUsers) await user.DisposeAsync();
        _fwLiteUsers.Clear();
        await Server.DisposeAsync();
        var folder = ExchangeFolder!;
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "commits.json"), JsonSerializer.Serialize(Lexbox.Commits, JsonSerializerOptions.Web));
        ProjectFiles.Copy(ServerStorage, Path.Combine(folder, "server"));
        ProjectFiles.Copy(HgHub.RepositoryFolder(SimulatedProject.Code), Path.Combine(folder, "hub"));
        foreach (var device in devices) ProjectFiles.Copy(Path.Combine(_folder, device), Path.Combine(folder, "device-" + device));
        await StartServer();
    }

    public static async Task<Simulation> Import()
    {
        var folder = ExchangeFolder!;
        var commits = JsonSerializer.Deserialize<ServerCommit[]>(await File.ReadAllTextAsync(Path.Combine(folder, "commits.json")), JsonSerializerOptions.Web)!;
        var simulation = new Simulation(Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N")), await LexboxHub.Start(commits), new DeviceClock());
        ProjectFiles.Copy(Path.Combine(folder, "hub"), simulation.HgHub.RepositoryFolder(SimulatedProject.Code));
        ProjectFiles.Copy(Path.Combine(folder, "server"), simulation.ServerStorage);
        await simulation.StartServer();
        return simulation;
    }

    public async Task<FwLiteUser> ImportDevice(string name)
    {
        ProjectFiles.Copy(Path.Combine(ExchangeFolder!, "device-" + name), Path.Combine(_folder, name));
        var user = await FwLiteUser.Open(Path.Combine(_folder, name), Lexbox, new DeviceClock());
        _fwLiteUsers.Add(user);
        return user;
    }
}

public sealed partial class FwLiteUser
{
    public static async Task<FwLiteUser> Open(string folder, LexboxHub lexbox, DeviceClock clock)
    {
        var user = new FwLiteUser(folder, lexbox, clock);
        user._project = user._app.ServiceProvider.GetRequiredService<CrdtProjectsService>().GetProject(SimulatedProject.Code)!;
        await user.OpenProject();
        return user;
    }
}
