using FwLiteShared.Auth;
using FwLiteWeb;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SIL.Harmony.Config;

namespace FwLiteProjectSync.Tests.Web;

public sealed class DataFolderTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"data-folder-{Guid.NewGuid():N}");
    private string BaseDir => Path.Combine(_folder, "base");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static async Task<(string projects, string signIn, string failedSyncs)> LocationsWith(params string[] args)
    {
        await using var app = FwLiteWebServer.SetupAppServer(new()
        {
            Args = ["--Analytics:Enabled=false", "--FwLiteWeb:EnableFileLogging=false", "--FwLite:UseDevAssets=false", ..args],
            ApplicationName = typeof(FwLiteWebServer).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = "Production",
        });
        return (app.Services.GetRequiredService<IOptions<LcmCrdtConfig>>().Value.ProjectPath,
            app.Services.GetRequiredService<IOptions<AuthConfig>>().Value.CacheFileName,
            app.Services.GetRequiredService<IOptions<HarmonyConfig>>().Value.FailedSyncOutputPath);
    }

    [Fact]
    public async Task OneSettingMovesEverything()
    {
        (await LocationsWith($"--FwLiteWeb:BaseDataDir={BaseDir}")).Should()
            .Be((BaseDir, Path.Combine(BaseDir, "msal.json"), Path.Combine(BaseDir, "failedSyncs")));
        Directory.Exists(BaseDir).Should().BeTrue();
    }

    [Fact]
    public async Task ARelativeFolderIsMadeAbsolute()
    {
        (await LocationsWith("--FwLiteWeb:BaseDataDir=.")).projects.Should().Be(Path.GetFullPath("."));
    }

    [Fact]
    public async Task TheOlderSettingsKeepWorking()
    {
        var projects = Path.Combine(_folder, "projects");
        var signIn = Path.Combine(_folder, "sign-in", "msal.json");

        var alone = await LocationsWith($"--LcmCrdt:ProjectPath={projects}", $"--Auth:CacheFileName={signIn}");
        (alone.projects, alone.signIn).Should().Be((projects, signIn));
        Directory.Exists(projects).Should().BeTrue();
        Directory.Exists(Path.GetDirectoryName(signIn)).Should().BeTrue();

        (await LocationsWith($"--FwLiteWeb:BaseDataDir={BaseDir}", $"--LcmCrdt:ProjectPath={projects}")).Should()
            .Be((projects, Path.Combine(BaseDir, "msal.json"), Path.Combine(BaseDir, "failedSyncs")));
    }

    [Theory]
    [InlineData]
    [InlineData("--FwLiteWeb:BaseDataDir=")]
    public async Task WithoutSettingsNothingMoves(params string[] args)
    {
        (await LocationsWith(args)).Should()
            .Be((Path.GetFullPath("."), Path.GetFullPath("msal.json"), Path.GetFullPath("./failedSyncs")));
    }
}
