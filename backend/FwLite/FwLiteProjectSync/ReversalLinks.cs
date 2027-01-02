using FwDataMiniLcmBridge.Api;
using LcmCrdt;
using MiniLcm.Models;

namespace FwLiteProjectSync;

/// <summary>
/// When FieldWorks deletes a sense, its reversal entries lose the link to it. A CRDT entry keeps the link, hidden until the sense is restored.
/// The sync then creates the sense in FieldWorks again, so it has to bring the links back too, as undoing the delete in FieldWorks does.
/// The link of a merged sense stays like that as well, as long as FieldWorks links the one that it became part of.
/// </summary>
/// <remarks>Create it before the sync writes the entries to FwData, while that still has the links of what was deleted in the CRDT.</remarks>
internal class ReversalLinks
{
    private readonly CrdtMiniLcmApi _crdt;
    private readonly FwDataMiniLcmApi _fwData;
    private readonly HashSet<Guid> _restored;
    private readonly HashSet<Guid> _deleted;
    private readonly Dictionary<Guid, List<Guid>> _linksBeforeDelete = [];
    private Dictionary<Guid, Guid> _merged = [];

    public ReversalLinks(CrdtMiniLcmApi crdt, FwDataMiniLcmApi fwData, Entry[] fwDataEntries, Entry[] crdtEntries)
    {
        _crdt = crdt;
        _fwData = fwData;
        var fwDataSenseIds = SenseIds(fwDataEntries);
        var crdtSenseIds = SenseIds(crdtEntries);
        // or new, but then no entry has them
        _restored = [.. crdtSenseIds.Except(fwDataSenseIds)];
        _deleted = [.. fwDataSenseIds.Except(crdtSenseIds)];
        if (_deleted.Count > 0) _linksBeforeDelete = fwData.ReadReversalEntries().Entries.ToDictionary(e => e.Id, e => e.SenseIds);
    }

    private static HashSet<Guid> SenseIds(Entry[] entries) => [.. entries.SelectMany(e => e.Senses).Select(s => s.Id)];

    /// <summary>What to compare FieldWorks with: also has the links of the senses that this sync deletes in FwData, and of merged ones</summary>
    public IAsyncEnumerable<ReversalEntry> ReadCrdt() => _crdt.GetReversalEntries(_deleted.Union(_merged.Keys).ToHashSet());

    /// <summary>
    /// Links the senses that this sync created in FwData to the reversal entries that the CRDT has for them. An entry that FieldWorks deleted stays deleted.
    /// </summary>
    /// <param name="crdtEntries">as FwData has them by now</param>
    /// <returns>FieldWorks' entries as the CRDT should have them</returns>
    public async Task<(ReversalEntry[] Entries, HashSet<Guid> UnreadIds, int Changes)> Restore(Entry[] crdtEntries, RecordingMiniLcmApi? dryRun)
    {
        var crdtSenseIds = SenseIds(crdtEntries);
        var (entries, unreadIds) = _fwData.ReadReversalEntries();
        _merged = await _crdt.Merges.GetMergedWithReversalLinks();
        var crdtLinks = _restored.Count == 0 && _merged.Count == 0 ? [] : await ReadCrdt().ToDictionaryAsync(e => e.Id, e => e.SenseIds);
        var changes = 0;
        foreach (var entry in entries)
        {
            // A sense that the CRDT doesn't have would look like a new link at every sync
            entry.SenseIds.RemoveAll(id => !crdtSenseIds.Contains(id));
            if (crdtLinks.TryGetValue(entry.Id, out var links) && PutBack(entry.SenseIds, links, _restored) is { Length: > 0 } added)
            {
                changes++;
                if (dryRun is null) _fwData.AddReversalLinks(entry.Id, entry.SenseIds, added);
                else dryRun.RunRecords.Add(new(nameof(_fwData.AddReversalLinks), $"Link reversal entry {string.Join(", ", entry.Form.Values.Values)} to {string.Join(", ", added)}"));
            }
            // So that a restore finds what FieldWorks changed before this sync deleted the sense there
            if (_linksBeforeDelete.TryGetValue(entry.Id, out var linksBefore)) PutBack(entry.SenseIds, linksBefore, _deleted);
            // One that FieldWorks took off the remaining sense goes. If that is deleted too, nobody could
            if (links is not null) PutBack(entry.SenseIds, links, [.. links.Where(id => _merged.TryGetValue(id, out var intoId) && (entry.SenseIds.Contains(intoId) || !crdtSenseIds.Contains(intoId)))]);
        }
        return (entries, [.. unreadIds], changes);
    }

    /// <summary>Adds the given senses that are missing, each behind the nearest one that comes before it in the source</summary>
    private static Guid[] PutBack(List<Guid> senseIds, List<Guid> source, HashSet<Guid> toPutBack)
    {
        var added = source.Where(id => toPutBack.Contains(id) && !senseIds.Contains(id)).ToArray();
        foreach (var id in added)
        {
            var previous = source.Take(source.IndexOf(id)).Reverse().Select(before => senseIds.IndexOf(before)).FirstOrDefault(i => i >= 0, -1);
            senseIds.Insert(previous + 1, id);
        }
        return added;
    }
}
