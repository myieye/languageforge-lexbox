using MiniLcm;
using MiniLcm.Culture;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Api;

internal static class Sorting
{
    public static IEnumerable<ILexEntry> ApplyHeadwordOrder(this IEnumerable<ILexEntry> entries, SortOptions order, int sortWsHandle, IComparer<string?> headwordComparer, int stemSecondaryOrder)
    {
        if (order.Ascending)
        {
            return entries
                .OrderBy(e => e.LexEntryHeadword(sortWsHandle, applyMorphTokens: false), headwordComparer)
                .ThenBy(e => e.PrimaryMorphType?.SecondaryOrder ?? stemSecondaryOrder)
                .ThenBy(e => e.HomographNumber)
                .ThenBy(e => e.Id.Guid);
        }
        else
        {
            return entries
                .OrderByDescending(e => e.LexEntryHeadword(sortWsHandle, applyMorphTokens: false), headwordComparer)
                .ThenByDescending(e => e.PrimaryMorphType?.SecondaryOrder ?? stemSecondaryOrder)
                .ThenByDescending(e => e.HomographNumber)
                .ThenByDescending(e => e.Id.Guid);
        }
    }

    /// <summary>
    /// Rough emulation of FTS search relevance. Headword matches come first, preferring
    /// prefix matches (e.g. when searching "tan" then "tanan" is before "matan"), then exact diacritic matches,
    /// then shorter, then alphabetical. Glosses follow, exact ones first.
    /// See also: EntrySearchService.FilterAndRank for the FTS-based equivalent in LcmCrdt.
    /// </summary>
    public static IEnumerable<ILexEntry> ApplyRoughBestMatchOrder(this IEnumerable<ILexEntry> entries, SortOptions order, int sortWsHandle, IComparer<string?> headwordComparer, int stemSecondaryOrder, string? query, bool matchDiacritics, Func<ILexEntry, int>? otherMatchRank = null)
    {
        // otherMatchRank orders the entries whose headword doesn't match
        var projected = entries.Select(e =>
        {
            var rank = e.LexEntryHeadword(sortWsHandle, applyMorphTokens: true) is { } headwordWithTokens && !string.IsNullOrEmpty(query)
                ? StringExtensions.HeadwordMatchRank(headwordWithTokens, query, matchDiacritics)
                : StringExtensions.NoHeadwordMatch;
            var headword = e.LexEntryHeadword(sortWsHandle, applyMorphTokens: false);
            return (
                Entry: e,
                Headword: headword,
                // In characters, as SQLite counts them. A letter outside the first Unicode plane is two chars
                Length: headword?.EnumerateRunes().Count() ?? 0,
                Rank: rank,
                OtherRank: rank == StringExtensions.NoHeadwordMatch ? otherMatchRank?.Invoke(e) : null);
        });
        if (order.Ascending)
        {
            return projected
                .OrderBy(x => x.Rank)
                .ThenBy(x => x.OtherRank)
                .ThenBy(x => x.Length)
                .ThenBy(x => x.Headword, headwordComparer)
                .ThenBy(x => x.Entry.PrimaryMorphType?.SecondaryOrder ?? stemSecondaryOrder)
                .ThenBy(x => x.Entry.HomographNumber)
                .ThenBy(x => x.Entry.Id.Guid)
                .Select(x => x.Entry);
        }
        else
        {
            return projected
                .OrderByDescending(x => x.Rank)
                .ThenByDescending(x => x.OtherRank)
                .ThenByDescending(x => x.Length)
                .ThenByDescending(x => x.Headword, headwordComparer)
                .ThenByDescending(x => x.Entry.PrimaryMorphType?.SecondaryOrder ?? stemSecondaryOrder)
                .ThenByDescending(x => x.Entry.HomographNumber)
                .ThenByDescending(x => x.Entry.Id.Guid)
                .Select(x => x.Entry);
        }
    }
}
