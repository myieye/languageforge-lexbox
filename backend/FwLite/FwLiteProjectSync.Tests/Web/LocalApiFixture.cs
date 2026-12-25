using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteShared.Sync;
using FwLiteWeb;
using LcmCrdt;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests.Web;

/// <summary>Runs FwLiteWeb on a free local port with its shipped settings and one example project.</summary>
public class LocalApiFixture : IAsyncLifetime
{
    public const string ProjectCode = "local-api-test";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"local-api-{Guid.NewGuid():N}");
    private WebApplication? _app;

    protected virtual string[] ExtraArgs => [];
    public IServiceProvider Services => _app!.Services;
    public RecordingBackgroundSyncService Sync { get; } = new();
    public Uri Url { get; private set; } = null!;
    public HttpClient Client { get; private set; } = null!;

    public virtual async Task InitializeAsync()
    {
        _app = FwLiteWebServer.SetupAppServer(new()
        {
            Args =
            [
                "--Analytics:Enabled=false",
                "--FwLiteWeb:EnableFileLogging=false",
                "--FwLite:UpdateCheckCondition=Never",
                "--FwLite:UseDevAssets=false",
                $"--LcmCrdt:ProjectPath={Path.Combine(_folder, "projects")}",
                $"--FwDataBridge:ProjectsFolder={Path.Combine(_folder, "fwdata")}",
                $"--FwDataBridge:TemplatesFolder={Path.Combine(AppContext.BaseDirectory, "Templates")}",
                $"--Auth:CacheFileName={Path.Combine(_folder, "msal.json")}",
                ..ExtraArgs
            ],
            ApplicationName = typeof(FwLiteWebServer).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = "Production",
        }, builder => builder.Services.Replace(ServiceDescriptor.Singleton<IBackgroundSyncService>(Sync)));
        await _app.StartAsync();
        Url = new Uri(_app.Urls.First());
        Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = Url };
        await _app.Services.GetRequiredService<CrdtProjectsService>().CreateExampleProject(ProjectCode);
    }

    public async Task DisposeAsync()
    {
        Client?.Dispose();
        if (_app is not null) await _app.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}

/// <summary>The same server with a FieldWorks project that has the same code as the FW Lite one.</summary>
public class TwoKindsLocalApiFixture : LocalApiFixture
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var folder = Services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(folder);
        Services.GetRequiredService<IProjectLoader>().NewProject(new FwDataProject(ProjectCode, folder), "en", "en").Dispose();
    }
}

/// <summary>The same server with <c>CorsAllowAny</c> on, as in the SDK.</summary>
public class AnySiteLocalApiFixture : LocalApiFixture
{
    protected override string[] ExtraArgs => ["--FwLiteWeb:CorsAllowAny=true"];
}

/// <summary>The same server with a fixed port in the settings, which makes it listen on every address.</summary>
public class ListenOnEveryAddressFixture : LocalApiFixture
{
    protected override string[] ExtraArgs => ["--http_ports=0"];
}

public class RecordingBackgroundSyncService : IBackgroundSyncService
{
    public List<string> Triggered { get; } = [];
    public Exception? Throws { get; set; }

    public void TriggerSync(Guid projectId, Guid? ignoredClientId = null) => throw new NotSupportedException();
    public void TriggerSync(IProjectIdentifier project)
    {
        if (Throws is not null) throw Throws;
        Triggered.Add(project.Name);
    }
    public void TriggerSync(CrdtProject crdtProject) => TriggerSync((IProjectIdentifier)crdtProject);
}
