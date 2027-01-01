using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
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

    /// <summary>Links from FieldWorks have no id, and it must not even be read</summary>
    private static readonly JsonSerializerOptions FieldWorksJson = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver().AddExternalMiniLcmModifiers() };

    /// <param name="Owner">the id of the innermost object, e.g. a picture</param>
    /// <param name="Path">of the value, with the ids of all objects it is in: when a word is deleted, its senses may have been moved to another one</param>
    private readonly record struct Use(Guid Owner, string Path, Guid FileId);

    /// <summary>
    /// A use counts if it is new since the last merge, or if FieldWorks still uses the file, there or elsewhere. Otherwise it was
    /// deleted in FieldWorks, and the next merge deletes it in the CRDT.
    /// </summary>
    /// <returns>InUse: those of the missing files that are still used. InFieldWorks: those that FieldWorks still has the path of</returns>
    public virtual async Task<(HashSet<Guid> InUse, HashSet<Guid> InFieldWorks)> Find(HashSet<Guid> missingFiles)
    {
        var inUse = await crdtApi.GetPlugins().Select(p => p.MediaUri.FileId).Where(missingFiles.Contains).ToHashSetAsync();
        // before the first import: there are no words yet, and asking for them fails
        if ((await crdtApi.GetWritingSystems()).Vernacular.Length == 0) return (inUse, []);
        var uses = await UsesOf(ObjectsWithRecordings(crdtApi)).Where(use => missingFiles.Contains(use.FileId)).ToArrayAsync();
        if (uses.Length == 0) return (inUse, []);

        var snapshot = await getSnapshot();
        var oldUses = await UsesOf(ObjectsWithRecordings(snapshot ?? ProjectSnapshot.Empty).ToAsyncEnumerable()).ToHashSetAsync();
        var inFieldWorks = await UsesOf(ObjectsWithRecordings(fwdataApi), FieldWorksJson).Select(use => use.FileId).ToHashSetAsync();
        foreach (var use in uses)
        {
            if (!oldUses.Contains(use) || inFieldWorks.Contains(use.FileId) || IsPictureThatLostItsFile(use)) inUse.Add(use.FileId);
        }
        return (inUse, inFieldWorks);
    }

    /// <summary>See <see cref="MediaFileService.ForgetFilesThatPicturesLost"/></summary>
    private bool IsPictureThatLostItsFile(Use use) => use.Path.EndsWith($"/{nameof(Picture.MediaUri)}") && fwdataApi.IsPictureWithoutFile(use.Owner);

    /// <summary>Also the name of a category can have a recording</summary>
    private static async IAsyncEnumerable<IObjectWithId> ObjectsWithRecordings(IMiniLcmReadApi api)
    {
        await foreach (var entry in api.GetAllEntries()) yield return entry;
        await foreach (var partOfSpeech in api.GetPartsOfSpeech()) yield return partOfSpeech;
        await foreach (var semanticDomain in api.GetSemanticDomains()) yield return semanticDomain;
        await foreach (var complexFormType in api.GetComplexFormTypes()) yield return complexFormType;
        await foreach (var variantType in api.GetVariantTypes()) yield return variantType;
        await foreach (var morphType in api.GetMorphTypes()) yield return morphType;
        await foreach (var publication in api.GetPublications()) yield return publication;
    }

    private static IEnumerable<IObjectWithId> ObjectsWithRecordings(ProjectSnapshot snapshot) =>
        [.. snapshot.Entries, .. snapshot.PartsOfSpeech, .. snapshot.SemanticDomains, .. snapshot.ComplexFormTypes, .. snapshot.VariantTypes, .. snapshot.MorphTypes, .. snapshot.Publications];

    private static async IAsyncEnumerable<Use> UsesOf(IAsyncEnumerable<IObjectWithId> objects, JsonSerializerOptions? options = null)
    {
        await foreach (var obj in objects)
        {
            // most objects have no media, and only looking for that is a lot faster
            var json = JsonSerializer.SerializeToUtf8Bytes(obj, obj.GetType(), options);
            if (json.AsSpan().IndexOf(MediaUriStart) < 0) continue;
            using var document = JsonDocument.Parse(json);
            foreach (var use in UsesOf(document.RootElement, obj.Id, "")) yield return use;
        }
    }

    // Goes through the JSON, so that no field is forgotten that can have a recording
    private static IEnumerable<Use> UsesOf(JsonElement element, Guid owner, string path)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty(nameof(IObjectWithId.Id), out var id) && id.TryGetGuid(out var objectId)) (owner, path) = (objectId, $"{path}/{objectId}");
                return element.EnumerateObject().SelectMany(property => UsesOf(property.Value, owner, $"{path}/{property.Name}"));
            case JsonValueKind.Array:
                return element.EnumerateArray().SelectMany(item => UsesOf(item, owner, path));
            case JsonValueKind.String when element.GetString()!.StartsWith($"{MediaUri.Scheme}://", StringComparison.Ordinal)
                                           && Uri.TryCreate(element.GetString(), UriKind.Absolute, out var uri)
                                           && Guid.TryParse(uri.Segments[^1], out var fileId)
                                           && fileId != MediaUri.NotFound.FileId:
                return [new Use(owner, path, fileId)];
            default:
                return [];
        }
    }
}
