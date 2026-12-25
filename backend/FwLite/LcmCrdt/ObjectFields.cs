using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.ExampleSentences;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

namespace LcmCrdt;

/// <summary>
/// An object as a flat list of the values that are edited on their own, such as "Gloss/en" or "SemanticDomains/{id}".
/// </summary>
internal static class ObjectFields
{
    public const string Parent = "Parent";
    public const string Order = "Order";
    private const string Text = "/Text/";
    private const string Caption = "/Caption/";
    private const string Media = "/MediaUri";
    private const string PictureOrder = "/Order";

    public static Dictionary<string, object?> Read(IObjectWithId obj)
    {
        var fields = new Dictionary<string, object?>();
        void AddText(string name, MultiString text)
        {
            foreach (var (ws, value) in text.Values) if (!string.IsNullOrEmpty(value)) fields[$"{name}/{ws.Code}"] = value;
        }
        void AddRich(string name, RichMultiString text)
        {
            foreach (var (ws, value) in text) if (value is { IsEmpty: false }) fields[$"{name}/{ws.Code}"] = value;
        }

        switch (obj)
        {
            case Entry entry:
                AddText(nameof(Entry.LexemeForm), entry.LexemeForm);
                AddText(nameof(Entry.CitationForm), entry.CitationForm);
                AddRich(nameof(Entry.LiteralMeaning), entry.LiteralMeaning);
                AddRich(nameof(Entry.Note), entry.Note);
                fields[nameof(Entry.MorphType)] = entry.MorphType;
                fields[nameof(Entry.HomographNumber)] = entry.HomographNumber;
                foreach (var type in entry.ComplexFormTypes) fields[$"{nameof(Entry.ComplexFormTypes)}/{type.Id}"] = type.Id;
                foreach (var publication in entry.PublishIn) fields[$"{nameof(Entry.PublishIn)}/{publication.Id}"] = publication.Id;
                break;
            case Sense sense:
                fields[Parent] = sense.EntryId;
                fields[Order] = sense.Order;
                AddText(nameof(Sense.Gloss), sense.Gloss);
                AddRich(nameof(Sense.Definition), sense.Definition);
                if (sense.PartOfSpeechId is { } partOfSpeechId) fields[nameof(Sense.PartOfSpeechId)] = partOfSpeechId;
                foreach (var domain in sense.SemanticDomains) fields[$"{nameof(Sense.SemanticDomains)}/{domain.Id}"] = domain.Id;
                foreach (var picture in sense.Pictures)
                {
                    var name = $"{nameof(Sense.Pictures)}/{picture.Id}";
                    fields[name] = picture.Id;
                    fields[name + Media] = picture.MediaUri;
                    fields[name + PictureOrder] = picture.Order;
                    AddRich(name + Caption.TrimEnd('/'), picture.Caption);
                }
                break;
            case ExampleSentence example:
                fields[Parent] = example.SenseId;
                fields[Order] = example.Order;
                AddRich(nameof(ExampleSentence.Sentence), example.Sentence);
                if (example.Reference is { IsEmpty: false }) fields[nameof(ExampleSentence.Reference)] = example.Reference;
                foreach (var translation in example.Translations)
                {
                    var name = $"{nameof(ExampleSentence.Translations)}/{translation.Id}";
                    fields[name] = translation.Id;
                    AddRich(name + Text.TrimEnd('/'), translation.Text);
                }
                break;
            case ComplexFormComponent link:
                fields[Order] = link.Order;
                break;
            default:
                throw new NotSupportedException(obj.GetType().Name);
        }
        return fields;
    }

    /// <param name="before">where whole pictures, translations and list items are taken from</param>
    public static IEnumerable<IChange> Write(IObjectWithId current, IObjectWithId before, Dictionary<string, object?> currentFields, Dictionary<string, object?> values)
    {
        var id = current.Id;
        if (values.Remove(Parent, out var parentId))
        {
            var order = values.Remove(Order, out var previousOrder) ? (double)previousOrder! : (double)currentFields[Order]!;
            yield return current is Sense
                ? new MoveSenseToEntryChange(id, (Guid)parentId!, order)
                : new MoveExampleSentenceToSenseChange(id, (Guid)parentId!, order);
        }
        else if (values.Remove(Order, out var order))
        {
            yield return current switch
            {
                Sense => new Changes.SetOrderChange<Sense>(id, (double)order!),
                ExampleSentence => new Changes.SetOrderChange<ExampleSentence>(id, (double)order!),
                _ => new Changes.SetOrderChange<ComplexFormComponent>(id, (double)order!),
            };
        }

        var patch = new List<(string Path, object? Value, bool Exists)>();
        // the item itself before its own fields
        foreach (var (field, value) in values.OrderBy(v => v.Key, StringComparer.Ordinal))
        {
            var parts = field.Split('/');
            if (parts[0] is nameof(Sense.Pictures) or nameof(ExampleSentence.Translations))
            {
                var itemId = Guid.Parse(parts[1]);
                if (parts.Length == 2)
                {
                    yield return (before, value) switch
                    {
                        (Sense, null) => new RemoveSensePictureChange(itemId, id),
                        (Sense sense, _) => AddPicture(sense, itemId, (Sense)current),
                        (_, null) => new RemoveTranslationChange(id, itemId),
                        var (example, _) => new AddTranslationChange(id, ((ExampleSentence)example).Translations.First(t => t.Id == itemId).Copy()),
                    };
                    continue;
                }
                if (values.ContainsKey($"{parts[0]}/{parts[1]}")) continue; // written, or gone, with the item
                var path = "/" + string.Join('/', parts[2..]);
                var exists = currentFields.ContainsKey(field);
                yield return current is Sense
                    ? new UpdateSensePictureChange(itemId, id, Patch<Picture>([(path, value, exists)]))
                    : new UpdateTranslationChange(id, itemId, Patch<Translation>([(path, value, exists)]));
                continue;
            }
            switch (parts[0])
            {
                case nameof(Sense.PartOfSpeechId):
                    yield return new SetPartOfSpeechChange(id, (Guid?)value);
                    break;
                case nameof(Sense.SemanticDomains):
                    yield return value is null
                        ? new RemoveSemanticDomainChange(Guid.Parse(parts[1]), id)
                        : new AddSemanticDomainChange(((Sense)before).SemanticDomains.First(d => d.Id == (Guid)value), id);
                    break;
                case nameof(Entry.ComplexFormTypes):
                    yield return value is null
                        ? new RemoveComplexFormTypeChange(id, Guid.Parse(parts[1]))
                        : new AddComplexFormTypeChange(id, ((Entry)before).ComplexFormTypes.First(d => d.Id == (Guid)value));
                    break;
                case nameof(Entry.PublishIn):
                    yield return value is null
                        ? new RemovePublicationChange(id, Guid.Parse(parts[1]))
                        : new AddPublicationChange(id, ((Entry)before).PublishIn.First(d => d.Id == (Guid)value));
                    break;
                default:
                    patch.Add(("/" + field, value, currentFields.ContainsKey(field)));
                    break;
            }
        }
        if (patch.Count == 0) yield break;
        yield return current switch
        {
            Entry => new JsonPatchChange<Entry>(id, Patch<Entry>(patch)),
            Sense => new JsonPatchChange<Sense>(id, Patch<Sense>(patch)),
            _ => new JsonPatchExampleSentenceChange(id, Patch<ExampleSentence>(patch)),
        };
    }

    private static CreateSensePictureChange AddPicture(Sense before, Guid pictureId, Sense current)
    {
        var picture = before.Pictures.First(p => p.Id == pictureId).Copy();
        var index = before.Pictures.FindIndex(p => p.Id == pictureId);
        var stillThere = current.Pictures.Select(p => p.Id).ToHashSet();
        var previous = before.Pictures.Take(index).LastOrDefault(p => stillThere.Contains(p.Id));
        var next = before.Pictures.Skip(index + 1).FirstOrDefault(p => stillThere.Contains(p.Id));
        return new CreateSensePictureChange(picture, before.Id, new BetweenPosition(previous?.Id, next?.Id));
    }

    private static JsonPatchDocument<T> Patch<T>(IEnumerable<(string Path, object? Value, bool Exists)> values) where T : class
    {
        var patch = new JsonPatchDocument<T>();
        foreach (var (path, value, exists) in values)
            patch.Operations.Add(value is null ? new Operation<T>("remove", path, null) : new Operation<T>(exists ? "replace" : "add", path, null, value));
        return patch;
    }
}
