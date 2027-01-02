using System.Collections.Immutable;
using System.Text.Json.JsonDiffPatch;
using System.Text.Json.JsonDiffPatch.Diffs;
using System.Text.Json.JsonDiffPatch.Diffs.Formatters;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MiniLcm.Models;

namespace MiniLcm.SyncHelpers;

public abstract class CollectionDiffApi<T, TId> where TId : notnull
{
    public virtual async Task<(int Changes, T Added)> AddAndGet(T value)
    {
        var changes = await Add(value);
        return (changes, value);
    }
    // Can be implemented instead of AddAndGet for simpler DX
    public virtual Task<int> Add(T value)
    {
        throw new NotImplementedException();
    }
    public abstract Task<int> Remove(T value);
    public abstract Task<int> Replace(T before, T after);
    public abstract TId GetId(T value);
}

public abstract class ObjectWithIdCollectionDiffApi<T> : CollectionDiffApi<T, Guid> where T : IObjectWithId
{
    public override Guid GetId(T value)
    {
        return value.Id;
    }
}

public class ObjectWithIdCollectionReplaceDiffApi<T>(Func<T, T, Task<int>> ReplaceFunc) : ObjectWithIdCollectionDiffApi<T> where T : IObjectWithId
{
    public override Task<(int, T)> AddAndGet(T value)
    {
        throw new InvalidOperationException($"{nameof(AddAndGet)} should never be called");
    }

    public override Task<int> Remove(T value)
    {
        throw new InvalidOperationException($"{nameof(Remove)} should never be called");
    }

    public override async Task<int> Replace(T before, T after)
    {
        return await ReplaceFunc(before, after);
    }
}

public interface IOrderableCollectionDiffApi<T, TId> where T : IOrderableNoId where TId : notnull
{
    Task<int> Add(T value, BetweenPosition<T> between);
    Task<int> Remove(T value);
    Task<int> Move(T value, BetweenPosition<T> between);
    Task<int> Replace(T before, T after);
    TId GetId(T value);
}

public static class DiffCollection
{
    public static async Task<(int Changes, ICollection<T> Added)> DiffAndGetAdded<T, TId>(
        IList<T> before,
        IList<T> after,
        CollectionDiffApi<T, TId> diffApi) where TId : notnull
    {
        var changes = 0;
        var afterEntriesDict = after.ToDictionary(diffApi.GetId);
        List<T>? toRemove = null;

        foreach (var beforeEntry in before)
        {
            var id = diffApi.GetId(beforeEntry);
            if (afterEntriesDict.TryGetValue(id, out var afterEntry))
            {
                changes += await diffApi.Replace(beforeEntry, afterEntry);
                afterEntriesDict.Remove(id);
            }
            else
            {
                (toRemove ??= []).Add(beforeEntry);
            }
        }

        foreach (var (id, value) in afterEntriesDict)
        {
            var (addChanges, added) = await diffApi.AddAndGet(value);
            changes += addChanges;
            afterEntriesDict[id] = added;
        }

        // removes are done last to prevent cascading deletes to entities that are being moved
        // (e.g. senses being moved from a deleted entry to a new or updated entry)
        if (toRemove is not null)
        {
            foreach (var beforeEntry in toRemove)
            {
                changes += await diffApi.Remove(beforeEntry);
            }
        }

        return (changes, afterEntriesDict.Values);
    }


    public static async Task<int> Diff<T, TId>(
        IList<T> before,
        IList<T> after,
        CollectionDiffApi<T, TId> diffApi) where TId : notnull
    {
        var (changes, _) = await DiffAndGetAdded(before, after, diffApi);
        return changes;
    }

    /// <param name="places">For when two flat lists don't say enough about what was moved, and where to</param>
    public static async Task<int> DiffOrderable<T, TId>(
        IList<T> before,
        IList<T> after,
        IOrderableCollectionDiffApi<T, TId> diffApi,
        KnownPlaces<T>? places = null) where T : IOrderableNoId where TId : notnull
    {
        var changes = 0;

        var positionDiffs = places is null ? DiffPositions(before, after, diffApi.GetId) : DiffPositions(before, after, diffApi.GetId, places);
        if (positionDiffs is not null)
        {
            // The positive keys in positionDiffs are the indexes of added or moved items. I.e. they're the unstable ones.
            // Deleted items are given a negative index. So, they aren't picked up here. They also don't exist in the after list, so they're not relevant.
            var stableIds = after.Where((_, i) => !positionDiffs.ContainsKey(i))
                .Select(diffApi.GetId)
                .ToHashSet();

            foreach (var (_, diff) in positionDiffs)
            {
                switch (diff.Kind)
                {
                    case PositionDiffKind.Move:
                        var movedEntry = after[diff.Index];
                        var between = GetStableBetween(diff.Index, after, stableIds, diffApi.GetId, places);
                        // without neighbors, it is where it should be
                        if (places is null || between is not { Previous: null, Next: null }) changes += await diffApi.Move(movedEntry, between);
                        stableIds.Add(diffApi.GetId(movedEntry));
                        break;
                    case PositionDiffKind.Remove:
                        changes += await diffApi.Remove(before[diff.Index]);
                        break;
                    case PositionDiffKind.Add:
                        var addedEntry = after[diff.Index];
                        between = GetStableBetween(diff.Index, after, stableIds, diffApi.GetId, places);
                        changes += await diffApi.Add(addedEntry, between);
                        stableIds.Add(diffApi.GetId(addedEntry));
                        break;
                    default:
                        throw new InvalidOperationException($"Unsupported position diff kind {diff.Kind}");
                }
            }
        }

        var afterEntriesDict = after.ToDictionary(diffApi.GetId);
        foreach (var beforeEntry in before)
        {
            if (afterEntriesDict.TryGetValue(diffApi.GetId(beforeEntry), out var afterEntry))
            {
                changes += await diffApi.Replace(beforeEntry, afterEntry);
            }
        }

        return changes;
    }

    private static BetweenPosition<T> GetStableBetween<T, TId>(int i, IList<T> current, HashSet<TId> stable, Func<T, TId> getId, KnownPlaces<T>? places) where TId : notnull
    {
        T? previous = default;
        T? next = default;
        var moreToCome = 0;
        for (var j = i - 1; j >= 0; j--)
        {
            if (IsNeighbor(current[j]))
            {
                previous = current[j];
                break;
            }
        }
        for (var j = i + 1; j < current.Count; j++)
        {
            if (IsNeighbor(current[j]))
            {
                next = current[j];
                moreToCome = j - i - 1;
                break;
            }
        }
        return new BetweenPosition<T>(previous, next) { MoreToCome = moreToCome };

        bool IsNeighbor(T item) => stable.Contains(getId(item)) && (places is null || Equals(places.GetGroup(item), places.GetGroup(current[i])));
    }

    private static ImmutableSortedDictionary<int, PositionDiff> DiffPositions<T, TId>(
        IList<T> before,
        IList<T> after,
        Func<T, TId> getId,
        KnownPlaces<T> places) where TId : notnull
    {
        var beforeIds = before.Select(getId).ToHashSet();
        var afterIds = after.Select(getId).ToHashSet();
        return before.Index().Where(item => !afterIds.Contains(getId(item.Item))).Select(item => new PositionDiff(item.Index, PositionDiffKind.Remove))
            .Concat(after.Index().Where(item => !places.Stays(item.Item))
                .Select(item => new PositionDiff(item.Index, beforeIds.Contains(getId(item.Item)) ? PositionDiffKind.Move : PositionDiffKind.Add)))
            .ToImmutableSortedDictionary(diff => diff.SortIndex, diff => diff);
    }

    /// <summary>The indexes of the heaviest chain in which each item may follow the one before it</summary>
    internal static HashSet<int> LongestChain(int count, Func<int, int> getWeight, Func<int, int, bool> mayFollow)
    {
        // for each item, the best chain that ends with it
        var chains = new (int Weight, int Previous)[count];
        var best = -1;
        for (var i = 0; i < count; i++)
        {
            var previous = -1;
            for (var j = 0; j < i; j++)
            {
                if ((previous < 0 || chains[j].Weight > chains[previous].Weight) && mayFollow(j, i)) previous = j;
            }
            chains[i] = ((previous < 0 ? 0 : chains[previous].Weight) + getWeight(i), previous);
            if (best < 0 || chains[i].Weight > chains[best].Weight) best = i;
        }
        HashSet<int> chain = [];
        for (var i = best; i >= 0; i = chains[i].Previous) chain.Add(i);
        return chain;
    }

    private static ImmutableSortedDictionary<int, PositionDiff>? DiffPositions<T, TId>(
        IList<T> before,
        IList<T> after,
        Func<T, TId> getId) where TId : notnull
    {
        // Map TIds to integers for JSON serialization (supports non-Guid ID types like tuples)
        var idToInt = new Dictionary<TId, int>();
        int idx = 0;
        foreach (var item in before)
        {
            var id = getId(item);
            if (!idToInt.ContainsKey(id)) idToInt[id] = idx++;
        }
        foreach (var item in after)
        {
            var id = getId(item);
            if (!idToInt.ContainsKey(id)) idToInt[id] = idx++;
        }

        var beforeJson = new JsonArray([.. before.Select(item => JsonValue.Create(idToInt[getId(item)]))]);
        var afterJson = new JsonArray([.. after.Select(item => JsonValue.Create(idToInt[getId(item)]))]);
        return JsonDiffPatcher.Diff(beforeJson, afterJson, DiffFormatter.Instance);
    }

#pragma warning disable IDE0072 // Add missing cases
    /// <summary>
    /// Formats Json array diffs into a list sorted by:
    /// - deletes first (with arbitrary negative indexes)
    /// - added and moved in order of new/current index (using current index)
    /// </summary>
    private class DiffFormatter : IJsonDiffDeltaFormatter<ImmutableSortedDictionary<int, PositionDiff>>
    {
        public static readonly DiffFormatter Instance = new();

        private DiffFormatter() { }

        public ImmutableSortedDictionary<int, PositionDiff>? Format(ref JsonDiffDelta delta, JsonNode? left)
        {
            if (delta.Kind == DeltaKind.None) return null;

            return delta.GetArrayChangeEnumerable().Select(change =>
            {
                return change.Diff.Kind switch
                {
                    DeltaKind.ArrayMove => new PositionDiff(change.Diff.GetNewIndex(), PositionDiffKind.Move),
                    DeltaKind.Added => new PositionDiff(change.Index, PositionDiffKind.Add),
                    DeltaKind.Deleted => new PositionDiff(change.Index, PositionDiffKind.Remove),
                    _ => throw new InvalidOperationException("Only array diff results are supported"),
                };
            }).ToImmutableSortedDictionary(diff => diff.SortIndex, diff => diff);
        }
    }
#pragma warning restore IDE0072 // Add missing cases
}

/// <param name="Stays">whether the item was there before and isn't moved</param>
/// <param name="GetGroup">Items are only put next to those of the same group. The others are, or will be, somewhere else.</param>
public record KnownPlaces<T>(Func<T, bool> Stays, Func<T, object?> GetGroup);

public enum PositionDiffKind { Add, Remove, Move }
public record PositionDiff(int Index, PositionDiffKind Kind)
{
    // Indexes for add and move operations represent final positions.
    // I.e. the order of the diffs doesn't really have meaning, but rather the caller is expected to make sure that's where the item ends up.
    // Also, final position indexes might not yet exist in the current list.

    // So, the easiest way to make sure the caller will be able to apply the diffs sequentially is to order them so that:
    // - Deletes happens first
    // - Adds and moves are then ordered by the new index (i.e. we work from front to back)
    public int SortIndex => Kind == PositionDiffKind.Remove ? -Index - 1 : Index;
}

public record BetweenPosition<T>(T? Previous, T? Next)
{
    /// <summary>
    /// How many more items the caller puts between this one and <see cref="Next"/> right after it. The CRDT leaves room for them:
    /// if each took half of what is left, about 50 would use up the precision of a double and the rest would share a position.
    /// Not stored: a change with a <see cref="BetweenPosition"/> has to pick the same position in every version.
    /// </summary>
    [JsonIgnore]
    public int MoreToCome { get; init; }

    public async Task<BetweenPosition> MapAsync(Func<T, Task<Guid?>> map)
    {
        return new BetweenPosition(
            Previous is null ? null : await map(Previous),
            Next is null ? null : await map(Next)) { MoreToCome = MoreToCome };
    }
}
public record BetweenPosition(Guid? Previous, Guid? Next) : BetweenPosition<Guid?>(Previous, Next);
