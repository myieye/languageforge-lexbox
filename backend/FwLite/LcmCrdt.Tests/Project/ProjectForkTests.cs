using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LcmCrdt.Tests.Project;

public sealed class ProjectForkTests : IAsyncLifetime
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("project-fork-");
    private readonly Guid _forkClientId = Guid.NewGuid();
    private IHost _host = null!;
    private AsyncServiceScope _scope;
    private CrdtProject _source = null!;
    private IMiniLcmApi _sourceApi = null!;

    private CrdtProjectsService Projects => _scope.ServiceProvider.GetRequiredService<CrdtProjectsService>();
    private string ForkPath => Path.Combine(_folder.FullName, "fork.sqlite");

    public async Task InitializeAsync()
    {
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Services.AddTestLcmCrdtClient();
        _host = builder.Build();
        _scope = _host.Services.CreateAsyncScope();
        _source = await Projects.CreateProjectFromTemplate(new("source", "source", DbPath: Path.Combine(_folder.FullName, "source.sqlite")), vernacularWs: "de");
        _sourceApi = await _scope.ServiceProvider.OpenCrdtProject(_source);
    }

    public async Task DisposeAsync()
    {
        await _scope.DisposeAsync();
        _host.Dispose();
        _folder.Delete(recursive: true);
    }

    private static async Task<string[]> Headwords(IMiniLcmApi api, string sortedBy) => await api
        .GetEntries(new QueryOptions(new SortOptions(SortField.Headword, sortedBy)))
        .Select(e => e.LexemeForm["de"]).ToArrayAsync();

    [Fact]
    public async Task AFork_IsIndependentAndHasItsOwnClientId()
    {
        await _sourceApi.CreateEntry(new Entry { LexemeForm = { ["de"] = "before" } });
        await using (var fork = await Projects.CreateFork(_source, ForkPath, _forkClientId))
        {
            await fork.Api.CreateEntry(new Entry { LexemeForm = { ["de"] = "fork" } });
            fork.Api.ProjectData.ClientId.Should().Be(_forkClientId);
        }

        (await Headwords(_sourceApi, "de")).Should().Equal("before");
        _scope.ServiceProvider.GetRequiredService<CurrentProjectService>().ProjectData.ClientId.Should().NotBe(_forkClientId);
        await using var reopened = await Projects.OpenFork(new CrdtProject("source", ForkPath));
        (await Headwords(reopened.Api, "de")).Should().Equal("before", "fork");
        reopened.Api.ProjectData.ClientId.Should().Be(_forkClientId);
    }

    [Fact]
    public async Task APathCanBeUsedAgain()
    {
        await using (var first = await Projects.CreateFork(_source, ForkPath, _forkClientId))
        {
            await first.Api.CreateEntry(new Entry { LexemeForm = { ["de"] = "only in the first fork" } });
            (await Headwords(first.Api, "de")).Should().HaveCount(1);
        }
        foreach (var file in _folder.GetFiles("fork.sqlite*")) file.Delete();
        // each writing system needs a collation of its own, which is cached for each path
        await _sourceApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = "es", Name = "Spanish", Abbreviation = "es", Font = "Arial", Type = WritingSystemType.Vernacular
        });
        await _sourceApi.CreateEntry(new Entry { LexemeForm = { ["de"] = "b", ["es"] = "a" } });
        await _sourceApi.CreateEntry(new Entry { LexemeForm = { ["de"] = "a", ["es"] = "b" } });

        await using var second = await Projects.CreateFork(_source, ForkPath, _forkClientId);

        (await Headwords(second.Api, "es")).Should().Equal("b", "a");
    }
}
