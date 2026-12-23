using FwDataMiniLcmBridge.LcmUtils;
using Microsoft.Extensions.DependencyInjection;
using SyncChecks.Projects;

namespace SyncChecks.Simulator;

/// <summary>One project, the servers it is kept on, and the people who work on it.</summary>
public sealed class Simulation : IAsyncDisposable
{
    private readonly string _folder;
    private readonly ServiceProvider _flexServices = FlexServices.Create();

    private Simulation(string folder)
    {
        _folder = folder;
        HgHub = new HgHub(Path.Combine(folder, "hg"));
    }

    public HgHub HgHub { get; }

    public static async Task<Simulation> Start()
    {
        var simulation = new Simulation(Path.Combine(TestData.WorkspacesFolder, Guid.NewGuid().ToString("N")));
        await SimulatedProject.AddTo(simulation.HgHub);
        return simulation;
    }

    public async Task<FlexUser> AddFlexUser(string name)
    {
        var user = new FlexUser(name, Path.Combine(_folder, name), HgHub, _flexServices.GetRequiredService<IProjectLoader>());
        await user.Clone();
        return user;
    }

    public NewClone ReadHub() => HgHub.ReadNewClone(SimulatedProject.Code);

    public async ValueTask DisposeAsync()
    {
        await _flexServices.DisposeAsync();
        HgHub.Dispose();
        if (Environment.GetEnvironmentVariable(TestData.KeepWorkspacesVariable) != "1") Directory.Delete(_folder, true);
    }
}
