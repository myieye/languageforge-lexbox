using System.Data.Common;
using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using SIL.Harmony.Config;

namespace LcmCrdt.Data;

/// <summary>
/// The rule that says which changes touch a word, and with it whether a word is still reviewed.
/// Nothing of the rule is stored, so it can change, but only by counting less. A rule that counts more would make old marks
/// stale, so it has to leave out the changes that were written before it.
/// </summary>
/// <remarks>Ids are upper case in the tables and lower case inside JSON. A change that an older app stored without knowing it has camelCase names</remarks>
public class ReviewQueries(IOptions<HarmonyConfig> harmonyConfig, IMemoryCache cache, CurrentProjectService projectService)
{
    /// <summary>These take a sense or an example out of one word and put it into another</summary>
    public static readonly string[] MovingChanges = [nameof(MoveSenseToEntryChange), nameof(MoveExampleSentenceToSenseChange)];
    /// <summary>These say where a sense or an example that was moved later came from</summary>
    public static readonly string[] CreatingChanges = [nameof(CreateSenseChange), nameof(CreateExampleSentenceChange)];

    //must stay as it is in the index IX_ChangeEntities_Type, or the index isn't used
    private const string ChangeType = """json_extract("Change", '$."$type"')""";
    private const string OnlyHomographNumber =
        $"""
        ({ChangeType} = 'jsonPatch:Entry'
            AND NOT EXISTS (SELECT 1 FROM json_each(coalesce(json_extract("Change", '$.PatchDocument'), json_extract("Change", '$.patchDocument'))) op
                WHERE coalesce(json_extract(op.value, '$.path'), json_extract(op.value, '$.Path')) <> '/HomographNumber'))
        """;

    /// <summary>Of a row of Deleted. A replay doesn't write the snapshots before the last one again, so they must not count</summary>
    /// <param name="match">the condition of the join once more, so that SQLite only looks this up for the rows that match</param>
    private static string IsLastSnapshot(string match) =>
        $"""
        NOT EXISTS (SELECT 1 FROM Snapshots l JOIN Commits lc ON lc.Id = l.CommitId JOIN Commits gc ON gc.Id = g.CommitId
            WHERE {match} AND l.EntityId = g.EntityId AND (lc.DateTime, lc.Counter, lc.Id) > (gc.DateTime, gc.Counter, gc.Id))
        """;

    private const string AskedWords = "SELECT upper(value) FROM json_each($entryIds)";
    private const string MarkedWords = "SELECT EntryId FROM ReviewMark WHERE Seen IS NOT NULL";

    /// <summary>
    /// Touch: every change that touches a word. Counts: it makes the word need another check. The others are only noted as seen,
    /// so that counting them one day doesn't make old marks stale.
    /// Unseen: the changes that count and that the marker hadn't seen
    /// </summary>
    private string Rule(string words) =>
        $"""
        WITH Word(Id) AS MATERIALIZED ({words}),
        Deleted(TypeName, EntityId, CommitId, EntryId, SenseId, ComplexFormEntryId, ComponentEntryId, ComponentSenseId) AS MATERIALIZED (
            SELECT TypeName, EntityId, CommitId, {string.Join(", ", new[] { "EntryId", "SenseId", "ComplexFormEntryId", "ComponentEntryId", "ComponentSenseId" }
                .Select(name => $"upper(json_extract(Entity, '$.Obj.{name}'))"))}
            FROM Snapshots WHERE EntityIsDeleted AND TypeName IN ('Sense', 'ExampleSentence', 'ComplexFormComponent')
        ),
        SenseOf(SenseId, EntryId) AS MATERIALIZED (
            SELECT s.Id, s.EntryId FROM Word w CROSS JOIN Sense s ON s.EntryId = w.Id
            UNION SELECT g.EntityId, w.Id FROM Deleted g JOIN Word w ON w.Id = g.EntryId WHERE g.TypeName = 'Sense' AND {IsLastSnapshot("w.Id = g.EntryId")}
        ),
        --ComplexFormComponents twice, because it has one index for links with a sense and one for those without
        Part(EntryId, EntityId) AS MATERIALIZED (
            SELECT Id, Id FROM Word
            UNION SELECT EntryId, SenseId FROM SenseOf
            UNION SELECT s.EntryId, x.Id FROM SenseOf s CROSS JOIN ExampleSentence x ON x.SenseId = s.SenseId
            UNION SELECT s.EntryId, g.EntityId FROM Deleted g JOIN SenseOf s ON s.SenseId = g.SenseId WHERE g.TypeName = 'ExampleSentence' AND {IsLastSnapshot("s.SenseId = g.SenseId")}
            UNION SELECT w.Id, c.Id FROM Word w CROSS JOIN ComplexFormComponents c ON c.ComplexFormEntryId = w.Id AND c.ComponentSenseId IS NULL
            UNION SELECT w.Id, c.Id FROM Word w CROSS JOIN ComplexFormComponents c ON c.ComplexFormEntryId = w.Id AND c.ComponentSenseId IS NOT NULL
            UNION SELECT w.Id, g.EntityId FROM Deleted g JOIN Word w ON w.Id = g.ComplexFormEntryId WHERE {IsLastSnapshot("w.Id = g.ComplexFormEntryId")}
        ),
        LinkFromOther(EntryId, EntityId) AS MATERIALIZED (
            SELECT w.Id, c.Id FROM Word w CROSS JOIN ComplexFormComponents c ON c.ComponentEntryId = w.Id
            UNION SELECT w.Id, g.EntityId FROM Deleted g JOIN Word w ON w.Id = g.ComponentEntryId WHERE {IsLastSnapshot("w.Id = g.ComponentEntryId")}
        ),
        Moved(EntityId, CommitId, "Index", ParentId) AS MATERIALIZED (
            SELECT EntityId, CommitId, "Index", upper(coalesce({JsonId("EntryId")}, {JsonId("SenseId")}))
            FROM ChangeEntities WHERE {ChangeType} IN ({SqlList(MovingChanges)})
        ),
        ParentOfMoved(EntityId, ParentId) AS MATERIALIZED (
            SELECT EntityId, ParentId FROM Moved
            UNION SELECT EntityId, upper(coalesce({JsonId("EntryId")}, {JsonId("SenseId")}))
                FROM ChangeEntities WHERE EntityId IN (SELECT EntityId FROM Moved) AND +{ChangeType} IN ({SqlList(CreatingChanges)})
        ),
        Touch(EntryId, CommitId, "Index", Counts) AS MATERIALIZED (
            SELECT p.EntryId, c.CommitId, c."Index", NOT {OnlyHomographNumber} FROM Part p CROSS JOIN ChangeEntities c ON c.EntityId = p.EntityId
            UNION ALL SELECT l.EntryId, c.CommitId, c."Index", 0 FROM LinkFromOther l CROSS JOIN ChangeEntities c ON c.EntityId = l.EntityId
            --a component that is deleted, or whose sense went to a deleted word, leaves the complex form without a change to the link
            UNION ALL SELECT w.Id, c.CommitId, c."Index", 1 FROM Deleted g JOIN Word w ON w.Id = g.ComplexFormEntryId
                CROSS JOIN ChangeEntities c ON +{ChangeType} IN ('delete:Entry', 'delete:Sense', '{nameof(MoveSenseToEntryChange)}') AND c.EntityId IN (
                    SELECT g.ComponentEntryId UNION ALL SELECT g.ComponentSenseId UNION ALL SELECT p.ParentId FROM ParentOfMoved p WHERE p.EntityId = g.ComponentSenseId)
                WHERE {IsLastSnapshot("w.Id = g.ComplexFormEntryId")}
            UNION ALL SELECT w.Id, m.CommitId, m."Index", 1 FROM ParentOfMoved p JOIN Word w ON w.Id = p.ParentId JOIN Moved m ON m.EntityId = p.EntityId
            UNION ALL SELECT s.EntryId, m.CommitId, m."Index", 1 FROM ParentOfMoved p JOIN SenseOf s ON s.SenseId = p.ParentId JOIN Moved m ON m.EntityId = p.EntityId
            UNION ALL SELECT w.Id, c.CommitId, c."Index", 1 FROM Word w CROSS JOIN ReviewMark r ON r.EntryId = w.Id CROSS JOIN ChangeEntities c ON c.EntityId = r.Id
                WHERE coalesce({JsonId("Removed")}, 0)
        ),
        SeenBefore(MarkId, EntryId, CommitId) AS MATERIALIZED (
            SELECT r.Id, r.EntryId, upper(s.value) FROM Word w CROSS JOIN ReviewMark r ON r.EntryId = w.Id CROSS JOIN json_each(r.Seen) s WHERE r.Seen IS NOT NULL
        ),
        Unseen(EntryId, MarkId, CommitId, "Index") AS (
            SELECT t.EntryId, r.Id, t.CommitId, t."Index"
            FROM Touch t JOIN ReviewMark r ON r.EntryId = t.EntryId AND r.Seen IS NOT NULL LEFT JOIN SeenBefore s ON s.MarkId = r.Id AND s.CommitId = t.CommitId
            WHERE t.Counts AND t.CommitId <> r.CommitId AND (s.CommitId IS NULL{OrNotReadable()})
        )
        """;

    internal string UnseenChangesOfOneWord => $"""{Rule(AskedWords)} SELECT DISTINCT CommitId, "Index" FROM Unseen""";

    private static string JsonId(string name) =>
        $"""json_extract("Change", '$.{name}'), json_extract("Change", '$.{char.ToLowerInvariant(name[0])}{name[1..]}')""";

    private static string SqlList(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"'{v.Replace("'", "''")}'"));

    /// <summary>The marker's device had the commit, but its app was too old to read the change</summary>
    private string OrNotReadable()
    {
        var newer = harmonyConfig.Value.ModelVersions.Where(v => v.Number > LcmCrdtKernel.ReviewedMarkModelVersion)
            .SelectMany(v => v.Changes, (version, change) => $"({SqlList([change.ChangeType])}, {version.Number})").ToArray();
        if (newer.Length == 0) return "";
        return $"""
             OR EXISTS (
                SELECT 1 FROM (SELECT column1 AS Type, column2 AS Version FROM (VALUES {string.Join(", ", newer)})) v
                JOIN ChangeEntities ON CommitId = t.CommitId AND "Index" = t."Index" AND {ChangeType} = v.Type AND AuthoredModelVersion >= v.Version
                WHERE v.Version > (SELECT m.AuthoredModelVersion FROM ChangeEntities m WHERE m.CommitId = r.CommitId AND m.EntityId = r.Id))
            """;
    }

    /// <summary>For each entry that has a mark or not, in the order they were asked for</summary>
    public async Task<EntryReview[]> GetReviews(LcmCrdtDbContext dbContext, IReadOnlyCollection<Guid> entryIds)
    {
        var marks = (await dbContext.ReviewMarks.Where(m => m.Seen != null && entryIds.Contains(m.EntryId)).ToArrayAsync()).ToLookup(m => m.EntryId);
        var rows = await Query(dbContext,
            $"""
            {Rule(AskedWords)}
            SELECT EntryId, CommitId, 0 AS Unseen FROM Touch
            UNION SELECT EntryId, MarkId, 1 FROM Unseen
            UNION SELECT s.EntryId, s.CommitId, 0 FROM SeenBefore s JOIN Commits c ON c.Id = s.CommitId
            """, entryIds, row => (EntryId: row.GetGuid(0), CommitId: row.GetGuid(1), Unseen: row.GetBoolean(2)));
        var byEntry = rows.ToLookup(r => r.EntryId);
        return [.. entryIds.Select(id =>
        {
            var staleMarks = byEntry[id].Where(r => r.Unseen).Select(r => r.CommitId).ToHashSet();
            var mark = marks[id].OrderBy(m => staleMarks.Contains(m.Id)).ThenByDescending(m => m.ReviewedAt).FirstOrDefault();
            var state = mark is null ? ReviewState.NotReviewed : staleMarks.Contains(mark.Id) ? ReviewState.ChangedSince : ReviewState.Reviewed;
            return new EntryReview(id, state, mark?.ReviewedAt, mark?.AuthorId, mark?.AuthorName,
                [.. byEntry[id].Where(r => !r.Unseen).Select(r => r.CommitId).Order()]);
        })];
    }

    /// <summary>The changes that the reviewer hadn't seen, by commit</summary>
    public async Task<ILookup<Guid, int>> GetUnseenChanges(LcmCrdtDbContext dbContext, Guid entryId)
    {
        var rows = await Query(dbContext, UnseenChangesOfOneWord, [entryId], row => (CommitId: row.GetGuid(0), Index: row.GetInt32(1)));
        return rows.ToLookup(r => r.CommitId, r => r.Index);
    }

    internal int WholeProjectReads { get; private set; }

    private record ReviewedWords(long LastCommit, Guid LastCommitId, string Ids);

    /// <summary>
    /// The words that need no check, as a JSON list of upper case ids. Kept until there is another commit, because it reads the whole project.
    /// After edits of single words only those are looked at again
    /// </summary>
    public async Task<string> GetReviewedEntryIds(LcmCrdtDbContext dbContext)
    {
        //only ever grows, and is read first, so a commit that comes meanwhile makes it stale
        var last = (await Query(dbContext, "SELECT rowid, Id FROM Commits ORDER BY rowid DESC LIMIT 1", [], row => (RowId: row.GetInt64(0), Id: row.GetGuid(1)))).SingleOrDefault();
        var key = (nameof(GetReviewedEntryIds), projectService.ProjectData.ClientId, projectService.Project.DbPath);
        var kept = cache.Get<ReviewedWords>(key);
        if (kept is not null && (kept.LastCommit, kept.LastCommitId) == last) return kept.Ids;
        var edited = kept is null ? null : await GetWordsEditedSince(dbContext, kept);
        if (edited is null) WholeProjectReads++;
        var ids = edited is null
            ? (await Query(dbContext, ReviewedOf(MarkedWords), [], row => row.GetString(0))).Single()
            : JsonSerializer.Serialize(JsonSerializer.Deserialize<string[]>(kept!.Ids)!
                .Except(edited.Select(id => id.ToString().ToUpperInvariant()))
                .Concat(JsonSerializer.Deserialize<string[]>((await Query(dbContext, ReviewedOf(AskedWords), edited, row => row.GetString(0))).Single())!));
        cache.Set(key, new ReviewedWords(last.RowId, last.Id, ids), TimeSpan.FromMinutes(30));
        return ids;
    }

    private string ReviewedOf(string words) =>
        $"""
        {Rule(words)}
        SELECT json_group_array(DISTINCT r.EntryId) FROM ReviewMark r
        WHERE r.EntryId IN (SELECT Id FROM Word) AND r.Seen IS NOT NULL AND r.Id NOT IN (SELECT MarkId FROM Unseen)
        """;

    /// <summary>These can only touch the word that what they change is in, and change nothing about what is in which word</summary>
    private static readonly string[] EditsOfOneWord =
    [
        JsonPatchChange<Entry>.TypeName, JsonPatchChange<Sense>.TypeName, JsonPatchChange<ExampleSentence>.TypeName,
        nameof(SetPartOfSpeechChange), nameof(AddSemanticDomainChange), nameof(RemoveSemanticDomainChange), nameof(SetReviewMarkChange)
    ];
    /// <summary>A patch that restores something or puts it into another word also touches the word it was in</summary>
    private const string MovesOrRestores =
        $"""
        EXISTS (SELECT 1 FROM json_each(coalesce(json_extract("Change", '$.PatchDocument'), json_extract("Change", '$.patchDocument'))) op
            WHERE lower(coalesce(json_extract(op.value, '$.path'), json_extract(op.value, '$.Path'))) IN ('/deletedat', '/entryid', '/senseid'))
        """;
    private const int MaxEdits = 500;

    /// <returns>Null when the commits since have more than edits of single words, or edit something that isn't there any more</returns>
    private static async Task<Guid[]?> GetWordsEditedSince(LcmCrdtDbContext dbContext, ReviewedWords kept)
    {
        //SQLite may number the rows anew, or use a number again after a commit was removed. Then the kept one isn't in its place
        var edits = await Query(dbContext,
            $"""
            SELECT coalesce(e.Id, s.EntryId, xs.EntryId, r.EntryId), {ChangeType} IN ({SqlList(EditsOfOneWord)}) AND NOT {MovesOrRestores}
            FROM Commits k CROSS JOIN ChangeEntities c ON c.CommitId = k.Id
                LEFT JOIN Entry e ON e.Id = c.EntityId
                LEFT JOIN Sense s ON s.Id = c.EntityId
                LEFT JOIN ExampleSentence x ON x.Id = c.EntityId LEFT JOIN Sense xs ON xs.Id = x.SenseId
                LEFT JOIN ReviewMark r ON r.Id = c.EntityId
            WHERE k.rowid > {kept.LastCommit} AND EXISTS (SELECT 1 FROM Commits WHERE rowid = {kept.LastCommit} AND Id = '{kept.LastCommitId.ToString().ToUpperInvariant()}')
            LIMIT {MaxEdits + 1}
            """, [], row => (EntryId: row.IsDBNull(0) ? (Guid?)null : row.GetGuid(0), IsEdit: row.GetBoolean(1)));
        if (edits.Count is 0 or > MaxEdits || edits.Any(e => !e.IsEdit || e.EntryId is null)) return null;
        return [.. edits.Select(e => e.EntryId!.Value).Distinct()];
    }

    //not EF's SqlQuery, which adds the type of the rows to the model that the whole process shares
    private static async Task<List<T>> Query<T>(LcmCrdtDbContext dbContext, string sql, IReadOnlyCollection<Guid> entryIds, Func<DbDataReader, T> read)
    {
        await dbContext.Database.OpenConnectionAsync();
        await using var command = dbContext.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add(new SqliteParameter("$entryIds", JsonSerializer.Serialize(entryIds)));
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<T>();
        while (await reader.ReadAsync()) rows.Add(read(reader));
        return rows;
    }
}
