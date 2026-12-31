using System.Text.Json;
using FwDataMiniLcmBridge.Api;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;

namespace FwHeadless.Media;

/// <summary>
/// Looks up which files the project still uses, when FieldWorks no longer has them.
/// FieldWorks can only know the uses of the last merge, a device may have used the file again since.
/// </summary>
public class MediaInUse(IMiniLcmReadApi crdtApi, FwDataMiniLcmApi fwdataApi, Func<Task<ProjectSnapshot?>> getSnapshot)
{
    private static readonly byte[] MediaUriStart = System.Text.Encoding.UTF8.GetBytes($"{MediaUri.Scheme}://");

    /// <param name="Owner">the id of the innermost object, e.g. a picture</param>
    /// <param name="Field">the path of the value in it</param>
    private readonly record struct Use(Guid Owner, string Field, Guid FileId);

    /// <summary>
    /// A use counts if it is new since the last merge, or if FieldWorks has it too. Otherwise it was deleted in FieldWorks,
    /// and the next merge deletes it in the CRDT.
    /// </summary>
    public virtual async Task<HashSet<Guid>> Find(HashSet<Guid> missingFiles)
    {
        var inUse = await crdtApi.GetPlugins().Select(p => p.MediaUri.FileId).Where(missingFiles.Contains).ToHashSetAsync();
        // before the first import: there are no words yet, and asking for them fails
        if ((await crdtApi.GetWritingSystems()).Vernacular.Length == 0) return inUse;
        var uses = await UsesOf(crdtApi.GetAllEntries()).Where(use => missingFiles.Contains(use.FileId)).ToArrayAsync();
        if (uses.Length == 0) return inUse;

        var snapshot = await getSnapshot();
        var oldUses = await UsesOf((snapshot?.Entries ?? []).ToAsyncEnumerable()).ToHashSetAsync();
        var fwdataUses = await UsesOf(fwdataApi.GetAllEntries()).ToHashSetAsync();
        foreach (var use in uses)
        {
            if (!oldUses.Contains(use) || fwdataUses.Contains(use)) inUse.Add(use.FileId);
        }
        inUse.UnionWith(UsesOfPicturesThatLostTheirFile(snapshot, uses));
        return inUse;
    }

    /// <summary>
    /// When FieldWorks deletes the last picture it knows of a file, it deletes the file's object too. If Send/Receive then brings
    /// another picture of that file, that one is left without a file, although nobody took it away.
    /// </summary>
    private IEnumerable<Guid> UsesOfPicturesThatLostTheirFile(ProjectSnapshot? snapshot, Use[] uses)
    {
        var used = uses.Select(use => (use.Owner, use.FileId)).ToHashSet();
        foreach (var picture in snapshot?.Entries.SelectMany(e => e.Senses).SelectMany(s => s.Pictures) ?? [])
        {
            var fileId = picture.MediaUri.FileId;
            if (!used.Contains((picture.Id, fileId)) || !fwdataApi.IsPictureWithoutFile(picture.Id)) continue;
            // otherwise the merge would take the file away in the CRDT too, instead of giving it back to FieldWorks
            picture.MediaUri = MediaUri.NotFound;
            yield return fileId;
        }
    }

    private static async IAsyncEnumerable<Use> UsesOf(IAsyncEnumerable<Entry> entries)
    {
        await foreach (var entry in entries)
        {
            // most entries have no media, and only looking for that is a lot faster
            var json = JsonSerializer.SerializeToUtf8Bytes(entry);
            if (json.AsSpan().IndexOf(MediaUriStart) < 0) continue;
            using var document = JsonDocument.Parse(json);
            foreach (var use in UsesOf(document.RootElement, entry.Id, "")) yield return use;
        }
    }

    // Goes through the JSON, so that no field is forgotten that can have a recording
    private static IEnumerable<Use> UsesOf(JsonElement element, Guid owner, string field)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty(nameof(IObjectWithId.Id), out var id) && id.TryGetGuid(out var objectId)) (owner, field) = (objectId, "");
                return element.EnumerateObject().SelectMany(property => UsesOf(property.Value, owner, $"{field}/{property.Name}"));
            case JsonValueKind.Array:
                return element.EnumerateArray().SelectMany(item => UsesOf(item, owner, field));
            case JsonValueKind.String when element.GetString()!.StartsWith($"{MediaUri.Scheme}://", StringComparison.Ordinal)
                                           && Uri.TryCreate(element.GetString(), UriKind.Absolute, out var uri)
                                           && Guid.TryParse(uri.Segments[^1], out var fileId)
                                           && fileId != MediaUri.NotFound.FileId:
                return [new Use(owner, field, fileId)];
            default:
                return [];
        }
    }
}
