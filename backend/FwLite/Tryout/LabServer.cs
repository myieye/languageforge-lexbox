#nullable disable
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Npgsql;
using SIL.Harmony;
using SIL.Harmony.Core;

/// <summary>Stands in for Lexbox's commits: a jsonb column behind the same routes</summary>
public static class LabServer
{
    public static async Task Serve(string url, string pg)
    {
        await using var db = NpgsqlDataSource.Create(pg);
        await using (var c = db.CreateCommand("CREATE TABLE IF NOT EXISTS crdt(id uuid primary key, client uuid, dt timestamptz, counter bigint, meta text, changes jsonb)")) await c.ExecuteNonQueryAsync();
        var b = WebApplication.CreateSlimBuilder(); b.Logging.ClearProviders(); b.WebHost.UseUrls(url); var app = b.Build();
        async Task<List<ServerCommit>> All()
        {
            var l = new List<ServerCommit>(); await using var c = db.CreateCommand("SELECT id,client,dt,counter,meta,changes::text FROM crdt"); await using var r = await c.ExecuteReaderAsync();
            while (await r.ReadAsync()) l.Add(new ServerCommit(r.GetGuid(0)) { ClientId = r.GetGuid(1), HybridDateTime = new(r.GetFieldValue<DateTimeOffset>(2), r.GetInt64(3)), Metadata = JsonSerializer.Deserialize<CommitMetadata>(r.GetString(4)), ChangeEntities = JsonSerializer.Deserialize<List<ChangeEntity<ServerJsonChange>>>(r.GetString(5)) });
            return [.. l.DefaultOrder()];
        }
        async Task<SyncState> State() => new(await SIL.Harmony.Core.QueryHelpers.BuildSyncState((await All()).Select(c => new SimpleCommit(c.ClientId, c.Id, c.DateTime)).ToAsyncEnumerable()));
        app.MapGet("/api/crdt/checkConnection", () => Results.Ok());
        app.MapGet("/api/crdt/{id}/get", (Guid id) => State());
        app.MapPost("/api/crdt/{id}/changes", async (Guid id, SyncState theirs) => { var st = await State(); return new { MissingFromClient = (await All()).GetCommitsMissingFromRemote<ServerCommit, ServerJsonChange>(st, theirs).ToArray(), ServerSyncState = st }; });
        app.MapPost("/api/crdt/{id}/add", async (Guid id, ServerCommit[] added) =>
        {
            foreach (var x in added)
            {
                await using var c = db.CreateCommand("INSERT INTO crdt VALUES ($1,$2,$3,$4,$5,$6::jsonb) ON CONFLICT DO NOTHING");
                c.Parameters.AddWithValue(x.Id); c.Parameters.AddWithValue(x.ClientId); c.Parameters.AddWithValue(x.DateTime.ToUniversalTime()); c.Parameters.AddWithValue(x.HybridDateTime.Counter);
                c.Parameters.AddWithValue(JsonSerializer.Serialize(x.Metadata)); c.Parameters.AddWithValue(JsonSerializer.Serialize(x.ChangeEntities)); await c.ExecuteNonQueryAsync();
            }
        });
        await app.RunAsync();
    }
}
