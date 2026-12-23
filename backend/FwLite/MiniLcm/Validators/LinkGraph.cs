namespace MiniLcm.Validators;

/// <summary>Loops in links between entries, e.g. from a complex form to its components.</summary>
public static class LinkGraph
{
    /// <param name="FromEntryId">the complex form</param>
    /// <param name="ToEntryId">the component, or the entry of the component sense</param>
    /// <param name="ToSense">the link points at a sense of <paramref name="ToEntryId"/></param>
    public readonly record struct Link(Guid FromEntryId, Guid ToEntryId, bool ToSense);

    /// <summary>
    /// Whether the candidate closes a loop back to its own entry.
    /// </summary>
    /// <param name="throughSenses">
    /// True is the rule for users: every link counts.
    /// False is the rule for replaying changes: links to senses never make a loop, except to the entry's own sense.
    /// FieldWorks can hold loops through a sense, so dropping one here would delete it there on the next sync.
    /// </param>
    public static async ValueTask<bool> WouldCreateLoop(Link candidate,
        Func<Guid, IAsyncEnumerable<Link>> linksFrom,
        bool throughSenses)
    {
        if (candidate.ToEntryId == candidate.FromEntryId) return true;
        if (candidate.ToSense && !throughSenses) return false;

        HashSet<Guid> visited = [candidate.ToEntryId];
        Queue<Guid> queue = new(visited);
        while (queue.TryDequeue(out var entryId))
        {
            await foreach (var link in linksFrom(entryId))
            {
                if (link.ToSense && !throughSenses) continue;
                if (link.ToEntryId == candidate.FromEntryId) return true;
                if (visited.Add(link.ToEntryId)) queue.Enqueue(link.ToEntryId);
            }
        }
        return false;
    }
}
