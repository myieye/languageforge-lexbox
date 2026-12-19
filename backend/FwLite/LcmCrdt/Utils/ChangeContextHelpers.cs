using LcmCrdt.Objects;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Utils;

public static class ChangeContextHelpers
{
    public static async ValueTask<bool> IsObjectDeleted(this IChangeContext context, Guid? entityId)
    {
        return entityId is null || await context.IsObjectDeleted(entityId.Value);
    }

    public static async ValueTask<Guid?> DeletedAsNull(this IChangeContext context, Guid? entityId)
    {
        if (entityId is null) return null;
        return await context.IsObjectDeleted(entityId.Value) ? null : entityId;
    }

    public static async IAsyncEnumerable<T> FilterDeleted<T>(this IChangeContext context, IEnumerable<T> entities)
        where T : IObjectWithId
    {
        foreach (var objectWithId in entities)
        {
            if (await context.IsObjectDeleted(objectWithId.Id)) continue;
            yield return objectWithId;
        }
    }

    /// <summary>
    /// A copy of the entity as it is now, or null when it never existed or is deleted. Use it wherever a change keeps a
    /// copy of another entity: the copy has to come from the current state, never from the change's own payload, which
    /// is the author's copy and may be older. The returned object is a copy, so it can be kept and changed.
    /// </summary>
    public static async ValueTask<T?> GetLiveCopy<T>(this IChangeContext context, Guid entityId)
        where T : class, IObjectWithId<T>
    {
        var current = await context.GetCurrent<T>(entityId);
        return current is null or { DeletedAt: not null } ? null : current.Copy();
    }

    /// <summary><see cref="GetLiveCopy{T}"/> of each item, skipping those that don't exist or are deleted</summary>
    public static async ValueTask<List<T>> GetLiveCopies<T>(this IChangeContext context, IEnumerable<T> items)
        where T : class, IObjectWithId<T>
    {
        List<T> copies = [];
        foreach (var item in items)
        {
            if (await context.GetLiveCopy<T>(item.Id) is { } copy) copies.Add(copy);
        }
        return copies;
    }

    /// <summary>the pictures a sense owns now, in no particular order</summary>
    public static async ValueTask<List<Picture>> GetPicturesOfSense(this IChangeContext context, Guid senseId)
    {
        List<Picture> pictures = [];
        await foreach (var referrer in context.GetObjectsReferencing(senseId))
        {
            if (referrer is Picture { DeletedAt: null } picture && picture.SenseId == senseId) pictures.Add(picture);
        }
        return pictures;
    }

    public static IAsyncEnumerable<T> GetObjectsOfType<T>(this IChangeContext context)
        where T : class, IObjectWithId
    {
        return context.GetObjectsOfType<T>(MiniLcmCrdtAdapter.GetObjectTypeName(typeof(T)));
    }
}
