using LcmCrdt.Changes.Merging;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Repeats a difference in what is stored inside a merged entry or sense in the one it was merged into: publications and complex form types,
/// or semantic domains and pictures. What that one has itself stays. Changes nothing else, so what somebody removed there since doesn't come back.
/// A dynamic change: <see cref="MergeReactions"/> emits it, it is never authored or stored.
/// </summary>
/// <param name="before">null when nothing was passed on yet</param>
/// <param name="after">null when all of it is taken back</param>
public class PassOnMergedChange<T>(Guid entityId, T? before, T? after) : EditChange<T>(entityId)
    where T : class, IMergeable
{
    public override async ValueTask ApplyChange(T entity, IChangeContext context)
    {
        if (before is null) entity.MergedHere = [.. (entity.MergedHere ?? []).Union([after!.Id])];
        if (after is null) entity.MergedHere = entity.MergedHere?.Where(id => id != before!.Id).ToArray() is { Length: > 0 } left ? left : null;
        entity.FromMerged ??= [];
        switch (entity, before, after)
        {
            case (Entry entry, var had, var has):
                await PassOn(entry, entry.PublishIn, (had as Entry)?.PublishIn, (has as Entry)?.PublishIn, context.GetLiveCopy<Publication>);
                await PassOn(entry, entry.ComplexFormTypes, (had as Entry)?.ComplexFormTypes, (has as Entry)?.ComplexFormTypes, context.GetLiveCopy<ComplexFormType>);
                break;
            case (Sense sense, var had, var has):
                sense.SemanticDomains = [.. sense.SemanticDomains];
                await PassOn(sense, sense.SemanticDomains, (had as Sense)?.SemanticDomains, (has as Sense)?.SemanticDomains, context.GetLiveReference);
                PassOnPictures(sense.Pictures, (had as Sense)?.Pictures ?? [], (has as Sense)?.Pictures ?? []);
                break;
        }
        if (entity.FromMerged.Count == 0) entity.FromMerged = null;
    }

    private async ValueTask PassOn<TItem>(IMergeable into, IList<TItem> items, IEnumerable<TItem>? had, IEnumerable<TItem>? has, Func<Guid, ValueTask<TItem?>> getLive)
        where TItem : class, IObjectWithId
    {
        var hadIds = had?.Select(i => i.Id).ToArray() ?? [];
        var hasIds = has?.Select(i => i.Id).ToArray() ?? [];
        foreach (var id in hasIds.Union(hadIds))
        {
            var (hadFrom, hasFrom) = (Sources(before, hadIds, id), Sources(after, hasIds, id));
            var item = items.FirstOrDefault(i => i.Id == id);
            var sources = item is null ? [] : into.FromMerged!.GetValueOrDefault(id);
            if (sources is null) continue; // its own
            var gained = hasFrom.Except(hadFrom).ToArray();
            if (item is null && gained.Length > 0 && (item = await getLive(id)) is not null) items.Add(item);
            Guid[] from = item is null ? [] : [.. sources.Union(gained).Except(hadFrom.Except(hasFrom))];
            if (from.Length > 0) into.FromMerged![id] = from;
            else
            {
                into.FromMerged!.Remove(id);
                if (item is not null) items.Remove(item);
            }
        }
    }

    private static Guid[] Sources(T? merged, Guid[] ids, Guid id)
    {
        if (merged is null || !ids.Contains(id)) return [];
        return merged.FromMerged?.GetValueOrDefault(id) ?? [merged.Id];
    }

    private static void PassOnPictures(List<Picture> pictures, List<Picture> had, List<Picture> has)
    {
        pictures.RemoveAll(p => had.Any(h => h.Id == p.Id) && has.All(h => h.Id != p.Id));
        var order = pictures.Select(p => p.Order).DefaultIfEmpty().Max();
        foreach (var picture in has.Order(Comparer<Picture>.Create(Picture.ComparePictures)))
        {
            var old = had.FirstOrDefault(p => p.Id == picture.Id);
            var index = pictures.FindIndex(p => p.Id == picture.Id);
            if (old is null && index < 0)
            {
                var added = picture.Copy();
                added.Order = ++order;
                pictures.Add(added);
            }
            if (old is null || index < 0) continue;
            // Only what was changed: somebody can have changed the rest here
            var copy = pictures[index].Copy();
            if (old.MediaUri != picture.MediaUri) copy.MediaUri = picture.MediaUri;
            foreach (var ws in old.Caption.Keys.Union(picture.Caption.Keys))
            {
                old.Caption.TryGetValue(ws, out var oldText);
                picture.Caption.TryGetValue(ws, out var text);
                if (Equals(oldText, text)) continue;
                if (text is null) copy.Caption.Remove(ws);
                else copy.Caption[ws] = text;
            }
            pictures[index] = copy;
        }
    }
}
