using LcmCrdt.Project;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace LcmCrdt.Tests.Project;

/// <summary>What a dictionary that is started in FW Lite looks like</summary>
public class NewProjectTests : IAsyncLifetime
{
    private readonly string _projectPath = Path.GetFullPath(Path.Join("new project tests", Guid.NewGuid().ToString("N")));
    private ServiceProvider _services = null!;
    private CrdtProjectsService Projects => _services.GetRequiredService<CrdtProjectsService>();

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_projectPath);
        _services = new ServiceCollection()
            .AddTestLcmCrdtClient()
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = _projectPath)
            .BuildServiceProvider();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        Directory.Delete(_projectPath, true);
    }

    private async Task<WritingSystems> CreateAndReopen(NewProjectLanguage words, NewProjectLanguage meanings)
    {
        var project = await Projects.CreateProjectFromTemplate(new("Test", "test"), words, meanings);
        await using var scope = _services.CreateAsyncScope();
        return await (await scope.ServiceProvider.OpenCrdtProject(project)).GetWritingSystems();
    }

    [Fact]
    public async Task TheLanguageOfTheMeaningsIsTheDefault()
    {
        var writingSystems = await CreateAndReopen(new("seh", "Sena"), new("pt", "Portuguese"));

        writingSystems.Vernacular.Select(ws => (ws.WsId.Code, ws.Name)).Should().Equal(("seh", "Sena"));
        // English is last, for the names of the parts of speech and semantic domains
        writingSystems.Analysis.Select(ws => (ws.WsId.Code, ws.Name)).Should().Equal(("pt", "Portuguese"), ("en", "en"));
    }

    [Fact]
    public async Task EnglishIsNotAddedTwice()
    {
        var writingSystems = await CreateAndReopen("en", "en");

        writingSystems.Vernacular.Should().ContainSingle();
        writingSystems.Analysis.Should().ContainSingle();
    }

    [Fact]
    public async Task AnUnlistedLanguageKeepsItsName()
    {
        var writingSystems = await CreateAndReopen(new("qaa-x-myvillag", "My village"), "en");

        writingSystems.Vernacular.Select(ws => (ws.WsId.Code, ws.Name)).Should().Equal(("qaa-x-myvillag", "My village"));
    }

    [Theory]
    [InlineData("Sena", "seh", "sena-seh")]
    [InlineData("  My  Dictionary! ", "seh", "my-dictionary-seh")]
    [InlineData("Français", "fr", "francais-fr")]
    [InlineData("พจนานุกรม", "th", "dictionary-th")]
    [InlineData("-", "zh-Hans", "dictionary-zh-hans")]
    [InlineData("", "con", "dictionary-con")]
    public void ACodeCanAlwaysBeMade(string name, string language, string expected)
    {
        var code = Projects.UnusedProjectCode(name, language);

        code.Should().Be(expected);
        CrdtProjectsService.ProjectCode().IsMatch(code).Should().BeTrue();
    }

    [Fact]
    public void ALongNameGivesAShortCode()
    {
        Projects.UnusedProjectCode(new string('a', 300), "seh").Should().Be($"{new string('a', 40)}-seh");
    }

    [Fact]
    public async Task ASecondDictionaryWithTheSameNameGetsAnotherCode()
    {
        foreach (var expected in new[] { "sena-seh", "sena-seh-2", "sena-seh-3" })
        {
            var code = Projects.UnusedProjectCode("Sena", "seh");
            code.Should().Be(expected);
            await Projects.CreateProject(new("Sena", code));
        }
    }
}
