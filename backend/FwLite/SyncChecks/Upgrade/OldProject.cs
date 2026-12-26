using System.Diagnostics;
using System.Text.Json.Nodes;
using FwDataMiniLcmBridge;
using Microsoft.Data.Sqlite;
using SIL.IO;
using SyncChecks.Projects;

namespace SyncChecks.Upgrade;

/// <summary>
/// What an older release left on disk for one project: the FLEx project, the FwLite database, and the synced state.
/// All were made from <c>Projects/Small</c>, see <c>Upgrade/fixtures/README.md</c>.
/// </summary>
public class OldProject
{
    public const string Code = "small";

    private static readonly Lazy<string> AllFiles = new(Unpack);

    private readonly string _folder;

    /// <param name="release">A folder in fixtures.tar.xz</param>
    /// <param name="withPendingEdits">Whether it has <see cref="PendingEdits"/>, or was synced after the last edit</param>
    /// <param name="asAnotherClient">
    /// Gives the copies a client id of their own. In a project that is on several devices each has one, but all old projects are copies of one.
    /// </param>
    public OldProject(string release, bool withPendingEdits, bool asAnotherClient = false)
    {
        IsAnotherClient = asAnotherClient;
        _folder = Path.Combine(AllFiles.Value, "fixtures", release, withPendingEdits ? "pending" : "clean");
        Flex = new FwDataProject(Code, Path.Combine(_folder, "fw"));
    }

    public bool IsAnotherClient { get; }

    public FwDataProject Flex { get; }

    public string Database => Path.Combine(_folder, "crdt", $"{Code}.sqlite");

    private string SyncedStatePath => Path.Combine(_folder, "fw", $"{Code}_snapshot.json");

    /// <summary>
    /// What was in FwLite after its last sync, as the old release itself read it.
    /// Only in the form that releases use now, and without what the old one didn't really know.
    /// </summary>
    public JsonObject ReadSyncedState()
    {
        var state = JsonNode.Parse(File.ReadAllText(SyncedStatePath))!.AsObject();
        foreach (var node in Descendants(state).OfType<JsonObject>().ToArray())
        {
            // The August 2025 release left out ids and positions that are only for FwLite itself
            if (node["Id"]?.ToString() == $"{Guid.Empty}") node.Remove("Id");
            if (node["Order"]?.ToString() == "0" && !node.ContainsKey("WsId")) node.Remove("Order");
            // Worked out anew each time, and since June 2026 with the marks of affixes. They are compared with FLEx's after the sync.
            node.Remove("ComponentHeadword");
            node.Remove("ComplexFormHeadword");
            // An example had one translation, without an id. FLEx can have several, and empty ones.
            if (node.Remove("Translation", out var text) && text!.AsObject().Count > 0)
                node["Translations"] = new JsonArray(new JsonObject { ["Text"] = text });
        }
        return state;
    }

    /// <summary>Changes a state to what a sync has to make of it, where the old release had recorded something wrong.</summary>
    public static void CorrectFromFlex(JsonObject state)
    {
        // It took the code of a writing system for its name
        foreach (var ws in state["WritingSystems"]!.AsObject().SelectMany(list => list.Value!.AsArray()))
        {
            ws!["Name"] = ws["WsId"]!.ToString() switch
            {
                "en" => "English",
                "pt" => "Portuguese",
                _ => "Sena",
            };
        }
        // It ignored the second translation of an example
        var translations = Descendants(state).OfType<JsonObject>().Single(node => node["Id"]?.ToString() == "da0003c0-33dc-4d24-ba81-c89651257327")["Translations"]!.AsArray();
        if (translations.Count == 1)
            translations.Add(new JsonObject { ["Text"] = new JsonObject { ["pt"] = new JsonObject { ["Spans"] = new JsonArray(new JsonObject { ["Text"] = "second translation", ["Ws"] = "pt" }) } } });
    }

    private static IEnumerable<JsonNode> Descendants(JsonNode node)
    {
        var children = node switch
        {
            JsonObject obj => obj.Select(p => p.Value),
            JsonArray array => array,
            _ => [],
        };
        return children.OfType<JsonNode>().SelectMany(Descendants).Prepend(node);
    }

    /// <summary>Opens copies of both projects.</summary>
    public async Task<(FwLiteProject FwLite, FlexProject Flex)> CopyTo(Workspace workspace)
    {
        var flex = await workspace.AddFlexProject(Code, copy => DirectoryHelper.Copy(Flex.ProjectFolder, copy.ProjectFolder));
        File.Copy(SyncedStatePath, flex.SyncedStatePath);
        return (await OpenFwLite(workspace), flex);
    }

    public async Task<FwLiteProject> OpenFwLite(Workspace workspace)
    {
        if (!IsAnotherClient) return await workspace.AddFwLiteProject(Code, Database);
        var changed = Path.Combine(workspace.Folder, "another-client.sqlite");
        File.Copy(Database, changed);
        await using (var connection = new SqliteConnection($"Data Source={changed};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE ProjectData SET ClientId = $id";
            command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString().ToUpperInvariant());
            await command.ExecuteNonQueryAsync();
        }
        return await workspace.AddFwLiteProject(Code, changed);
    }

    /// <summary>
    /// The old releases made these projects without Lexbox. This adds what a project on a device also has:
    /// where it came from, its user, a downloaded file, and when each commit was synced and by whom it was made.
    /// </summary>
    private static void AddWhatLexboxAdds(string release)
    {
        const string LastSynced = "(SELECT MAX(DateTime) FROM synced.Commits)";
        foreach (var version in new[] { "pending", "clean" })
        {
            using var connection = new SqliteConnection($"Data Source={DatabaseIn(version)};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                ATTACH $synced AS synced;
                UPDATE main.Commits SET Metadata = json_set(Metadata, '$.AuthorName', 'FieldWorks', '$.ExtraMetadata.SyncDate', '2026-12-23 19:00:00Z') WHERE DateTime <= {LastSynced};
                UPDATE main.Commits SET Metadata = json_set(Metadata, '$.AuthorName', 'Test User', '$.AuthorId', '5a5a5a5a-0000-4000-8000-000000000004') WHERE DateTime > {LastSynced};
                UPDATE main.ProjectData SET OriginDomain = 'https://lexbox.org', LastUserName = 'Test User', LastUserId = '5a5a5a5a-0000-4000-8000-000000000004', Role = 'Manager';
                INSERT INTO main.LocalResource (Id, LocalPath) VALUES ('5A5A5A5A-0000-4000-8000-000000000005', '/files/recording.wav');
                """;
            command.Parameters.AddWithValue("$synced", DatabaseIn("clean"));
            command.ExecuteNonQuery();
        }

        string DatabaseIn(string version) => Path.Combine(release, version, "crdt", $"{Code}.sqlite");
    }

    private static string Unpack()
    {
        var folder = Directory.CreateDirectory(Path.Combine(TestData.WorkspacesFolder, $"old-{Guid.NewGuid():N}")).FullName;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(folder, true);
        var archive = Path.Combine(AppContext.BaseDirectory, "Upgrade", "fixtures.tar.xz");
        // .NET can't read xz
        using var tar = Process.Start(new ProcessStartInfo("tar", ["-xf", archive, "-C", folder]) { RedirectStandardError = true })!;
        var error = tar.StandardError.ReadToEnd();
        tar.WaitForExit();
        if (tar.ExitCode != 0) throw new InvalidOperationException($"Could not unpack {archive}: {error}");
        foreach (var project in Directory.EnumerateDirectories(Path.Combine(folder, "fixtures"))) AddWhatLexboxAdds(project);
        return folder;
    }
}
