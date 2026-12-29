using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace LcmCrdt.Tests.Lab;

public record Touch(Guid EntryId, Guid CommitId, Guid ClientId, DateTimeOffset Time, long Counter);

/// <summary>Lab prototype. Which commits changed a word. Only a rule for reading: nothing of it is stored</summary>
public static class LabTouches
{
    /// <summary>
    /// Guids are upper case in the tables and lower case inside JSON.
    /// A deleted sense keeps its entry in its last snapshot. A sense that was moved away is found by the entries it was moved between
    /// </summary>
    private const string Parts =
        """
        SenseParent(SenseId, EntryId) AS MATERIALIZED (
            SELECT Id, EntryId FROM Sense
            UNION SELECT EntityId, upper(json_extract(Entity, '$.Obj.EntryId')) FROM Snapshots WHERE EntityIsDeleted AND TypeName = 'Sense'
        ),
        Part(EntryId, EntityId) AS MATERIALIZED (
            SELECT Id, Id FROM Entry
            UNION SELECT EntryId, SenseId FROM SenseParent
            UNION SELECT p.EntryId, x.Id FROM ExampleSentence x JOIN SenseParent p ON p.SenseId = x.SenseId
            UNION SELECT p.EntryId, s.EntityId FROM Snapshots s JOIN SenseParent p ON p.SenseId = upper(json_extract(s.Entity, '$.Obj.SenseId'))
                WHERE s.EntityIsDeleted AND s.TypeName = 'ExampleSentence'
            UNION SELECT ComplexFormEntryId, Id FROM ComplexFormComponents
            UNION SELECT upper(json_extract(Entity, '$.Obj.ComplexFormEntryId')), EntityId FROM Snapshots WHERE EntityIsDeleted AND TypeName = 'ComplexFormComponent'
        ),
        Moved(EntityId, CommitId) AS MATERIALIZED (
            SELECT EntityId, CommitId FROM ChangeEntities WHERE json_extract(Change, '$."$type"') IN ('MoveSenseToEntryChange', 'MoveExampleSentenceToSenseChange')
        ),
        Former(EntityId, ParentId) AS MATERIALIZED (
            SELECT EntityId, upper(coalesce(json_extract(Change, '$.EntryId'), json_extract(Change, '$.SenseId'))) FROM ChangeEntities
            WHERE EntityId IN (SELECT EntityId FROM Moved)
              AND json_extract(Change, '$."$type"') IN ('CreateSenseChange', 'CreateExampleSentenceChange', 'MoveSenseToEntryChange', 'MoveExampleSentenceToSenseChange')
        )
        """;

    private const string Counts =
        """
        NOT (json_extract(ce.Change, '$."$type"') = 'jsonPatch:Entry'
            AND NOT EXISTS (SELECT 1 FROM json_each(ce.Change, '$.PatchDocument') op WHERE json_extract(op.value, '$.path') <> '/HomographNumber'))
        """;

    private const string Touching =
        $"""
        WITH {Parts}, Touch(EntryId, CommitId) AS (
            SELECT p.EntryId, ce.CommitId FROM Part p JOIN ChangeEntities ce ON ce.EntityId = p.EntityId WHERE {Counts}
            UNION SELECT coalesce(s.EntryId, f.ParentId), m.CommitId FROM Moved m JOIN Former f ON f.EntityId = m.EntityId LEFT JOIN SenseParent s ON s.SenseId = f.ParentId
            UNION SELECT p.EntryId, ce.CommitId FROM ChangeEntities ce JOIN Part p ON p.EntityId = upper(json_extract(ce.Change, '$.IntoId'))
                WHERE json_extract(ce.Change, '$."$type"') IN ('Merge:Entry', 'Merge:Sense', 'UndoMerge:Entry', 'UndoMerge:Sense')
        )
        """;

    private static string ConnectionOf(MiniLcmApiFixture device) => device.DbContext.Database.GetConnectionString()!;

    public static Task<Touch[]> Of(MiniLcmApiFixture device, Guid entryId) => Of(ConnectionOf(device), entryId);

    public static async Task<Touch[]> Of(string project, Guid entryId)
    {
        await using var connection = await Open(project);
        await using var command = connection.CreateCommand();
        command.CommandText = $"{Touching} SELECT DISTINCT t.EntryId, c.Id, c.ClientId, c.DateTime, c.Counter FROM Touch t JOIN Commits c ON c.Id = t.CommitId WHERE t.EntryId = $id";
        command.Parameters.AddWithValue("$id", entryId.ToString().ToUpperInvariant());
        var touches = new List<Touch>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            touches.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), new(reader.GetDateTime(3), TimeSpan.Zero), reader.GetInt64(4)));
        return [.. touches.OrderBy(t => t.Time).ThenBy(t => t.Counter).ThenBy(t => t.CommitId)];
    }

    /// <summary>The marked words with a change that the mark doesn't name</summary>
    public static Task<List<Guid>> ChangedSinceMarked(MiniLcmApiFixture device) => ChangedSinceMarked(ConnectionOf(device));

    public static async Task<List<Guid>> ChangedSinceMarked(string project)
    {
        await using var connection = await Open(project);
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"""
            {Touching}, Seen(EntryId, CommitId) AS MATERIALIZED (
                SELECT m.EntryId, upper(s.value) FROM ReviewMark m, json_each(m.Seen) s WHERE m.Seen IS NOT NULL
            )
            SELECT DISTINCT EntryId FROM (
                SELECT EntryId, CommitId FROM Touch WHERE EntryId IN (SELECT EntryId FROM ReviewMark WHERE Seen IS NOT NULL)
                EXCEPT SELECT EntryId, CommitId FROM Seen)
            """;
        var ids = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) ids.Add(reader.GetGuid(0));
        return ids;
    }

    public static async Task<Dictionary<Guid, Guid[]>> OfAll(MiniLcmApiFixture device)
    {
        await using var connection = await Open(ConnectionOf(device));
        await using var command = connection.CreateCommand();
        command.CommandText = $"{Touching} SELECT DISTINCT EntryId, CommitId FROM Touch";
        var touches = new List<(Guid EntryId, Guid CommitId)>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) touches.Add((reader.GetGuid(0), reader.GetGuid(1)));
        return touches.GroupBy(t => t.EntryId, t => t.CommitId).ToDictionary(g => g.Key, g => g.ToArray());
    }

    private static async Task<SqliteConnection> Open(string project)
    {
        var connection = new SqliteConnection(project);
        await connection.OpenAsync();
        return connection;
    }
}
