using FwHeadless;
using FwHeadless.Controllers;
using FwHeadless.Media;
using LexCore.Auth;
using LexData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SIL.Harmony.Core;

namespace SyncChecks.Simulator;

/// <summary>
/// The Harmony side of Lexbox: keeps the commits of one project without understanding them, as Lexbox does.
/// What to send a client is decided by the same Harmony code that Lexbox uses.
/// </summary>
public sealed class LexboxHub : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, ServerCommit> _commits;

    private LexboxHub(IEnumerable<ServerCommit> commits)
    {
        _commits = commits.ToDictionary(commit => commit.Id);
        var builder = WebApplication.CreateSlimBuilder();
        // As in LexBoxApi: the first sync of a large project sends more than the default of 30 MB
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = null);
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();
        _app.Use(async (context, next) =>
        {
            if (IsDown) context.Abort();
            else await next();
        });
        _app.MapPost("/api/login", (HttpContext context) =>
            context.Response.Cookies.Append(LexAuthConstants.AuthCookieName, "token", new CookieOptions { Expires = DateTimeOffset.UtcNow.AddDays(1) }));
        _app.MapGet("/api/crdt/checkConnection", () => Results.Ok());
        _app.MapGet("/api/crdt/{projectId}/get", (Guid projectId) => GetSyncState());
        _app.MapPost("/api/crdt/{projectId}/changes", GetChanges);
        _app.MapPost("/api/crdt/{projectId}/add", (Guid projectId, ServerCommit[] added, HttpContext context) =>
        {
            var fault = TakeFault();
            if (fault != Fault.UploadLost) Add(projectId, added);
            if (fault != Fault.None) context.Abort();
        });
        // Lexbox passes these on to FwHeadless
        _app.MapGet("/api/media/metadata/{fileId:guid}", (Guid fileId) =>
            InFwHeadless<IResult>(async services => await MediaFileMetadataController.GetFileMetadata(fileId, services.GetRequiredService<LexBoxDbContext>())));
        _app.MapGet("/api/media/{fileId:guid}", (Guid fileId) => InFwHeadless<IResult>(async services => await MediaFileController.GetFile(fileId,
            services.GetRequiredService<IOptions<FwHeadlessConfig>>(), services.GetRequiredService<LexBoxDbContext>(), services.GetRequiredService<MediaFileService>())));
        _app.MapPost("/api/media", async (Guid projectId, HttpContext context) =>
        {
            var form = await context.Request.ReadFormAsync();
            return await InFwHeadless<IResult>(async services => await MediaFileController.PostFile(projectId, Guid.Parse(form["fileId"].Single()!), form["filename"], form.Files.Single(), null, context,
                services.GetRequiredService<IOptions<FwHeadlessConfig>>(), services.GetRequiredService<MediaFileService>(), services.GetRequiredService<LexBoxDbContext>()));
        });
    }

    /// <summary>The services of the server that has the files</summary>
    public IServiceProvider? FwHeadless { get; set; }

    private async Task<T> InFwHeadless<T>(Func<IServiceProvider, Task<T>> handle)
    {
        await using var scope = FwHeadless!.CreateAsyncScope();
        return await handle(scope.ServiceProvider);
    }

    public enum Fault { None, UploadLost, AnswerLost }

    private Fault _nextFault;

    /// <summary>Nobody gets an answer</summary>
    public bool IsDown { get; set; }

    public Uri Url { get; private set; } = null!;

    /// <summary>Stores the next commits it gets, and then loses the connection before it can say so.</summary>
    public void LoseNextAnswer() => _nextFault = Fault.AnswerLost;

    /// <summary>Loses the connection before it has stored anything of the next upload.</summary>
    public void LoseNextUpload() => _nextFault = Fault.UploadLost;

    /// <summary>What the next upload should run into, which won't happen any more.</summary>
    public Fault TakeFault()
    {
        var fault = _nextFault;
        _nextFault = Fault.None;
        return fault;
    }

    /// <summary>All commits so far, in the order that decides which of two edits wins.</summary>
    public IReadOnlyList<ServerCommit> Commits
    {
        get
        {
            lock (_lock) return [.. _commits.Values.DefaultOrder()];
        }
    }

    public static async Task<LexboxHub> Start(IEnumerable<ServerCommit> commits)
    {
        var hub = new LexboxHub(commits);
        await hub._app.StartAsync();
        hub.Url = new Uri(hub._app.Urls.Single() + "/");
        return hub;
    }

    private async Task<SyncState> GetSyncState() =>
        new(await QueryHelpers.BuildSyncState(Commits.Select(c => new SimpleCommit(c.ClientId, c.Id, c.DateTime)).ToAsyncEnumerable()));

    private async Task<Changes> GetChanges(Guid projectId, SyncState clientState)
    {
        var state = await GetSyncState();
        return new Changes([.. Commits.GetCommitsMissingFromRemote<ServerCommit, ServerJsonChange>(state, clientState)], state);
    }

    private record Changes(ServerCommit[] MissingFromClient, SyncState ServerSyncState);

    private void Add(Guid projectId, ServerCommit[] added)
    {
        lock (_lock)
        {
            foreach (var commit in added) _commits.TryAdd(commit.Id, AsStoredByPostgres(projectId, commit));
        }
    }

    // Postgres keeps microseconds, and .NET sends tenths of them
    private static ServerCommit AsStoredByPostgres(Guid projectId, ServerCommit commit) => new(commit.Id)
    {
        ProjectId = projectId,
        ClientId = commit.ClientId,
        HybridDateTime = commit.HybridDateTime with { DateTime = DeviceClock.ToWholeMicroseconds(commit.DateTime) },
        Metadata = commit.Metadata,
        ChangeEntities = commit.ChangeEntities,
    };

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
