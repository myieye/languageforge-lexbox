using LinqToDB;
using MiniLcm.Culture;

namespace LcmCrdt.Data;

public static class Sorting
{
    public static IQueryable<Entry> ApplyHeadwordOrder(this IQueryable<Entry> entries, ITable<MorphType> morphTypes, SortOptions order, string? query = null)
    {
        var stemOrder = morphTypes.Where(m => m.Kind == MorphTypeKind.Stem).Select(m => m.SecondaryOrder);
        if (order.Ascending)
        {
            return
                from entry in entries
                orderby
                    entry.Headword(order.WritingSystem).CollateUnicode(order.WritingSystem),
                    morphTypes.Where(m => m.Kind == entry.MorphType)
                        .Select(m => (int?)m.SecondaryOrder).FirstOrDefault() ?? stemOrder.FirstOrDefault(),
                    entry.HomographNumber,
                    entry.Id
                select entry;
        }
        else
        {
            return
                from entry in entries
                orderby
                    entry.Headword(order.WritingSystem).CollateUnicode(order.WritingSystem) descending,
                    (morphTypes.Where(m => m.Kind == entry.MorphType)
                        .Select(m => (int?)m.SecondaryOrder).FirstOrDefault() ?? stemOrder.FirstOrDefault()) descending,
                    entry.HomographNumber descending,
                    entry.Id descending
                select entry;
        }
    }

    /// <summary>In the order of <see cref="ApplyHeadwordOrder"/>, except among words with the same headword</summary>
    internal static IQueryable<Entry> ApplyOnlyHeadwordOrder(this IQueryable<Entry> entries, SortOptions order) => order.Ascending
        ? entries.OrderBy(e => e.Headword(order.WritingSystem).CollateUnicode(order.WritingSystem))
        : entries.OrderByDescending(e => e.Headword(order.WritingSystem).CollateUnicode(order.WritingSystem));

    /// <summary>Rows without a gloss come last, by headword.</summary>
    internal static IQueryable<SenseRow> ApplyGlossOrder(this IQueryable<SenseRow> rows, ITable<MorphType> morphTypes, WritingSystemId glossWs, WritingSystemId headwordWs)
    {
        var stemOrder = morphTypes.Where(m => m.Kind == MorphTypeKind.Stem).Select(m => m.SecondaryOrder);
        return
            from row in rows
            orderby
                row.Gloss == "" ? 1 : 0,
                row.Gloss.CollateUnicode(glossWs),
                row.Entry.Headword(headwordWs).CollateUnicode(headwordWs),
                morphTypes.Where(m => m.Kind == row.Entry.MorphType)
                    .Select(m => (int?)m.SecondaryOrder).FirstOrDefault() ?? stemOrder.FirstOrDefault(),
                row.Entry.HomographNumber,
                row.Entry.Id,
                row.Sense!.Order,
                row.Sense!.Id
            select row;
    }

    /// <summary>
    /// Rough search relevance for when FTS is unavailable. Headword matches come first, preferring
    /// prefix matches (e.g. when searching "tan" then "tanan" is before "matan"), then exact diacritic matches,
    /// then shorter, then alphabetical. Glosses follow, exact ones first.
    /// See also: <see cref="FullTextSearch.EntrySearchService.FilterAndRank"/> for the FTS-based equivalent.
    /// </summary>
    public static IQueryable<Entry> ApplyRoughBestMatchOrder(this IQueryable<Entry> entries, ITable<MorphType> morphTypes, SortOptions order, string? query, bool matchDiacritics)
    {
        var stemOrder = morphTypes.Where(m => m.Kind == MorphTypeKind.Stem).Select(m => m.SecondaryOrder);
        if (order.Ascending)
        {
            return
                from e in entries
                join mt in morphTypes on e.MorphType equals mt.Kind into mtGroup
                from mt in mtGroup.DefaultIfEmpty()
                orderby
                    SqlHelpers.HeadwordMatchRank(e.HeadwordWithTokens(order.WritingSystem, mt.Prefix, mt.Postfix), query, matchDiacritics),
                    (string.IsNullOrEmpty(query) || SqlHelpers.HeadwordMatchRank(e.HeadwordWithTokens(order.WritingSystem, mt.Prefix, mt.Postfix), query, matchDiacritics) != StringExtensions.NoHeadwordMatch
                        ? 0 : e.FormOrGlossMatchRank(query, matchDiacritics)),
                    e.Headword(order.WritingSystem).Length,
                    e.Headword(order.WritingSystem).CollateUnicode(order.WritingSystem),
                    mt != null ? mt.SecondaryOrder : stemOrder.FirstOrDefault(),
                    e.HomographNumber,
                    e.Id
                select e;
        }
        else
        {
            return
                from e in entries
                join mt in morphTypes on e.MorphType equals mt.Kind into mtGroup
                from mt in mtGroup.DefaultIfEmpty()
                orderby
                    SqlHelpers.HeadwordMatchRank(e.HeadwordWithTokens(order.WritingSystem, mt.Prefix, mt.Postfix), query, matchDiacritics) descending,
                    (string.IsNullOrEmpty(query) || SqlHelpers.HeadwordMatchRank(e.HeadwordWithTokens(order.WritingSystem, mt.Prefix, mt.Postfix), query, matchDiacritics) != StringExtensions.NoHeadwordMatch
                        ? 0 : e.FormOrGlossMatchRank(query, matchDiacritics)) descending,
                    e.Headword(order.WritingSystem).Length descending,
                    e.Headword(order.WritingSystem).CollateUnicode(order.WritingSystem) descending,
                    (mt != null ? mt.SecondaryOrder : stemOrder.FirstOrDefault()) descending,
                    e.HomographNumber descending,
                    e.Id descending
                select e;
        }
    }
}
