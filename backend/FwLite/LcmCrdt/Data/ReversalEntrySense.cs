namespace LcmCrdt.Data;

/// <summary>
/// Finds the reversal entries of a sense, which are stored the other way round, in <see cref="ReversalEntry.SenseIds"/>.
/// Triggers on that table fill this one, so it is right whoever writes the row, also after a late commit or when snapshots are regenerated.
/// See the AddReversalEntries migration.
/// </summary>
public class ReversalEntrySense
{
    public Guid SenseId { get; set; }
    public Guid ReversalEntryId { get; set; }
}
