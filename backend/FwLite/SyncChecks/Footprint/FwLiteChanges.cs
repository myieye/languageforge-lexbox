using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Footprint;

/// <summary>Lists what changed between two versions of an FwLite project, in the same form as <see cref="RawChanges"/>.</summary>
public static partial class FwLiteChanges
{
    [GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}")]
    private static partial Regex Ids();

    private static readonly HashSet<string> OwnedLists = [nameof(Entry.Senses), nameof(Sense.ExampleSentences), nameof(Sense.Pictures), nameof(ExampleSentence.Translations)];
    private static readonly HashSet<string> OwnerIds = [nameof(Sense.EntryId), nameof(ExampleSentence.SenseId)];
    // They are in the id of a link already
    private static readonly HashSet<string> LinkedEntries =
        [nameof(Variant.VariantEntryId), nameof(Variant.VariantHeadword), nameof(Variant.MainEntryId), nameof(Variant.MainSenseId), nameof(Variant.LinkedEntryId), nameof(Variant.MainHeadword)];

    private record FwLiteObject(string Class, string? OwnerId, IReadOnlyDictionary<string, string> Values);

    public static IReadOnlyList<ObjectChange> Between(ProjectSnapshot before, ProjectSnapshot after, IReadOnlySet<string> chosenIds)
    {
        var (oldObjects, newObjects) = (Read(before), Read(after));
        var changes = new List<ObjectChange>();
        foreach (var id in oldObjects.Keys.Union(newObjects.Keys))
        {
            var (old, now) = (oldObjects.GetValueOrDefault(id), newObjects.GetValueOrDefault(id));
            if (now is null)
            {
                changes.Add(new(id, $"{old!.Class}.{RawComparison.Deleted}", old.OwnerId ?? ""));
                continue;
            }
            if (old is null) changes.Add(new(Label(id), $"{now.Class}.{RawComparison.Created}", Label(now.OwnerId ?? "")));
            else if (old.OwnerId != now.OwnerId) changes.Add(new(id, $"{now.Class}.{RawComparison.Owner}", Label(now.OwnerId ?? "")));
            foreach (var property in now.Values.Keys.Union(old?.Values.Keys ?? []))
            {
                var value = now.Values.GetValueOrDefault(property, "");
                if (value == (old?.Values.GetValueOrDefault(property) ?? "")) continue;
                if (old is null && value is "0" or "false") continue;
                changes.Add(new(Label(id), $"{now.Class}.{property}", Ids().Replace(value, id => Label(id.Value))));
            }
        }
        return changes;

        string Label(string id) =>
            oldObjects.ContainsKey(id) || chosenIds.Contains(id) || !newObjects.TryGetValue(id, out var created) ? id : ObjectChange.NewId(created.Class);
    }

    private static Dictionary<string, FwLiteObject> Read(ProjectSnapshot snapshot)
    {
        var objects = new Dictionary<string, FwLiteObject>();
        AddAll(nameof(Entry), snapshot.Entries);
        AddAll(nameof(PartOfSpeech), snapshot.PartsOfSpeech);
        AddAll(nameof(Publication), snapshot.Publications);
        AddAll(nameof(SemanticDomain), snapshot.SemanticDomains);
        AddAll(nameof(ComplexFormType), snapshot.ComplexFormTypes);
        AddAll(nameof(VariantType), snapshot.VariantTypes);
        AddAll(nameof(MorphType), snapshot.MorphTypes);
        AddAll(nameof(ReversalEntry), snapshot.ReversalEntries ?? []);
        AddWritingSystems(nameof(WritingSystems.Vernacular), snapshot.WritingSystems.Vernacular);
        AddWritingSystems(nameof(WritingSystems.Analysis), snapshot.WritingSystems.Analysis);
        return objects;

        void AddAll<T>(string className, T[] items)
        {
            foreach (var item in items) Add(className, SnapshotComparison.ToJson(item)!.AsObject(), null);
        }

        void AddWritingSystems(string list, WritingSystem[] items)
        {
            objects.Add(list, new(nameof(WritingSystems), null, new Dictionary<string, string> { [list] = string.Join(' ', items.Select(ws => ws.WsId.Code)) }));
            foreach (var ws in items)
                objects.Add($"{list} {ws.WsId.Code}", new(nameof(WritingSystem), list, ReadValues(SnapshotComparison.ToJson(ws)!.AsObject())));
        }

        void Add(string className, JsonObject item, string? ownerId)
        {
            // Translations can lack an id (#2868)
            var id = IdOf(item) is var given && given != $"{Guid.Empty}" ? given : $"{className} without an id in {ownerId}";
            objects.Add(id, new(className, ownerId, ReadValues(item)));
            foreach (var (list, owned) in item.Where(p => OwnedLists.Contains(p.Key)))
                foreach (var child in owned!.AsArray()) Add(list.TrimEnd('s'), child!.AsObject(), id);
            // Unlike a component, a link to a main entry has values of its own. The main entry lists the same link.
            foreach (var link in item[nameof(Entry.VariantOf)]?.AsArray() ?? []) Add(nameof(Variant), link!.AsObject(), id);
        }
    }

    private static Dictionary<string, string> ReadValues(JsonObject item)
    {
        var values = new Dictionary<string, string>();
        foreach (var (name, value) in item)
        {
            if (name == nameof(Entry.Id) || OwnerIds.Contains(name) || LinkedEntries.Contains(name) || name.StartsWith('$') || value is null) continue;
            if (name == nameof(IHasCustomFields.CustomFields))
            {
                foreach (var (field, texts) in value[nameof(CustomFieldValues.Texts)]!.AsObject())
                    foreach (var (ws, alternative) in texts!.AsObject()) values.Add($"{name}.{field}[{ws}]", Text(alternative, ws));
            }
            else if (value is JsonObject text && SnapshotComparison.IsText(text))
                foreach (var (ws, alternative) in text) values.Add($"{name}[{ws}]", Text(alternative, ws));
            else values.Add(name, value switch
            {
                JsonArray list when list.All(i => i is JsonObject) => string.Join(' ', list.Select(i => IdOf(i!.AsObject()))),
                JsonObject obj when obj.ContainsKey("Spans") => Text(obj, null),
                JsonObject obj => IdOf(obj),
                _ => value.ToString(),
            });
        }
        return values;
    }

    private static string Text(JsonNode? text, string? ws) => text is JsonObject rich
        ? string.Concat(rich["Spans"]!.AsArray().Select(span => RawChanges.FormatRun(
            span!.AsObject().Where(p => p.Key != "Text" && p.Value is not null).Select(p => (char.ToLower(p.Key[0]) + p.Key[1..], p.Value!.ToString())),
            span["Text"]!.ToString(), ws)))
        : text?.ToString() ?? "";

    // Links between entries have an id only in FwLite. The headwords in them are compared when both sides are.
    private static string IdOf(JsonObject item) => item.ContainsKey(nameof(ComplexFormComponent.ComponentEntryId))
        ? $"{item[nameof(ComplexFormComponent.ComplexFormEntryId)]}={item[nameof(ComplexFormComponent.ComponentEntryId)]}"
            + (item[nameof(ComplexFormComponent.ComponentSenseId)] is { } sense ? $"/{sense}" : "")
        : item.ContainsKey(nameof(Variant.VariantEntryId))
        ? $"{item[nameof(Variant.VariantEntryId)]}~{item[nameof(Variant.MainEntryId)]}"
            + (item[nameof(Variant.MainSenseId)] is { } mainSense ? $"/{mainSense}" : "")
        : item[nameof(Entry.Id)]!.ToString();
}
