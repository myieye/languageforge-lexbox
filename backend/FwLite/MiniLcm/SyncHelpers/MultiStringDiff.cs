using MiniLcm.Models;
using MiniLcm.RichText;
using SystemTextJsonPatch.Operations;

namespace MiniLcm.SyncHelpers;

public static class MultiStringDiff
{
    public static IEnumerable<Operation<T>> GetMultiStringDiff<T>(string path,
        MultiString before,
        MultiString after) where T : class
    {
        var afterKeys = after.Values.Keys.ToHashSet();
        foreach (var (key, beforeValue) in before.Values)
        {
            if (after.Values.TryGetValue(key, out var afterValue))
            {
                if (!beforeValue.Equals(afterValue))
                    yield return new Operation<T>("replace", $"/{path}/{key}", null, afterValue);
            }
            else
            {
                yield return new Operation<T>("remove", $"/{path}/{key}", null);
            }

            afterKeys.Remove(key);
        }

        foreach (var key in afterKeys)
        {
            yield return new Operation<T>("add", $"/{path}/{key}", null, after.Values[key]);
        }
    }

    public static IEnumerable<Operation<T>> GetMultiStringDiff<T>(string path,
        RichMultiString before,
        RichMultiString after) where T : class
    {
        var afterKeys = after.Keys.ToHashSet();
        foreach (var (key, beforeValue) in before)
        {
            if (after.TryGetValue(key, out var afterValue))
            {
                //todo this could be more specific, eg check each property and only generate operations for specific properties
                if (HasChanged(beforeValue, afterValue, out var newValue))
                    yield return new Operation<T>("replace", $"/{path}/{key}", null, newValue);
            }
            else
            {
                yield return new Operation<T>("remove", $"/{path}/{key}", null);
            }

            afterKeys.Remove(key);
        }

        foreach (var key in afterKeys)
        {
            yield return new Operation<T>("add", $"/{path}/{key}", null, after[key]);
        }
    }

    /// <summary>
    /// A damaged object id on one side is no change, and never replaces the good one
    /// </summary>
    internal static bool HasChanged(RichString? before, RichString? after, out RichString? newValue)
    {
        newValue = after;
        if (Equals(before, after)) return false;
        if (before is null || after is null) return true;
        newValue = after.RestoreFrom(before);
        return !before.RestoreFrom(after).Equals(newValue);
    }
}
