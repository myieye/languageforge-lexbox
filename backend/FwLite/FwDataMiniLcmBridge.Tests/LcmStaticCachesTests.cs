using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests;

public class LcmStaticCachesTests
{
    [Fact]
    public void EveryClassOfTheModelIsCachedBeforeAProjectLoads()
    {
        ProjectLoader.Init();

        const string changed = "liblcm changed how it caches this, so check whether this workaround is still needed";
        LcmStaticCaches.ClassNames.Should().NotBeNull(changed);
        LcmStaticCaches.FactoryTypes.Should().NotBeNull(changed);
        var classNames = LcmStaticCaches.ClassNames!.Keys.ToHashSet();
        var factoryTypes = LcmStaticCaches.FactoryTypes!.ToDictionary();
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
            var classIds = model.GetClassIds().Where(id => !model.GetAbstract(id)).ToArray();
            classNames.Should().Contain(classIds.Select(model.GetClassName));
            foreach (var id in classIds.Where(id => typeof(LcmCache).Assembly.GetType($"SIL.LCModel.I{model.GetClassName(id)}Factory") is not null))
                factoryTypes.Should().ContainKey(id).WhoseValue.Name.Should().Be($"I{model.GetClassName(id)}Factory");
            // anything that liblcm still adds itself could be added by two projects at once
            LcmStaticCaches.ClassNames.Keys.Should().BeEquivalentTo(classNames);
            LcmStaticCaches.FactoryTypes.Keys.Should().BeEquivalentTo(factoryTypes.Keys);
        }
        finally
        {
            if (Directory.Exists(project.ProjectFolder)) Directory.Delete(project.ProjectFolder, true);
        }
    }
}
