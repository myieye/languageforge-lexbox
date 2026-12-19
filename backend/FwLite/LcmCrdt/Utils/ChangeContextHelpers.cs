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

    /// <summary>more pictures than one sense ever held, which bounds the search for a <see cref="Picture.LegacyId"/></summary>
    private const int MaxLegacyPictureIndex = 1000;

    /// <summary>
    /// The pictures a legacy sense picture change means by <paramref name="pictureId"/>, ordered as the sense listed them.
    /// A <see cref="Changes.CreateSenseChange"/> could store a picture without an id, and changes then named it by the
    /// empty id: a remove hit every such picture, an update or reorder the first. Replay gives those pictures a
    /// <see cref="Picture.LegacyId"/>, so the empty id resolves to the ones this sense still has.
    /// </summary>
    public static async ValueTask<List<Guid>> ResolveLegacyPictureIds(this IChangeContext context, Guid senseId, Guid pictureId)
    {
        if (pictureId != Guid.Empty) return [pictureId];
        var pictures = await context.GetPicturesOfSense(senseId);
        if (pictures.Count == 0) return [];
        var legacyIndex = Enumerable.Range(0, MaxLegacyPictureIndex).ToDictionary(i => Picture.LegacyId(senseId, i));
        //ties go by legacy index, i.e. the order the sense stored them in, not by the hashed ids
        return pictures.Where(p => legacyIndex.ContainsKey(p.Id))
            .OrderBy(p => p.Order).ThenBy(p => legacyIndex[p.Id])
            .Select(p => p.Id)
            .ToList();
    }

    public static IAsyncEnumerable<T> GetObjectsOfType<T>(this IChangeContext context)
        where T : class, IObjectWithId
    {
        return context.GetObjectsOfType<T>(MiniLcmCrdtAdapter.GetObjectTypeName(typeof(T)));
    }
}
