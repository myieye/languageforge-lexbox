using System.Reflection;
using LcmCrdt.Project;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SIL.Harmony;
using SIL.Harmony.Config;

namespace LcmCrdt.Tests.Project;

public class StandardVariantTypesTests
{
    private static readonly Guid Past = CanonicalVariantTypes.All.Single(t => t.Name["en"] == "Past").Id;

    private static async Task Add(MiniLcmApiFixture device)
    {
        await using var dbContext = await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await StandardVariantTypes.AddIfNeverThere(dbContext, device.DataModel, device.GetService<IOptions<HarmonyConfig>>().Value.JsonSerializerOptions);
    }

    private static async Task<Guid[]> Types(MiniLcmApiFixture device) => await device.Api.GetVariantTypes().Select(t => t.Id).ToArrayAsync();
    private static Guid[] AllBut(params Guid[] ids) => [.. CanonicalVariantTypes.All.Select(t => t.Id).Except(ids)];
    private static Task<int> CommitCount(MiniLcmApiFixture device) => device.DbContext.Set<Commit>().CountAsync();

    /// <summary>Each device may do it before it hears of the other, and someone may delete a type in between</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnTwoDevices_TheTypesAreThereOnceAndADeletedOneStaysDeleted(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        await devices.Sync();
        await Add(devices.First);
        (await devices.First.Api.GetVariantTypes().ToArrayAsync()).Should().BeEquivalentTo(CanonicalVariantTypes.All);
        await devices.First.Api.DeleteVariantType(Past);
        await Add(devices.Second);
        await devices.Second.Api.CreateEntry(new() { LexemeForm = { { "en", "work after it" } } });

        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(Types, AllBut(Past));
        (await CommitCount(devices.First)).Should().Be(await CommitCount(devices.Second));
    }

    /// <summary>Sync takes a client's latest commit to mean that all its older ones are known, and the commit has an old date</summary>
    [Fact]
    public async Task ADeviceThatAlreadySynced_StillGetsThem()
    {
        await using var devices = await TwoDevices.Create();
        await devices.First.Api.CreateEntry(new() { LexemeForm = { { "en", "newer than the date of the types" } } });
        await devices.Sync();

        await Add(devices.First);
        await devices.Sync();

        await devices.ShouldBothHave(Types, AllBut());
    }

    [Fact]
    public async Task SeveralCallsAtOnce_AddThemOnce()
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        var before = await CommitCount(device);

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => Add(device))));

        (await Types(device)).Should().BeEquivalentTo(AllBut());
        (await CommitCount(device)).Should().Be(before + 1);
    }

    [Fact]
    public async Task DeletedTypes_DontComeBack()
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        await Add(device);
        foreach (var id in AllBut()) await device.Api.DeleteVariantType(id);

        await Add(device);

        (await Types(device)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("server")]
    [InlineData("FieldWorks")]
    public async Task AProjectWithAServerOrFieldWorks_GetsNone(string with)
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        if (with == "server")
            await device.DbContext.ProjectData.ExecuteUpdateAsync(p => p.SetProperty(d => d.OriginDomain, "https://lexbox.test"));
        else
            await device.DbContext.ProjectData.ExecuteUpdateAsync(p => p.SetProperty(d => d.FwProjectId, Guid.NewGuid()));

        await Add(device);

        (await Types(device)).Should().BeEmpty();
    }

    [Fact]
    public async Task OpeningAProjectFromBeforeVariants_AddsThem()
    {
        var code = $"standard-variant-types-{Guid.NewGuid():N}";
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Services.AddTestLcmCrdtClient();
        using var host = builder.Build();
        CrdtProject project;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            project = await scope.ServiceProvider.GetRequiredService<CrdtProjectsService>().CreateProject(new(code, code, Path: ""));
            var api = await scope.ServiceProvider.OpenCrdtProject(project);
            await api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", "Main" } } });
            (await api.GetVariantTypes().CountAsync()).Should().Be(0, "a new project without a template is empty");
        }

        ForgetThatItWasOpened(project);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var api = await scope.ServiceProvider.OpenCrdtProject(project);
            (await api.GetVariantTypes().ToArrayAsync()).Should().BeEquivalentTo(CanonicalVariantTypes.All);
            await using var dbContext = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
            await dbContext.Database.EnsureDeletedAsync();
        }
    }

    // As after a restart of the app: a project is only migrated the first time it is opened
    private static void ForgetThatItWasOpened(CrdtProject project)
    {
        var field = typeof(CurrentProjectService).GetField("MigrationTasks", BindingFlags.NonPublic | BindingFlags.Static)!;
        ((System.Collections.IDictionary)field.GetValue(null)!).Remove(project.DbPath);
    }
}
