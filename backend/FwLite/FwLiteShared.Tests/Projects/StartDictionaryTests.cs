using FwLiteShared.Auth;
using FwLiteShared.Projects;
using FwLiteShared.Services;
using LcmCrdt;
using LcmCrdt.Project;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Moq;

namespace FwLiteShared.Tests.Projects;

public sealed class StartDictionaryTests : IAsyncLifetime
{
    private readonly string _projectPath = Path.GetFullPath(Path.Join("start dictionary tests", Guid.NewGuid().ToString("N")));
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_projectPath);
        var environment = new HostingEnvironment { EnvironmentName = Environments.Production };
        _services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton<IHostEnvironment>(environment)
            .AddLogging()
            .AddFwLiteShared(environment)
            .AddSingleton(Mock.Of<IPreferencesService>())
            .Configure<LcmCrdtConfig>(config =>
            {
                config.ProjectPath = _projectPath;
                config.EnableProjectDataFileCache = false;
            })
            .Configure<AuthConfig>(config => config.LexboxServers = [])
            .BuildServiceProvider();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_projectPath, true);
    }

    [Fact]
    public async Task TwoStartsAtOnceGiveTwoCompleteDictionaries()
    {
        var service = _services.GetRequiredService<CombinedProjectsService>();
        var words = new NewProjectLanguage("seh", "Sena");
        var meanings = new NewProjectLanguage("pt", "Portuguese");

        var codes = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => service.CreateProject("Sena", words, meanings, null)));

        codes.Should().BeEquivalentTo("sena-seh", "sena-seh-2");
        foreach (var code in codes)
        {
            await using var scope = _services.CreateAsyncScope();
            var project = _services.GetRequiredService<CrdtProjectsService>().GetProject(code)!;
            var api = await scope.ServiceProvider.OpenCrdtProject(project);
            var writingSystems = await api.GetWritingSystems();
            writingSystems.Vernacular.Select(ws => (ws.WsId.Code, ws.Name)).Should().Equal(("seh", "Sena"));
            writingSystems.Analysis.Select(ws => ws.Name).First().Should().Be("Portuguese");
            (await api.GetSemanticDomains().CountAsync()).Should().BeGreaterThan(1700);
        }
    }
}
