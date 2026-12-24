using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests;

public class LcmClassNamesTests
{
    [Fact]
    public void EveryClassOfTheModelIsKnownBeforeAProjectLoads()
    {
        ProjectLoader.Init();

        LcmClassNames.Known.Should().NotBeNull("liblcm changed how it keeps class names, so check whether this workaround is still needed");
        var known = LcmClassNames.Known!.Keys.ToHashSet();
        using var services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false)
            .PostConfigure<FwDataBridgeConfig>(config => config.TemplatesFolder = Path.GetFullPath("Templates"))
            .BuildServiceProvider();
        var folder = services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(folder);
        var project = new FwDataProject($"class-names_{Guid.NewGuid()}", folder);
        try
        {
            using var cache = services.GetRequiredService<IProjectLoader>().NewProject(project, "en", "en");
            var model = cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
            var classes = model.GetClassIds().Where(id => !model.GetAbstract(id)).Select(model.GetClassName);
            known.Should().Contain(classes);
            // a name that liblcm still adds itself could be added by two projects at once
            LcmClassNames.Known.Keys.Should().BeEquivalentTo(known);
        }
        finally
        {
            if (Directory.Exists(project.ProjectFolder)) Directory.Delete(project.ProjectFolder, true);
        }
    }
}
