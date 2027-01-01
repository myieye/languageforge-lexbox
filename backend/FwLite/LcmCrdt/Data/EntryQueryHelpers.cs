using System.Linq.Expressions;
using LinqToDB;
using LinqToDB.DataProvider.SQLite;

namespace LcmCrdt.Data;

public static class EntryQueryHelpers
{
    [ExpressionMethod(nameof(HeadwordExpression))]
    public static string Headword(this Entry e, WritingSystemId ws)
    {
        var citation = e.CitationForm[ws]?.TrimInvisible();
        if (!string.IsNullOrEmpty(citation)) return citation;
        return e.LexemeForm[ws]?.TrimInvisible() ?? string.Empty;
    }

    private static Expression<Func<Entry, WritingSystemId, string?>> HeadwordExpression() =>
        (e, ws) => string.IsNullOrEmpty((Json.Value(e.CitationForm, ms => ms[ws]) ?? "").TrimInvisible())
            ? (Json.Value(e.LexemeForm, ms => ms[ws]) ?? "").TrimInvisible()
            : (Json.Value(e.CitationForm, ms => ms[ws]) ?? "").TrimInvisible();

    /// <summary>
    /// https://sqlite.org/lang_corefunc.html#concat_ws
    /// like string.join, but if the separator is null, it returns null
    /// </summary>
    [Sql.Function("concat_ws", ServerSideOnly = true, ArgIndices = [1, 2, 3])]
    public static string? ConcatWs(this ISQLiteExtensions? ext, string? sep, string? val1, string? val2)
    {
        if (sep is null) return null;
        return string.Join(sep, val1, val2);
    }

    /// <summary>
    /// https://sqlite.org/lang_corefunc.html#nullif
    /// returns the value, unless it's equal to other, then it returns null
    /// </summary>
    [Sql.Function("nullif", ServerSideOnly = true, ArgIndices = [1, 2])]
    public static T? NullIf<T>(this ISQLiteExtensions? ext, T? value, T? other) =>
        (value is null && other is null) || value?.Equals(other) == true ? default : value;

    public static MorphType? QueryMorphType(this Entry e) => throw new NotSupportedException();
    public static Entry? QueryComponentEntry(ComplexFormComponent c) => throw new NotSupportedException();
    public static Sense? QueryComponentSense(ComplexFormComponent c) => throw new NotSupportedException();
    public static Entry? QueryComplexFormEntry(ComplexFormComponent c) => throw new NotSupportedException();
    public static Entry? QueryVariantEntry(Variant v) => throw new NotSupportedException();
    public static Entry? QueryMainEntry(Variant v) => throw new NotSupportedException();
    public static List<Sense> QueryOnlyThisSense(Sense? s) => throw new NotSupportedException();

    [Sql.Expression("""
                    (select WsId
                    from WritingSystem
                    where Type = {0}
                    order by "Order", Id
                    limit 1)
                    """,
        ServerSideOnly = true)]
    public static WritingSystemId DefaultWritingSystem(WritingSystemType type) => throw new NotSupportedException();

    /// <summary>What a link calls an entry: its headword in the first vernacular writing system that has one, like LexEntryHeadwordOrUnknown does for FwData</summary>
    [ExpressionMethod(nameof(QueryLinkNameExpression))]
    public static string QueryLinkName(this Entry e) => throw new NotSupportedException();

    private static Expression<Func<Entry, string>> QueryLinkNameExpression() =>
        e => LinkName(e.CitationForm, e.LexemeForm, FirstVernacularWithText(WritingSystemType.Vernacular, e.CitationForm, e.LexemeForm),
            e.QueryMorphType()!.Prefix, e.QueryMorphType()!.Postfix);

    /// <summary>The same as LcmHelpers.WhitespaceChars: what FieldWorks projects leave out at both ends of a headword. By itself, trim only takes spaces</summary>
    private const string InvisibleChars =
        "char(9, 10, 13, 32, 160, 8194, 8195, 8196, 8197, 8198, 8199, 8200, 8201, 8202, 8203, 8204, 8205, 8206, 8207, 8232, 8233, 8239, 8287, 12288, 65279)";

    private static readonly char[] InvisibleCharacters =
    [
        '\t', '\n', '\r', ' ', '\u00A0', '\u2002', '\u2003', '\u2004', '\u2005', '\u2006', '\u2007', '\u2008', '\u2009', '\u200A', '\u200B', '\u200C', '\u200D',
        '\u200E', '\u200F', '\u2028', '\u2029', '\u202F', '\u205F', '\u3000', '\uFEFF',
    ];

    /// <summary>So that a word is sorted and ranked by the headword that is shown, as in FieldWorks projects</summary>
    [Sql.Expression($"trim({{0}}, {InvisibleChars})")]
    internal static string TrimInvisible(this string text) => text.Trim(InvisibleCharacters);

    [Sql.Expression($$"""
                    coalesce(
                      nullif(trim({0} ->> {2}, {{InvisibleChars}}), ''),
                      trim(coalesce({3}, '') || nullif(trim({1} ->> {2}, {{InvisibleChars}}), '') || coalesce({4}, ''), {{InvisibleChars}}))
                    """,
        ServerSideOnly = true)]
    private static string LinkName(MultiString citationForm, MultiString lexemeForm, WritingSystemId ws, string? prefix, string? postfix) => throw new NotSupportedException();

    [Sql.Expression($$"""
                    (select w.WsId
                    from WritingSystem w
                    where w.Type = {0}
                      and not (w.WsId like '%-zxxx-%' and (w.WsId like '%-audio' or w.WsId like '%-audio-%'))
                      and trim(coalesce({1} ->> w.WsId, '') || coalesce({2} ->> w.WsId, ''), {{InvisibleChars}}) <> ''
                    order by w."Order", w.Id
                    limit 1)
                    """,
        ServerSideOnly = true)]
    private static WritingSystemId FirstVernacularWithText(WritingSystemType vernacular, MultiString citationForm, MultiString lexemeForm) => throw new NotSupportedException();

    [ExpressionMethod(nameof(QueryHeadwordWithTokensExpression))]
    public static string QueryHeadwordWithTokens(this Entry e, WritingSystemId ws) => throw new NotSupportedException();

    private static Expression<Func<Entry, WritingSystemId, string>> QueryHeadwordWithTokensExpression() =>
        (e, ws) => e.HeadwordWithTokens(ws, e.QueryMorphType());

    [ExpressionMethod(nameof(HeadwordFromMorphTypeExpression))]
    public static string HeadwordWithTokens(this Entry e, WritingSystemId ws, MorphType? morphType)
    {
        var citation = e.CitationForm[ws]?.TrimInvisible();
        if (!string.IsNullOrEmpty(citation)) return citation;
        var lexeme = e.LexemeForm[ws]?.TrimInvisible();
        if (string.IsNullOrEmpty(lexeme)) return string.Empty;
        return ((morphType?.Prefix ?? "") + lexeme + (morphType?.Postfix ?? "")).TrimInvisible();
    }

    private static Expression<Func<Entry, WritingSystemId, MorphType?, string>> HeadwordFromMorphTypeExpression() =>
        (e, ws, morphType) => e.HeadwordWithTokens(ws, morphType!.Prefix, morphType!.Postfix);

    [ExpressionMethod(nameof(HeadwordWithTokensExpression))]
    public static string HeadwordWithTokens(this Entry e, WritingSystemId ws, string? leading, string? trailing)
    {
        var citation = e.CitationForm[ws]?.TrimInvisible();
        if (!string.IsNullOrEmpty(citation)) return citation;
        var lexeme = e.LexemeForm[ws]?.TrimInvisible();
        if (string.IsNullOrEmpty(lexeme)) return string.Empty;
        return ((leading ?? "") + lexeme + (trailing ?? "")).TrimInvisible();
    }

    private static Expression<Func<Entry, WritingSystemId, string?, string?, string?>> HeadwordWithTokensExpression() =>
        (e, ws, leading, trailing) =>
            Sql.Ext.SQLite().NullIf(Json.Value(e.CitationForm, ms => ms[ws])!.TrimInvisible(), "")
            //hack using concat_ws which if the first parameter is null it will return null, if not it will join leading and trailing with the separator
            //there's a bug in the version of sqlite that we're using https://sqlite.org/forum/forumpost/52503ac21d
            //so instead of leading ?? "" we must use leading ?? " " and trim off the trailing space, same for trailing
            ?? Sql.Ext.SQLite().ConcatWs(Sql.Ext.SQLite().NullIf(Json.Value(e.LexemeForm, ms => ms[ws])!.TrimInvisible(), ""), leading ?? " ", trailing ?? " ")!.TrimInvisible();

    [ExpressionMethod(nameof(SearchHeadwords))]
    public static bool SearchHeadwords(this Entry e, string? leading, string? trailing, string query, bool matchDiacritics)
    {
        return e.CitationForm.SearchValue(query, matchDiacritics)
            || e.LexemeForm.Values.Any(kvp =>
                !kvp.Key.IsAudio &&
                string.IsNullOrEmpty(e.CitationForm[kvp.Key]?.TrimInvisible()) &&
                SqlHelpers.ContainsIgnoreCaseAccents((leading ?? "") + (kvp.Value?.TrimInvisible() ?? "") + (trailing ?? ""), query, matchDiacritics));
    }

    private static Expression<Func<Entry, string?, string?, string, bool, bool>> SearchHeadwords()
    {
        return (e, leading, trailing, query, matchDiacritics) =>
            Json.QueryEntries(e.CitationForm).Any(
                kv => !SqlHelpers.IsAudioWs(kv.Key) && SqlHelpers.ContainsIgnoreCaseAccents(kv.Value, query, matchDiacritics)) ||
            Json.QueryEntries(e.LexemeForm).Any(kv =>
                !SqlHelpers.IsAudioWs(kv.Key) &&
                string.IsNullOrEmpty((Json.At(e.CitationForm, kv.Key) ?? "").TrimInvisible()) &&
                SqlHelpers.ContainsIgnoreCaseAccents((leading ?? "") + (kv.Value ?? "").TrimInvisible() + (trailing ?? ""), query, matchDiacritics));
    }


    /// <summary>
    /// Orders matches outside of the sorted headword, lower is better: another form of the word (e.g. a lexeme form under
    /// a citation form) is 0, glosses follow by <see cref="MiniLcm.Culture.StringExtensions.GlossMatchRank"/>.
    /// </summary>
    [ExpressionMethod(nameof(FormOrGlossMatchRankExpression))]
    public static int FormOrGlossMatchRank(this Entry e, string query, bool matchDiacritics) => throw new NotSupportedException();

    private static Expression<Func<Entry, string, bool, int>> FormOrGlossMatchRankExpression() =>
        (e, query, matchDiacritics) =>
            e.LexemeForm.SearchValue(query, matchDiacritics) || e.CitationForm.SearchValue(query, matchDiacritics)
                ? 0
                : e.Senses.Min(s => SqlHelpers.GlossMatchRank(s.Gloss, query, matchDiacritics)) ?? 0; // only a form with its morph markers matches

    /// <summary>
    /// Computes headwords for all writing systems present in CitationForm or LexemeForm,
    /// applying morph tokens when CitationForm is absent.
    /// Used for in-memory population of Entry.Headword after loading from DB.
    /// </summary>
    public static MultiString ComputeHeadwords(Entry entry,
        IReadOnlyDictionary<MorphTypeKind, MorphType> morphTypeLookup)
    {
        var result = new MultiString();
        morphTypeLookup.TryGetValue(entry.MorphType, out var morphData);

        // Iterate all WS keys that have data, not just "current" vernacular WSs,
        // so we don't lose headwords for non-current or future writing systems.
        var wsIds = entry.CitationForm.Values.Keys
            .Union(entry.LexemeForm.Values.Keys)
            .Where(ws => !ws.IsAudio);

        foreach (var wsId in wsIds)
        {
            var citation = entry.CitationForm[wsId]?.TrimInvisible();
            if (!string.IsNullOrEmpty(citation))
            {
                result[wsId] = citation;
                continue;
            }

            var lexeme = entry.LexemeForm[wsId]?.TrimInvisible();
            if (!string.IsNullOrEmpty(lexeme))
            {
                var leading = morphData?.Prefix ?? "";
                var trailing = morphData?.Postfix ?? "";
                result[wsId] = (leading + lexeme + trailing).TrimInvisible();
            }
        }

        return result;
    }
}
