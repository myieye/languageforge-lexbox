using System.Text.Json;
using LexCore.Sync;
using Microsoft.EntityFrameworkCore;

namespace LexData;

public static class PluginFileQueries
{
    /// <summary>
    /// The files the project's plugins point at, or ever did. Only managers may change such a file, since a plugin is code
    /// that runs on every device. Reads the project's whole commit history.
    /// </summary>
    public static async Task<HashSet<Guid>> PluginFileIds(this LexBoxDbContext dbContext, Guid projectId, CancellationToken token = default)
    {
        var pluginChanges = await dbContext.Database.SqlQuery<string>($"""
            SELECT (ce -> 'Change')::text AS "Value"
            FROM "CrdtCommits" c, jsonb_array_elements(c."ChangeEntities") ce
            WHERE c."ProjectId" = {projectId}
              AND ce -> 'Change' ->> '$type' IN ({PluginChangeTypes.Create}, {PluginChangeTypes.Edit})
            """).ToListAsync(token);
        var fileIds = new HashSet<Guid>();
        foreach (var pluginChange in pluginChanges)
        {
            using var json = JsonDocument.Parse(pluginChange);
            // clients read changes case-insensitively, and MediaUri takes the file id from the last path segment
            foreach (var property in json.RootElement.EnumerateObject())
            {
                if (property.Name.Equals("mediaUri", StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.String
                    && Uri.TryCreate(property.Value.GetString(), UriKind.Absolute, out var mediaUri)
                    && Guid.TryParse(mediaUri.Segments[^1], out var fileId))
                {
                    fileIds.Add(fileId);
                }
            }
        }
        return fileIds;
    }
}
