using System.Globalization;
using System.Text;
using System.Text.Json;
using LcmCrdt.Data;
using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MiniLcm.Culture;
using static Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions;

namespace LcmCrdt.FullTextSearch;

public class EntrySearchServiceFactory(
    Microsoft.EntityFrameworkCore.IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    IServiceProvider serviceProvider)
{
    public EntrySearchService CreateSearchService(LcmCrdtDbContext? dbContext = null)
    {
        return ActivatorUtilities.CreateInstance<EntrySearchService>(serviceProvider,
            dbContext ?? dbContextFactory.CreateDbContext(),
            dbContext is null);
    }
}

public class EntrySearchService(LcmCrdtDbContext dbContext, ILogger<EntrySearchService> logger, bool disposeOfDbContext)
    : IAsyncDisposable, IDisposable
{
    internal IQueryable<EntrySearchRecord> EntrySearchRecords => dbContext.Set<EntrySearchRecord>();

    //linq2db table
    private ITable<EntrySearchRecord> EntrySearchRecordsTable => dbContext.GetTable<EntrySearchRecord>();

    public IQueryable<Entry> Filter(IQueryable<Entry> queryable, string query, WritingSystemId wsId, MorphType[] morphTypes, bool matchDiacritics, ExtraSearchFields extraFields = ExtraSearchFields.None)
    {
        return FilterInternal(queryable, query, wsId, morphTypes, matchDiacritics, extraFields).Select(t => t.Entry);
    }

    /// <summary>
    /// Filters and ranks entries using FTS. Headword matches come first, preferring prefix matches
    /// (e.g. when searching "tan" then "tanan" is before "matan"), then exact diacritic matches, then shorter headwords, then alphabetical.
    /// Then come other forms of the word, then glosses, exact ones first. The FTS rank isn't used: it counts the length of every
    /// column, so a long definition would move an exact gloss down.
    /// See also: <see cref="Sorting.ApplyRoughBestMatchOrder"/> for the non-FTS equivalent.
    /// </summary>
    public IQueryable<Entry> FilterAndRank(IQueryable<Entry> queryable,
        string query,
        WritingSystemId wsId,
        MorphType[] morphTypes,
        bool matchDiacritics,
        ExtraSearchFields extraFields = ExtraSearchFields.None)
    {
        var morphTypeTable = dbContext.GetTable<MorphType>();
        var filtered = FilterInternal(queryable, query, wsId, morphTypes, matchDiacritics, extraFields);
        // Entries that only match a definition come after all of these, and those that only match another extra field last.
        var ordered = filtered
            .OrderBy(t => t.HeadwordMatches ? -1
                : t.CoreMatches ? t.Entry.FormOrGlossMatchRank(query, matchDiacritics)
                : t.DefinitionMatches ? StringExtensions.DefinitionMatchRank
                : StringExtensions.OtherFieldMatchRank)
            .ThenByDescending(t => t.HeadwordPrefixMatches)
            .ThenByDescending(t => t.HeadwordExactPrefixMatches)
            .ThenByDescending(t => t.HeadwordExactMatches)
            .ThenBy(t => t.Headword.Length)
            .ThenBy(t => t.Headword.CollateUnicode(wsId))
            .ThenBy(t => morphTypeTable.Where(mt => mt.Kind == t.Entry.MorphType || mt.Kind == MorphTypeKind.Stem)
                .OrderBy(mt => mt.Kind == MorphTypeKind.Stem ? 1 : 0) // stem is the fallback, so it should come last
                .Select(mt => mt.SecondaryOrder).FirstOrDefault())
            .ThenBy(t => t.Entry.HomographNumber)
            .ThenBy(t => t.Entry.Id);

        return ordered.Select(t => t.Entry);
    }

    private sealed record FilterProjection(Entry Entry, string Headword, bool HeadwordMatches, bool HeadwordPrefixMatches, bool HeadwordExactMatches, bool HeadwordExactPrefixMatches, bool CoreMatches, bool DefinitionMatches);

    // The columns the core search post-filters on. Restricting the MATCH to them keeps trigram hits
    // in Definition/Example/Translation from producing candidate rows the post-filter then throws away.
    private const string CoreColumns = "Headword LexemeForm CitationForm Gloss FoldedCore";

    private IQueryable<FilterProjection> FilterInternal(IQueryable<Entry> queryable, string query, WritingSystemId wsId, MorphType[] morphTypes, bool matchDiacritics, ExtraSearchFields extraFields = ExtraSearchFields.None)
    {
        var queryWithoutMorphTokens = StripMorphTokens(query, morphTypes);
        if (extraFields != ExtraSearchFields.None)
            return FilterInternalExtra(queryable, query, queryWithoutMorphTokens, wsId, matchDiacritics, extraFields);
        var ftsString = ToFts5Match(CoreColumns, query);

        return
            from searchRecord in EntrySearchRecordsTable
            from entry in queryable.InnerJoin(r => r.Id == searchRecord.Id)
            // The FTS match uses the raw query and Headword is indexed with morph tokens, so "-ing" only finds entries containing "-ing"; the stripped query only narrows the lexeme-form check.
            where Sql.Ext.SQLite().Match(searchRecord, ftsString) &&
                (entry.LexemeForm.SearchValue(queryWithoutMorphTokens, matchDiacritics)
                || entry.CitationForm.SearchValue(query, matchDiacritics)
                || entry.Senses.Any(s => s.Gloss.SearchValue(query, matchDiacritics))
                || SqlHelpers.ContainsIgnoreCaseAccents(entry.Headword(wsId), query, matchDiacritics))
            // this does not include morph tokens, which is actually what we want. Morph-tokens should not affect sorting.
            // If the user uses a citation form with morph tokens, then oh well. Not even FLEx strips the morph-tokens before sorting in that case.
            let headword = entry.Headword(wsId)
            let headwordQuery = string.IsNullOrEmpty((Json.Value(entry.CitationForm, ms => ms[wsId]) ?? "").TrimInvisible())
                ? queryWithoutMorphTokens : query
            let headwordMatches = SqlHelpers.ContainsIgnoreCaseAccents(headword, headwordQuery, matchDiacritics)
            let headwordPrefixMatches = SqlHelpers.StartsWithIgnoreCaseAccents(headword, headwordQuery, matchDiacritics)
            let headwordExactMatches = SqlHelpers.ContainsIgnoreCaseAccents(headword, headwordQuery, true)
            let headwordExactPrefixMatches = SqlHelpers.StartsWithIgnoreCaseAccents(headword, headwordQuery, true)
            select new FilterProjection(entry, headword, headwordMatches, headwordPrefixMatches, headwordExactMatches, headwordExactPrefixMatches, true, false);
    }

    private IQueryable<FilterProjection> FilterInternalExtra(IQueryable<Entry> queryable, string query, string queryWithoutMorphTokens, WritingSystemId wsId, bool matchDiacritics, ExtraSearchFields extraFields)
    {
        var definition = extraFields.HasFlag(ExtraSearchFields.Definition);
        var examples = extraFields.HasFlag(ExtraSearchFields.Examples);
        var notes = extraFields.HasFlag(ExtraSearchFields.Notes);
        var customFields = extraFields.HasFlag(ExtraSearchFields.CustomFields);
        var extraOnly = extraFields.HasFlag(ExtraSearchFields.ExcludeCoreMatches);
        var columns = (extraOnly ? "" : CoreColumns) + (definition ? " Definition" : "") + (examples ? " Example Translation" : "") + (notes ? " Note" : "") + (customFields ? " CustomFields" : "") + " FoldedExtra";
        // A query can have 3 characters of which the comparison ignores one (e.g. a visarga). The index can't look up the
        // 2 that are left, so then every record is compared. That is slower, but such queries are rare.
        var indexed = ValidSearchTerm(query);
        var ftsString = ToFts5Match(columns, query);
        IQueryable<EntrySearchRecord> candidates = indexed
            ? EntrySearchRecordsTable.Where(r => Sql.Ext.SQLite().Match(r, ftsString))
            : EntrySearchRecordsTable;
        // An entry can only match a core field if the index has the query in a core column (that is how the core search
        // works too), so the JSON checks of the core fields only need to run for those entries. Without this, a query
        // that is common in examples would run them for every one of its thousands of example-only matches.
        var coreFtsString = ToFts5Match(CoreColumns, query);
        // Without the index it is the core search's own check, or "-ab" without its marker would match any word with "ab".
        var coreCandidates = indexed
            ? EntrySearchRecordsTable.Where(r => Sql.Ext.SQLite().Match(r, coreFtsString)).Select(r => r.Id)
            : Filtering.SearchFilter(dbContext.GetTable<Entry>(), dbContext.GetTable<MorphType>(), query, matchDiacritics).Select(e => e.Id);

        if (extraOnly)
        {
            // Only the entries the extra fields add: the MATCH never looks at the core columns,
            // and the core checks run only to throw out the (few) entries the core search already returns.
            return
                from searchRecord in candidates
                from entry in queryable.InnerJoin(r => r.Id == searchRecord.Id)
                where ((definition && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Definition, query, matchDiacritics))
                    || (examples && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Example, query, matchDiacritics))
                    || (examples && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Translation, query, matchDiacritics))
                    || (notes && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Note, query, matchDiacritics))
                    || (customFields && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.CustomFields, query, matchDiacritics)))
                    && !(coreCandidates.Contains(searchRecord.Id) &&
                        (entry.LexemeForm.SearchValue(queryWithoutMorphTokens, matchDiacritics)
                        || entry.CitationForm.SearchValue(query, matchDiacritics)
                        || entry.Senses.Any(s => s.Gloss.SearchValue(query, matchDiacritics))
                        || SqlHelpers.ContainsIgnoreCaseAccents(entry.Headword(wsId), query, matchDiacritics)))
                let definitionMatches = definition && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Definition, query, matchDiacritics)
                let headword = entry.Headword(wsId)
                select new FilterProjection(entry, headword, false, false, false, false, false, definitionMatches);
        }

        return
            from searchRecord in candidates
            from entry in queryable.InnerJoin(r => r.Id == searchRecord.Id)
            where ((coreCandidates.Contains(searchRecord.Id) &&
                    (entry.LexemeForm.SearchValue(queryWithoutMorphTokens, matchDiacritics)
                    || entry.CitationForm.SearchValue(query, matchDiacritics)
                    || entry.Senses.Any(s => s.Gloss.SearchValue(query, matchDiacritics))
                    || SqlHelpers.ContainsIgnoreCaseAccents(entry.Headword(wsId), query, matchDiacritics)))
                // the extra fields are post-filtered on the search record itself: no joins to Sense/ExampleSentence, no JSON parsing
                || (definition && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Definition, query, matchDiacritics))
                || (examples && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Example, query, matchDiacritics))
                || (examples && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Translation, query, matchDiacritics))
                || (notes && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Note, query, matchDiacritics))
                || (customFields && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.CustomFields, query, matchDiacritics)))
            let coreMatches = coreCandidates.Contains(searchRecord.Id) &&
                (entry.LexemeForm.SearchValue(queryWithoutMorphTokens, matchDiacritics)
                || entry.CitationForm.SearchValue(query, matchDiacritics)
                || entry.Senses.Any(s => s.Gloss.SearchValue(query, matchDiacritics))
                || SqlHelpers.ContainsIgnoreCaseAccents(entry.Headword(wsId), query, matchDiacritics))
            let definitionMatches = definition && SqlHelpers.ContainsIgnoreCaseAccents(searchRecord.Definition, query, matchDiacritics)
            let headword = entry.Headword(wsId)
            let headwordQuery = string.IsNullOrEmpty((Json.Value(entry.CitationForm, ms => ms[wsId]) ?? "").TrimInvisible())
                ? queryWithoutMorphTokens : query
            // headwordQuery has no morph markers, so it can match the headword of an entry that is only here for an extra field
            let headwordMatches = coreMatches && SqlHelpers.ContainsIgnoreCaseAccents(headword, headwordQuery, matchDiacritics)
            let headwordPrefixMatches = headwordMatches && SqlHelpers.StartsWithIgnoreCaseAccents(headword, headwordQuery, matchDiacritics)
            let headwordExactMatches = headwordMatches && SqlHelpers.ContainsIgnoreCaseAccents(headword, headwordQuery, true)
            let headwordExactPrefixMatches = headwordMatches && SqlHelpers.StartsWithIgnoreCaseAccents(headword, headwordQuery, true)
            select new FilterProjection(entry, headword, headwordMatches, headwordPrefixMatches, headwordExactMatches, headwordExactPrefixMatches, coreMatches, definitionMatches);
    }

    private static string StripMorphTokens(string input, MorphType[] morphTypes)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var bestMatchScore = 0;
        MorphType? bestMorphTypeMatch = null;

        foreach (var morphType in morphTypes)
        {
            var currMatchScore = 0;
            var matchesPrefix = !string.IsNullOrWhiteSpace(morphType.Prefix) && input.StartsWith(morphType.Prefix);
            var matchesPostfix = !string.IsNullOrWhiteSpace(morphType.Postfix) && input.EndsWith(morphType.Postfix)
                && (!matchesPrefix || input.Length >= morphType.Prefix!.Length + morphType.Postfix.Length);

            if (matchesPrefix)
                currMatchScore += 2; // prefer leading tokens
            if (matchesPostfix)
                currMatchScore += 1;

            if (currMatchScore > bestMatchScore)
            {
                bestMorphTypeMatch = morphType;
                bestMatchScore = currMatchScore;
            }
        }

        if (bestMorphTypeMatch is not null)
        {
            var result = input;
            if (!string.IsNullOrWhiteSpace(bestMorphTypeMatch.Prefix) && result.StartsWith(bestMorphTypeMatch.Prefix))
                result = result[bestMorphTypeMatch.Prefix.Length..];
            if (!string.IsNullOrWhiteSpace(bestMorphTypeMatch.Postfix) && result.EndsWith(bestMorphTypeMatch.Postfix))
                result = result[..^bestMorphTypeMatch.Postfix.Length];
            return result;
        }

        return input;
    }

    private static string ToFts5Match(string columns, string query)
    {
        var literal = ToFts5LiteralString(query);
        var foldedLiteral = ToFts5LiteralString(SearchTextFolding.Fold(query));
        return $"{{{columns}}} : ({literal} OR {foldedLiteral})";
    }

    private static string ToFts5LiteralString(string query)
    {
        // https://sqlite.org/fts5.html#fts5_strings
        // - escape double quotes by doubling them
        // - wrap the entire query in quotes
        return $"\"{query.Replace("\"", "\"\"")}\"";
    }

    // the fts tokenizer drops combining diacritics, so they don't count toward its 3 char trigram minimum
    public bool ValidSearchTerm(string query) => SearchQuery.SupportsExtraFields(query)
        && SearchQuery.SupportsExtraFields(SearchTextFolding.Fold(query));

    /// <summary>Only a search in extra fields is done here for a query the index can't look up</summary>
    public bool CanSearch(string query, ExtraSearchFields extraFields) =>
        ValidSearchTerm(query) || (extraFields != ExtraSearchFields.None && SearchQuery.SupportsExtraFields(query));

    public static string? Best(MultiString ms, WritingSystem[] wss, WritingSystemType type)
    {
        return wss.Where(ws => ws.Type == type)
            .Select(ws => ms.Values.TryGetValue(ws.WsId, out var value) ? value : null)
            .FirstOrDefault(v => v is not null);
    }

    public static string? Best(RichMultiString ms, WritingSystem[] wss, WritingSystemType type)
    {
        return wss.Where(ws => ws.Type == type)
            .Select(ws => ms.TryGetValue(ws.WsId, out var value) ? value : null)
            .FirstOrDefault(v => v is not null)?.GetPlainText();
    }

    public static string LexemeForm(WritingSystem[] wss, Entry entry)
    {
        return string.Join(" ",
            wss.Where(ws => ws.Type == WritingSystemType.Vernacular && !ws.IsAudio)
                .Select(ws => entry.LexemeForm[ws.WsId])
                .Where(h => !string.IsNullOrEmpty(h)));
    }

    public static string CitationForm(WritingSystem[] wss, Entry entry)
    {
        return string.Join(" ",
            wss.Where(ws => ws.Type == WritingSystemType.Vernacular && !ws.IsAudio)
                .Select(ws => entry.CitationForm[ws.WsId])
                .Where(h => !string.IsNullOrEmpty(h)));
    }

    public static string Gloss(WritingSystem[] wss, Entry entry)
    {
        return string.Join(" ",
            entry.Senses.SelectMany(s => JoinAll(s.Gloss, wss, WritingSystemType.Analysis))
                .Where(d => !string.IsNullOrEmpty(d)));
    }

    /// <summary>
    /// Separates the values in the columns that are post-filtered on the search record (Definition, Example, Translation, Note, CustomFields),
    /// so a query can't match across two values. A search box can't produce a newline, and unlike most
    /// control characters it is not ignorable in the ICU comparison "contains" uses.
    /// </summary>
    public const string ValueSeparator = "\n";

    public static string Example(Entry entry)
    {
        return string.Join(ValueSeparator,
            entry.Senses.SelectMany(s => s.ExampleSentences)
                .SelectMany(e => e.Sentence.Where(kv => !kv.Key.IsAudio).Select(kv => kv.Value.GetPlainText()))
                .Where(text => !string.IsNullOrEmpty(text)));
    }

    public static string Translation(Entry entry)
    {
        return string.Join(ValueSeparator,
            entry.Senses.SelectMany(s => s.ExampleSentences).SelectMany(e => e.Translations)
                .SelectMany(t => t.Text.Where(kv => !kv.Key.IsAudio).Select(kv => kv.Value.GetPlainText()))
                .Where(text => !string.IsNullOrEmpty(text)));
    }

    public static string Note(Entry entry)
    {
        return string.Join(ValueSeparator,
            entry.Note.Where(kv => !kv.Key.IsAudio).Select(kv => kv.Value.GetPlainText()).Where(text => !string.IsNullOrEmpty(text)));
    }

    public static string CustomFields(Entry entry)
    {
        IEnumerable<IHasCustomFields> objects = [entry, .. entry.Senses, .. entry.Senses.SelectMany(s => s.ExampleSentences)];
        return string.Join(ValueSeparator,
            objects.SelectMany(o => o.CustomFields?.Texts.Values ?? Enumerable.Empty<RichMultiString>())
                .SelectMany(texts => texts.Where(kv => !kv.Key.IsAudio).Select(kv => kv.Value.GetPlainText()))
                .Where(text => !string.IsNullOrEmpty(text)));
    }

    public static string Definition(WritingSystem[] wss, Entry entry)
    {
        return string.Join(ValueSeparator,
            entry.Senses.SelectMany(s => JoinAll(s.Definition, wss, WritingSystemType.Analysis))
                .Where(rt => !rt.IsEmpty)
                .Select(rt => rt.GetPlainText()));
    }

    private static IEnumerable<string> JoinAll(MultiString ms, WritingSystem[] wss, WritingSystemType type)
    {
        return wss.Where(ws => ws.Type == type && !ws.IsAudio)
            .Select(ws => ms.Values.TryGetValue(ws.WsId, out var value) ? value : null)
            .OfType<string>()
            .Where(v => v.Length > 0);
    }

    private static IEnumerable<RichString> JoinAll(RichMultiString ms, WritingSystem[] wss, WritingSystemType type)
    {
        return wss.Where(ws => ws.Type == type && !ws.IsAudio)
            .Select(ws => ms.TryGetValue(ws.WsId, out var value) ? value : null)
            .OfType<RichString>();
    }

    public async Task UpdateEntrySearchTable(Guid entryId)
    {
        var entry = await dbContext.GetTable<Entry>()
            .LoadWith(e => e.Senses).ThenLoad(s => s.ExampleSentences)
            .AsQueryable()
            .FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry is not null)
        {
            await UpdateEntrySearchTable(entry);
        }
        else
        {
            logger.LogWarning("Entry {EntryId} not found in database.", entryId);
        }
    }

    public async Task UpdateEntrySearchTable(Entry entry)
    {
        var writingSystems = await dbContext.WritingSystemsOrdered.ToArrayAsync();
        var morphTypeLookup = await dbContext.MorphTypes.ToDictionaryAsync(m => m.Kind);
        var record = ToEntrySearchRecord(entry, writingSystems, morphTypeLookup);
        await InsertOrUpdateEntrySearchRecord(record, EntrySearchRecordsTable);
    }

    private static async Task InsertOrUpdateEntrySearchRecord(EntrySearchRecord record, ITable<EntrySearchRecord> table)
    {
        // EntrySearchRecord is an FTS5 virtual table; SQLite rejects UPSERT (ON CONFLICT) on
        // virtual tables, so linq2db v6's InsertOrUpdateAsync — which emits ON CONFLICT — fails.
        // v5 fell back to a two-statement UPDATE+INSERT because the provider opted out of upsert
        // (https://github.com/linq2db/linq2db/blob/v5.4.1/Source/LinqToDB/Linq/QueryRunner.InsertOrReplace.cs#L251-L298);
        // for FTS5 a clean DELETE+INSERT is simpler than emulating the UPDATE-first behavior.
        await table.DeleteAsync(e => e.Id == record.Id);
        await table.InsertAsync(() => new EntrySearchRecord()
        {
            Id = record.Id,
            Headword = record.Headword,
            LexemeForm = record.LexemeForm,
            CitationForm = record.CitationForm,
            Definition = record.Definition,
            Gloss = record.Gloss,
            Example = record.Example,
            Translation = record.Translation,
            Note = record.Note,
            CustomFields = record.CustomFields,
            FoldedCore = record.FoldedCore,
            FoldedExtra = record.FoldedExtra,
        });
    }

    public async Task UpdateEntrySearchTable(IEnumerable<Entry> entries)
    {
        await UpdateEntrySearchTable(entries, [], [], dbContext);
    }

    private const int UpdateChunkSize = 1000;

    // One row per statement, because several damage text: linq2db stores one with a null character as "0",
    // and with UseParameters it cuts text off at 255 characters.
    private static readonly BulkCopyOptions CopyOptions = new() { BulkCopyType = BulkCopyType.RowByRow };

    public static async Task UpdateEntrySearchTable(IEnumerable<Entry> entries,
        IEnumerable<Guid> removed,
        IEnumerable<WritingSystem> newWritingSystems,
        LcmCrdtDbContext dbContext)
    {
        WritingSystem[] writingSystems =
        [
            ..dbContext.WritingSystems,
            ..newWritingSystems
        ];
        Array.Sort(writingSystems, (ws1, ws2) =>
        {
            var orderComparison = ws1.Order.CompareTo(ws2.Order);
            if (orderComparison != 0) return orderComparison;
            return ws1.Id.CompareTo(ws2.Id);
        });
        var entrySearchRecordsTable = dbContext.GetTable<EntrySearchRecord>();
        var morphTypeLookup = await dbContext.MorphTypes.ToDictionaryAsync(m => m.Kind);
        var searchRecords = entries.Select(entry => ToEntrySearchRecord(entry, writingSystems, morphTypeLookup));
        foreach (var chunk in searchRecords.Chunk(UpdateChunkSize))
        {
            await DeleteSearchRecords([.. chunk.Select(r => r.Id).Distinct()]);
            var lastRow = await dbContext.Database.SqlQuery<long>($"SELECT coalesce((SELECT rowid FROM EntrySearchRecord ORDER BY rowid DESC LIMIT 1), 0) AS Value").SingleAsyncEF();
            await entrySearchRecordsTable.BulkCopyAsync(CopyOptions, chunk);
            await RememberRows(dbContext, lastRow);
        }
        foreach (var chunk in removed.Distinct().Chunk(UpdateChunkSize))
        {
            await DeleteSearchRecords(chunk);
        }

        async Task DeleteSearchRecords(Guid[] ids)
        {
            // A delete by Id reads the whole full-text table, which can't have an index. EntrySearchRow says where each record should be.
            // An older app doesn't keep that, so what isn't there is deleted by Id.
            var json = JsonSerializer.Serialize(ids.Select(id => id.ToString().ToUpperInvariant()));
            var deleted = await dbContext.Database.ExecuteSqlAsync($"""
                DELETE FROM EntrySearchRecord WHERE Id IN (SELECT value FROM json_each({json}))
                    AND rowid IN (SELECT RowId FROM EntrySearchRow WHERE EntryId IN (SELECT value FROM json_each({json})))
                """);
            await dbContext.Database.ExecuteSqlAsync($"DELETE FROM EntrySearchRow WHERE EntryId IN (SELECT value FROM json_each({json}))");
            if (deleted < ids.Length) await entrySearchRecordsTable.Where(e => ids.Contains(e.Id)).DeleteAsync();
        }
    }

    private static Task RememberRows(LcmCrdtDbContext dbContext, long after) =>
        dbContext.Database.ExecuteSqlAsync($"INSERT OR REPLACE INTO EntrySearchRow SELECT Id, rowid FROM EntrySearchRecord WHERE rowid > {after}");

    public Task RegenerateEntrySearchTable()
    {
        return RegenerateEntrySearchTable(dbContext);
    }

    public static async Task RegenerateEntrySearchTable(LcmCrdtDbContext dbContext)
    {
        // SQLite doesn't allow nested transactions, so check if we're already in one before opening a new transaction
        await using var transaction = dbContext.Database.CurrentTransaction is null ? await dbContext.Database.BeginTransactionAsync() : null;
        var entrySearchRecordsTable = dbContext.GetTable<EntrySearchRecord>();
        await entrySearchRecordsTable.TruncateAsync();
        await dbContext.Database.ExecuteSqlAsync($"DELETE FROM EntrySearchRow");

        var writingSystems = await dbContext.WritingSystemsOrdered.ToArrayAsync();
        var morphTypeLookup = await dbContext.MorphTypes.ToDictionaryAsync(m => m.Kind);
        await entrySearchRecordsTable
            // not tracked, or an entry this context already knows comes back with its old text
            .BulkCopyAsync(CopyOptions, dbContext.Entries
                .LoadWith(e => e.Senses).ThenLoad(s => s.ExampleSentences)
                .AsQueryable()
                .Select(entry => ToEntrySearchRecord(entry, writingSystems, morphTypeLookup))
                .AsAsyncEnumerable());
        await RememberRows(dbContext, 0);
        if (transaction is not null) await transaction.CommitAsync();
    }

    public async Task RegenerateIfMissing()
    {
        if (await HasMissingEntries() || await HasIncompleteRecords())
        {
            logger.LogWarning("Regenerating entry search table because it is missing entries or columns. This may take a while.");
            await RegenerateEntrySearchTable();
        }
    }

    private async Task<bool> HasMissingEntries()
    {
        //only the count: comparing every Id would be slow
        return await EntrySearchRecordsTable.CountAsync() != await dbContext.Set<Entry>().CountAsync();
    }

    // An older app, from before the newest column, can still open the project. It leaves it null in every record it writes.
    private async Task<bool> HasIncompleteRecords()
    {
        return await EntrySearchRecordsTable.AnyAsync(r => Sql.Expr<bool>($"{r.Note} IS NULL"));
    }

    internal static EntrySearchRecord ToEntrySearchRecord(Entry entry, WritingSystem[] writingSystems,
        IReadOnlyDictionary<MorphTypeKind, MorphType> morphTypeLookup)
    {
        // Include headwords (with morph tokens) for ALL vernacular writing systems (space-separated).
        // This ensures FTS matches across all WS, including morph-token-decorated forms.
        var headwords = EntryQueryHelpers.ComputeHeadwords(entry, morphTypeLookup);
        var headword = string.Join(" ",
            writingSystems.Where(ws => ws.Type == WritingSystemType.Vernacular && !ws.IsAudio)
                .Select(ws => headwords[ws.WsId])
                .Where(h => !string.IsNullOrEmpty(h)));

        var lexemeForm = LexemeForm(writingSystems, entry);
        var citationForm = CitationForm(writingSystems, entry);
        var gloss = Gloss(writingSystems, entry);
        var definition = Definition(writingSystems, entry);
        var example = Example(entry);
        var translation = Translation(entry);
        var note = Note(entry);
        var customFields = CustomFields(entry);
        return new EntrySearchRecord()
        {
            Id = entry.Id,
            Headword = headword,
            LexemeForm = lexemeForm,
            CitationForm = citationForm,
            Definition = definition,
            Gloss = gloss,
            Example = example,
            Translation = translation,
            Note = note,
            CustomFields = customFields,
            FoldedCore = SearchTextFolding.FoldedDifferences(ValueSeparator, headword, lexemeForm, citationForm, gloss),
            FoldedExtra = SearchTextFolding.FoldedDifferences(ValueSeparator, definition, example, translation, note, customFields)
        };
    }

    public IAsyncEnumerable<EntrySearchRecord> Search(string query)
    {
        // (Currently only used by tests)
        // This method is for advanced queries with FTS5 syntax (wildcards, operators, etc.).
        // So, we don't use ToFts5LiteralString.
        return EntrySearchRecords
            .ToLinqToDB()
            .Where(e => Sql.Ext.SQLite().Match(e, query))
            .OrderBy(e => Sql.Ext.SQLite().Rank(e))
            .AsAsyncEnumerable();
    }

    public async Task RemoveSearchRecord(Guid entryId)
    {
        await EntrySearchRecordsTable.DeleteAsync(e => e.Id == entryId);
    }

    public async ValueTask DisposeAsync()
    {
        if (disposeOfDbContext)
            await dbContext.DisposeAsync();
    }

    public void Dispose()
    {
        if (disposeOfDbContext)
            dbContext.Dispose();
    }
}
