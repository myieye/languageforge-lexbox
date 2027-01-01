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
        var b = WebApplication.CreateSlimBuilder(); b.Logging.ClearProviders(); b.WebHost.UseUrls(url).ConfigureKestrel(o => o.Limits.MaxRequestBodySize = null); var app = b.Build();
        // Kept in memory: with a large project, reading every commit for every sync would be the slowest part of the whole try-out
        var known = new Dictionary<Guid, ServerCommit>(); ServerCommit[] sorted = null; var gate = new SemaphoreSlim(1);
        async Task Load(Guid[] ids)
        {
            await using var c = db.CreateCommand("SELECT id,client,dt,counter,meta,changes::text FROM crdt" + (ids is null ? "" : " WHERE id = ANY($1)")); if (ids is not null) c.Parameters.AddWithValue(ids);
            await using var r = await c.ExecuteReaderAsync();
            while (await r.ReadAsync()) known[r.GetGuid(0)] = new ServerCommit(r.GetGuid(0)) { ClientId = r.GetGuid(1), HybridDateTime = new(r.GetFieldValue<DateTimeOffset>(2), r.GetInt64(3)), Metadata = JsonSerializer.Deserialize<CommitMetadata>(r.GetString(4)), ChangeEntities = JsonSerializer.Deserialize<List<ChangeEntity<ServerJsonChange>>>(r.GetString(5)) };
            sorted = null;
        }
        await Load(null);
        async Task<ServerCommit[]> All() { await gate.WaitAsync(); try { return sorted ??= [.. known.Values.DefaultOrder()]; } finally { gate.Release(); } }
        async Task<SyncState> State() => new(await SIL.Harmony.Core.QueryHelpers.BuildSyncState((await All()).Select(c => new SimpleCommit(c.ClientId, c.Id, c.DateTime)).ToAsyncEnumerable()));
        app.MapGet("/api/crdt/checkConnection", () => Results.Ok());
        app.MapGet("/api/crdt/{id}/get", (Guid id) => State());
        app.MapPost("/api/crdt/{id}/changes", async (Guid id, SyncState theirs) => { var st = await State(); return new { MissingFromClient = (await All()).GetCommitsMissingFromRemote<ServerCommit, ServerJsonChange>(st, theirs).ToArray(), ServerSyncState = st }; });
        app.MapPost("/api/crdt/{id}/add", async (Guid id, ServerCommit[] added) =>
        {
            known = null;
            foreach (var x in added)
            {
                await using var c = db.CreateCommand("INSERT INTO crdt VALUES ($1,$2,$3,$4,$5,$6::jsonb) ON CONFLICT DO NOTHING");
                c.Parameters.AddWithValue(x.Id); c.Parameters.AddWithValue(x.ClientId); c.Parameters.AddWithValue(x.DateTime.ToUniversalTime()); c.Parameters.AddWithValue(x.HybridDateTime.Counter);
                c.Parameters.AddWithValue(JsonSerializer.Serialize(x.Metadata)); c.Parameters.AddWithValue(JsonSerializer.Serialize(x.ChangeEntities)); await c.ExecuteNonQueryAsync();
            }
            await gate.WaitAsync(); try { await Load([.. added.Select(x => x.Id).Where(x => !known.ContainsKey(x))]); } finally { gate.Release(); }
        });
        // files, as FwHeadless keeps them: in the folder of the FieldWorks project, with a row in a table
        var fw = Environment.GetEnvironmentVariable("LAB_FW");
        List<Dictionary<string, JsonElement>> Rows() => File.Exists($"{fw}/files-table.json") ? JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(File.ReadAllText($"{fw}/files-table.json")) : [];
        static string Mime(string n) => Path.GetExtension(n).ToLower() switch { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".wav" => "audio/wav", ".flac" => "audio/flac", ".mp3" => "audio/mpeg", ".webm" => "audio/webm", ".m4a" => "audio/mp4", ".ogg" => "audio/ogg", _ => "application/octet-stream" };
        app.MapPost("/api/media", async (HttpRequest q) =>
        {
            if (File.Exists($"{fw}/../fail-uploads")) return Results.StatusCode(503);
            var f = await q.ReadFormAsync(); var file = f.Files[0]; var id = Guid.Parse(f.TryGetValue("fileId", out var v) ? (string)v : q.Query["fileId"]); var name = f.TryGetValue("filename", out var n) && n.Count > 0 ? (string)n : file.FileName;
            var m = Mime(name); var path = $"LinkedFiles/{(m.StartsWith("image") ? "Pictures" : m.StartsWith("audio") ? "AudioVisual" : "Others")}/{id}/{name}";
            Directory.CreateDirectory(Path.GetDirectoryName($"{fw}/{path}")); await using (var o = File.Create($"{fw}/{path}")) await file.CopyToAsync(o);
            var rows = Rows(); if (!rows.Any(r => r["Id"].GetGuid() == id)) rows.Add(new() { ["Id"] = JsonSerializer.SerializeToElement(id), ["Path"] = JsonSerializer.SerializeToElement(path), ["Revision"] = JsonSerializer.SerializeToElement(1) });
            File.WriteAllText($"{fw}/files-table.json", JsonSerializer.Serialize(rows)); Console.WriteLine($"upload {id} {name} {file.Length}");
            return Results.Json(new { guid = id, metadata = new { mimeType = m, sizeInBytes = file.Length, uploadDate = DateTimeOffset.UtcNow } });
        }).DisableAntiforgery();
        app.MapGet("/api/media/{id:guid}", (Guid id) => { var r = Rows().FirstOrDefault(x => x["Id"].GetGuid() == id); var path = r is null ? null : $"{fw}/{r["Path"].GetString()}"; Console.WriteLine($"download {id} {path}"); return path is null || !File.Exists(path) ? Results.NotFound() : Results.File(path, Mime(path), Path.GetFileName(path)); });
        app.MapGet("/api/media/metadata/{id:guid}", (Guid id) => { var r = Rows().FirstOrDefault(x => x["Id"].GetGuid() == id); return r is null ? Results.NotFound() : Results.Json(new { filename = Path.GetFileName(r["Path"].GetString()), mimeType = Mime(r["Path"].GetString()) }); });
        await app.RunAsync();
    }
}
