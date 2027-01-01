using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FwLiteProjectSync.Tests;

public class ImportedProjectTests
{
    [Fact]
    public async Task AnImportedProjectIsNotListedUntilItIsComplete()
    {
        const string folder = nameof(ImportedProjectTests);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        await using var services = new ServiceCollection().AddSyncServices(folder).BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var crdtPath = Directory.CreateDirectory(services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.ProjectPath).FullName;
        var fwDataPath = Directory.CreateDirectory(services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder).FullName;
        var fwDataProject = new FwDataProject("imported", fwDataPath);
        scope.ServiceProvider.GetRequiredService<IProjectLoader>().NewProject(fwDataProject, "en", "en");
        var projects = services.GetRequiredService<CrdtProjectsService>();

        var (existed, listed) = (false, false);
        var import = Task.Run(() => scope.ServiceProvider.GetRequiredService<MiniLcmImport>().Import(fwDataProject));
        while (!import.IsCompleted)
        {
            // the files and the list can't be read at once, so this only counts if the marker is there before and after
            var unfinished = IsUnfinished();
            var (exists, isListed) = (File.Exists(Path.Combine(crdtPath, "imported.sqlite")), projects.ListProjects().Any());
            if (unfinished && IsUnfinished()) (existed, listed) = (existed || exists, listed || isListed);
            await Task.Delay(5);
        }
        await import;

        existed.Should().BeTrue();
        listed.Should().BeFalse();
        IsUnfinished().Should().BeFalse();
        projects.ListProjects().Should().ContainSingle();

        bool IsUnfinished() => File.Exists(Path.Combine(crdtPath, "imported.sqlite.unfinished"));
    }
}
