using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Project;

public class StandardVariantTypesTests
{
    private static readonly Guid Past = CanonicalVariantTypes.All.Single(t => t.Name["en"] == "Past").Id;
    private static readonly Guid Plural = CanonicalVariantTypes.All.Single(t => t.Name["en"] == "Plural").Id;

    private static async Task<MiniLcmApiFixture> Device()
    {
        var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        return device;
    }

    private static async Task<Guid[]> Types(MiniLcmApiFixture device) => await device.Api.GetVariantTypes().Select(t => t.Id).ToArrayAsync();
    private static Guid[] AllBut(params Guid[] ids) => [.. CanonicalVariantTypes.All.Select(t => t.Id).Except(ids)];
    private static Task<Commit[]> Commits(MiniLcmApiFixture device) => device.DbContext.Set<Commit>().AsNoTracking().DefaultOrder().ToArrayAsync();
    private static Task<int> StoredTypes(MiniLcmApiFixture device) => device.DbContext.Set<VariantType>().CountAsync();

    private static Task<Entry> CreateEntry(MiniLcmApiFixture device, string word) =>
        device.Api.CreateEntry(new() { LexemeForm = { { "en", word } } });

    private static async Task<Variant> CreateLink(MiniLcmApiFixture device, params Guid[] types)
    {
        return await device.Api.CreateVariant(Variant.FromEntries(await CreateEntry(device, "variant"), await CreateEntry(device, "main")) with
        {
            Types = [.. types.Select(t => new VariantTypeRef { Id = t })]
        });
    }

    /// <summary>An app from before variants can't sync anymore once it gets the first of their changes</summary>
    [Fact]
    public async Task Reading_ShowsThemWithoutStoringAnything()
    {
        await using var device = await Device();
        await CreateEntry(device, "word");
        var before = await Commits(device);

        (await device.Api.GetVariantTypes().ToArrayAsync()).Should().BeEquivalentTo(CanonicalVariantTypes.All, options => options.WithStrictOrdering());
        (await device.Api.GetVariantType(Past))!.Name["en"].Should().Be("Past");
        (await device.Api.GetVariantType(Guid.NewGuid())).Should().BeNull();
        (await device.Api.GetVariantTypes().FirstAsync()).Name["en"] = "changed by the caller";

        CanonicalVariantTypes.All[0].Name["en"].Should().Be("Unspecified Variant");
        (await Commits(device)).Should().HaveCount(before.Length);
        (await StoredTypes(device)).Should().Be(0);
    }

    public static TheoryData<string> FirstUses => ["link", "entry with a link", "entry with a variant", "import", "own type", "rename", "patch", "delete"];

    [Theory]
    [MemberData(nameof(FirstUses))]
    public async Task TheFirstUse_StoresThemOnce(string use)
    {
        await using var device = await Device();
        var api = device.Api;
        var main = await CreateEntry(device, "main");
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "variant" } } };
        var past = (await api.GetVariantType(Past))!;
        var ownType = new VariantType { Id = Guid.NewGuid(), Name = new() { { "en", "own" } } };
        var expected = AllBut();
        switch (use)
        {
            case "link": await CreateLink(device, Past); break;
            case "entry with a link": await api.CreateEntry(entry with { VariantOf = [Variant.FromEntries(entry, main)] }); break;
            case "entry with a variant": await api.CreateEntry(entry with { Variants = [Variant.FromEntries(main, entry)] }); break;
            case "import":
                await api.BulkCreateEntries(new[] { entry with { VariantOf = [Variant.FromEntries(entry, main)] } }.ToAsyncEnumerable());
                break;
            case "own type":
                await api.CreateVariantType(ownType);
                expected = [.. expected, ownType.Id];
                break;
            case "rename":
                (await api.UpdateVariantType(past, past with { Name = new() { { "en", "Preterite" } } })).Name["en"].Should().Be("Preterite");
                break;
            case "patch":
                (await api.UpdateVariantType(Past, new UpdateObjectInput<VariantType>().Set(t => t.Name["en"], "Preterite"))).Name["en"].Should().Be("Preterite");
                break;
            case "delete":
                await api.DeleteVariantType(Past);
                expected = AllBut(Past);
                break;
        }

        (await StoredTypes(device)).Should().Be(expected.Length);
        (await Types(device)).Should().BeEquivalentTo(expected);
        var commits = await Commits(device);
        commits.Where(c => c.Metadata[CommitHelpers.TemplateProp] == "true").Should().ContainSingle("the app added them, not the user")
            .Which.Metadata.AuthorId.Should().Be(CommitHelpers.SystemAuthorId);
        commits.Last().Metadata[CommitHelpers.TemplateProp].Should().BeNull("the use itself is the user's");

        await CreateLink(device, Plural);
        (await StoredTypes(device)).Should().Be(expected.Length);
        await device.DataModel.RegenerateSnapshots();
        (await Types(device)).Should().BeEquivalentTo(expected, "replaying everything changes nothing");
    }

    [Fact]
    public async Task DeletedTypes_DontComeBack()
    {
        await using var devices = await TwoDevices.Create();
        await devices.Sync();
        foreach (var id in AllBut()) await devices.First.Api.DeleteVariantType(id);
        (await Types(devices.First)).Should().BeEmpty();
        (await Types(devices.Second)).Should().HaveCount(7);

        await devices.Sync();

        await devices.ShouldBothHave(Types);
        await CreateLink(devices.Second);
        (await Types(devices.Second)).Should().BeEmpty();
    }

    /// <summary>Neither device knows of the other's first use</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFirstUseOnTwoDevices_GivesEachTypeOnce(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        await devices.Sync();
        var (first, second) = (devices.First.Api, devices.Second.Api);
        await first.UpdateVariantType(Plural, new UpdateObjectInput<VariantType>().Set(t => t.Name["en"], "Many"));
        var firstLink = await CreateLink(devices.First, Past);
        var secondLink = await CreateLink(devices.Second, Past, Plural);
        await second.DeleteVariantType(Past);

        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHave(Types, AllBut(Past));
        await devices.ShouldBothHave(async d => new[] { (await d.Api.GetVariantType(Plural))!.Name["en"] }, "Many");
        await devices.ShouldBothHave(async d => (await d.Api.GetEntry(firstLink.VariantEntryId))!.VariantOf.Select(v => v.Types.Count).ToArray(), 0);
        await devices.ShouldBothHave(async d => (await d.Api.GetEntry(secondLink.VariantEntryId))!.VariantOf.SelectMany(v => v.Types).Select(t => t.Id).ToArray(), Plural);
    }

    /// <summary>Known limit: the later first use brings a type back that the other device had deleted. Deleting it again is enough</summary>
    [Fact]
    public async Task ATypeDeletedBeforeAnotherDevicesFirstUse_ComesBackUntilItIsDeletedAgain()
    {
        await using var devices = await TwoDevices.Create();
        await devices.Sync();
        await devices.First.Api.DeleteVariantType(Past);
        var link = await CreateLink(devices.Second, Past);

        await devices.Sync();

        await devices.ShouldBothHave(Types, AllBut());
        await devices.ShouldBothHave(async d => (await d.Api.GetEntry(link.VariantEntryId))!.VariantOf.SelectMany(v => v.Types).Select(t => t.Id).ToArray(), Past);
        await devices.First.Api.DeleteVariantType(Past);
        await devices.Sync();
        await devices.ShouldBothHave(Types, AllBut(Past));
    }

    [Theory]
    [InlineData("server")]
    [InlineData("FieldWorks")]
    public async Task AProjectWithAServerOrFieldWorks_GetsThemFromFieldWorksOnly(string with)
    {
        await using var device = await Device();
        if (with == "server")
            await device.DbContext.ProjectData.ExecuteUpdateAsync(p => p.SetProperty(d => d.OriginDomain, "https://lexbox.test"));
        else
            await device.DbContext.ProjectData.ExecuteUpdateAsync(p => p.SetProperty(d => d.FwProjectId, Guid.NewGuid()));
        await device.GetService<CurrentProjectService>().RefreshProjectData();

        (await Types(device)).Should().BeEmpty();
        await CreateLink(device);
        (await Types(device)).Should().BeEmpty();
        var type = await device.Api.CreateVariantType(new() { Id = Past, Name = new() { { "en", "renamed in FieldWorks" } } });
        type.Name["en"].Should().Be("renamed in FieldWorks");
        (await Types(device)).Should().Equal(Past);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AProjectUploadedLater_TakesThemAlongOnlyWhenTheyAreUsed(bool used)
    {
        await using var devices = await TwoDevices.Create();
        if (used) await CreateLink(devices.First, Past);
        foreach (var device in new[] { devices.First, devices.Second })
            await device.GetService<CurrentProjectService>().SetProjectSyncOrigin(new Uri("https://lexbox.test"), null);

        await devices.Sync();

        await devices.ShouldBothHave(Types, used ? AllBut() : []);
    }

    [Fact]
    public async Task ANewProject_ShowsThemWithoutStoringThem()
    {
        await using var device = await Device();
        var project = await device.GetService<CrdtProjectsService>().CreateProjectFromTemplate(
            new("New", $"new-{Guid.NewGuid():N}", Path: Directory.CreateTempSubdirectory().FullName, Role: UserProjectRole.Manager), "fr");
        await using var scope = device.GetService<IServiceProvider>().CreateAsyncScope();
        var api = await scope.ServiceProvider.OpenCrdtProject(project);

        (await api.GetVariantTypes().ToArrayAsync()).Should().BeEquivalentTo(CanonicalVariantTypes.All);

        await using var dbContext = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        (await dbContext.Set<VariantType>().CountAsync()).Should().Be(0);
        await dbContext.Database.EnsureDeletedAsync();
    }
}
