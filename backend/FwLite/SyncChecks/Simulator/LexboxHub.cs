using LexCore.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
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
            Add(projectId, added);
            if (!_losesNextAnswer) return;
            _losesNextAnswer = false;
            context.Abort();
        });
    }

    private bool _losesNextAnswer;

    /// <summary>Nobody gets an answer</summary>
    public bool IsDown { get; set; }

    public Uri Url { get; private set; } = null!;

    /// <summary>Stores the next commits it gets, and then loses the connection before it can say so.</summary>
    public void LoseNextAnswer() => _losesNextAnswer = true;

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

    /// <summary>What an app of another version sent</summary>
    public void Receive(Guid projectId, ServerCommit commit) => Add(projectId, [commit]);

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
