using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using Microsoft.EntityFrameworkCore;

namespace LcmCrdt.MiniLcmImp;

public class CrdtReviewApi(
    IDbContextFactory<LcmCrdtDbContext> dbContextFactory,
    ReviewQueries reviewQueries,
    CrdtEntryApi entryApi,
    HarmonyChangeWriter harmonyChangeWriter)
{
    public async Task<EntryWithReview?> GetEntryWithReview(Guid id)
    {
        //in this order: a change that arrives in between is then in the entry but not in Seen, which only asks for another look
        var review = (await GetEntryReviews([id])).Single();
        var entry = await entryApi.GetEntry(id);
        return entry is null ? null : new EntryWithReview(entry, review);
    }

    public async Task<EntryReview[]> GetEntryReviews(IReadOnlyCollection<Guid> entryIds)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        return await reviewQueries.GetReviews(dbContext, entryIds);
    }

    public async Task<bool> HasReviewMarks()
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync();
        return await dbContext.ReviewMarks.AnyAsync(m => m.Seen != null);
    }

    public async Task<int> MarkReviewed(IReadOnlyCollection<CheckedEntry> entries)
    {
        //a mark without the list would ask for another check at once
        if (entries.Any(e => e.Seen is null)) throw new ArgumentException($"{nameof(CheckedEntry.Seen)} is missing", nameof(entries));
        var seen = entries.ToDictionary(e => e.EntryId, e => e.Seen);
        var toMark = (await GetEntryReviews(seen.Keys)).Where(r => r.State != ReviewState.Reviewed).Select(r => r.EntryId).ToArray();
        var changes = toMark.Select(id => new SetReviewMarkChange(ReviewMark.IdFor(id), id, seen[id])).ToArray();
        await harmonyChangeWriter.AddChanges(changes);
        return changes.Length;
    }

    public async Task RemoveReviewMark(Guid entryId)
    {
        if ((await GetEntryReviews([entryId])).Single().State == ReviewState.NotReviewed) return;
        await harmonyChangeWriter.AddChange(new SetReviewMarkChange(ReviewMark.IdFor(entryId), entryId, null, removed: true));
    }
}
