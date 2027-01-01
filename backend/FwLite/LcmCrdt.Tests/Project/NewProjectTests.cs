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

    [Fact]
    public async Task ADictionaryIsNotListedUntilItIsComplete()
    {
        var listed = true;
        await Projects.CreateProjectFromTemplate(new("Sena", "sena-seh", AfterCreate: (_, _) =>
        {
            listed = Projects.ListProjects().Any();
            return Task.CompletedTask;
        }), "seh");

        listed.Should().BeFalse();
        Projects.ListProjects().Should().ContainSingle();
        Directory.GetFiles(_projectPath).Should().NotContain(file => file.EndsWith(CrdtProjectsService.UnfinishedExtension));
    }

    [Fact]
    public async Task AStartThatWasKilledHalfwayCanBeRepeated()
    {
        var killed = Path.Join(_projectPath, "killed");
        Directory.CreateDirectory(killed);
        await Projects.CreateProjectFromTemplate(new("Sena", "sena-seh", AfterCreate: (_, _) =>
        {
            // what is on the disk if the app stops here
            foreach (var file in Directory.GetFiles(_projectPath))
            {
                var copy = Path.Join(killed, Path.GetFileName(file));
                // can't be read while the start is running
                if (file.EndsWith(CrdtProjectsService.UnfinishedExtension)) File.WriteAllText(copy, "");
                else File.Copy(file, copy);
            }
            return Task.CompletedTask;
        }), "seh");
        await using var restarted = new ServiceCollection()
            .AddTestLcmCrdtClient()
            .Configure<LcmCrdtConfig>(config => config.ProjectPath = killed)
            .BuildServiceProvider();
        var projects = restarted.GetRequiredService<CrdtProjectsService>();

        projects.ListProjects().Should().BeEmpty();
        projects.UnusedProjectCode("Sena", "seh").Should().Be("sena-seh");
        var project = await projects.CreateProjectFromTemplate(new("Sena", "sena-seh"), "seh");

        projects.ListProjects().Should().ContainSingle();
        await using var scope = restarted.CreateAsyncScope();
        var writingSystems = await (await scope.ServiceProvider.OpenCrdtProject(project)).GetWritingSystems();
        writingSystems.Vernacular.Should().ContainSingle();
    }

    [Fact]
    public async Task AStartThatIsStillRunningIsNotReplaced()
    {
        Exception? second = null;
        var project = await Projects.CreateProjectFromTemplate(new("Sena", "sena-seh", AfterCreate: async (_, _) =>
        {
            second = await Record.ExceptionAsync(() => Projects.CreateProject(new("Other", "sena-seh")));
        }), "seh");

        second.Should().BeOfType<InvalidOperationException>();
        await using var scope = _services.CreateAsyncScope();
        (await (await scope.ServiceProvider.OpenCrdtProject(project)).GetWritingSystems()).Vernacular.Should().ContainSingle();
    }

    [Fact]
    public async Task AStartThatFailsLeavesNothing()
    {
        var create = () => Projects.CreateProjectFromTemplate(new("Sena", "sena-seh", AfterCreate: (_, _) => throw new IOException("disk full")), "seh");

        await create.Should().ThrowAsync<IOException>();

        Directory.GetFiles(_projectPath).Should().BeEmpty();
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
