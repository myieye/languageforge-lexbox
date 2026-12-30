using System.Collections;
using System.Drawing;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using MiniLcm.Media;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.OldBuild;

/// <summary>
/// An app that knows a change's type reads the change and stores what it read. If that differs from what the author wrote, the device keeps the
/// difference after its update, and what it shows differs from other devices for good.
/// So this holds what a real older build stores for each change that this one writes. README.md says how to renew it.
/// </summary>
public class OldBuildTests
{
    /// <summary>The latest model version of the build that made <see cref="StoredFile"/></summary>
    private const int OldModelVersion = 2;
    private const string StoredFile = "OldBuildTests.StoredByDevelop.txt";

    private static readonly JsonSerializerOptions Harmony = TestJsonOptions.Harmony();

    /// <summary>If this fails, a change is written differently now: accept the file, and then renew the other one</summary>
    [Fact]
    [Trait("Category", "Verified")]
    public async Task WhatThisBuildWrites()
    {
        var changes = KnownToTheOldBuild().SelectMany(WrittenChanges).Select(OlderApp.FromServer);
        await Verify($"[\n{string.Join(",\n", changes)}\n]").UseFileName("OldBuildTests.Written");
    }

    public static IEnumerable<object[]> StoredChanges()
    {
        var written = Read("OldBuildTests.Written.verified.txt");
        var stored = Read(StoredFile);
        stored.Should().HaveSameCount(written, "the old build has to store each change, see README.md");
        return written.Zip(stored, (w, s) => new object[] { w["$type"]!.GetValue<string>(), w.ToJsonString(), s.ToJsonString() });
    }

    [Theory]
    [MemberData(nameof(StoredChanges))]
    public void AnUpdatedDeviceReplaysTheSameAsANewOne(string type, string written, string stored)
    {
        var updated = JsonSerializer.Deserialize<IChange>(stored, Harmony);
        var isNew = JsonSerializer.Deserialize<IChange>(written, TestJsonOptions.Sync());

        updated.Should().NotBeOfType<OpaqueChange>(type);
        // Everything that the replay sees of a change is in its JSON
        JsonSerializer.SerializeToNode(updated, Harmony)!.ToJsonString().Should().Be(JsonSerializer.SerializeToNode(isNew, Harmony)!.ToJsonString());
    }

    private static JsonObject[] Read(string file) =>
        [.. JsonNode.Parse(File.ReadAllText(Path.Combine(ProjectFolder(), "OldBuild", file)))!.AsArray().Select(c => c!.AsObject())];

    private static string ProjectFolder([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetFullPath("..", Path.GetDirectoryName(file)!);

    private static IEnumerable<RegisteredChangeType> KnownToTheOldBuild()
    {
        var config = new HarmonyConfig();
        LcmCrdtKernel.ConfigureCrdt(config);
        var known = config.ModelVersions.Where(v => v.Number <= OldModelVersion).SelectMany(v => v.Changes).Select(c => c.ChangeType).ToHashSet();
        return LcmCrdtKernel.AllRegisteredChanges().Where(c => known.Contains(c.Discriminator)).OrderBy(c => c.Discriminator, StringComparer.Ordinal);
    }

    /// <summary>One with a value for every member, and one with null or nothing for each member that can have that</summary>
    private static IEnumerable<IChange> WrittenChanges(RegisteredChangeType type)
    {
        var full = Fill(type.Type);
        full.Insert(0, "$type", type.Discriminator);
        LeaveOutRefusedOperations(full);
        yield return ReadChange(full) ?? throw new InvalidOperationException($"{type.Discriminator} can't be read: {full}");

        var least = full.DeepClone().AsObject();
        foreach (var member in full.Select(p => p.Key).Where(m => m != "$type").ToArray())
        {
            var before = least.DeepClone().AsObject();
            least[member] = null;
            if (ReadChange(least) is null) least = before;
        }
        if (!JsonNode.DeepEquals(least, full)) yield return ReadChange(least)!;
    }

    /// <summary>Some members have a change of their own and can't be patched</summary>
    private static void LeaveOutRefusedOperations(JsonObject change)
    {
        foreach (var (name, operations) in change.Where(p => p.Value is JsonArray a && a.All(o => o is JsonObject operation && operation.ContainsKey("op"))).ToArray())
        {
            var accepted = new JsonArray();
            foreach (var operation in operations!.AsArray())
            {
                change[name] = new JsonArray(operation!.DeepClone());
                if (ReadChange(change) is not null) accepted.Add(operation.DeepClone());
            }
            change[name] = accepted;
        }
    }

    private static IChange? ReadChange(JsonNode json)
    {
        try
        {
            var change = json.Deserialize<IChange>(Harmony);
            // what can be read may still be something that can't be written
            return change is null or OpaqueChange || JsonSerializer.SerializeToNode(change, Harmony) is null ? null : change;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or NullReferenceException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static JsonObject Fill(Type type)
    {
        var json = new JsonObject();
        foreach (var property in Harmony.GetTypeInfo(type).Properties.Where(p => !p.IsExtensionData && p.Get is not null && p.Name != "$type"))
            json[property.Name] = Value(property.PropertyType, property.Name);
        return json;
    }

    private static JsonNode? Value(Type type, string name)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string)) return "text";
        if (type == typeof(bool)) return true;
        if (type == typeof(int) || type == typeof(long)) return 3;
        if (type == typeof(double)) return 1.5;
        if (type == typeof(Guid)) return new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(name))).ToString();
        // finer than the clock of a server, and not in UTC
        if (type == typeof(DateTimeOffset)) return "2026-01-02T03:04:05.1234567+02:00";
        if (type == typeof(WritingSystemId)) return "en";
        if (type == typeof(MediaUri)) return new MediaUri(new Guid("11111111-1111-4111-8111-111111111111"), "localhost").ToString();
        if (type == typeof(Color)) return "#010203";
        if (type.IsEnum) return JsonSerializer.SerializeToNode(Enum.GetValues(type).Cast<object>().Last(), type, Harmony);
        if (type == typeof(MultiString)) return new JsonObject { ["en"] = "text", ["fr"] = "" };
        if (type == typeof(RichString)) return new JsonObject { ["Spans"] = RichSpans() };
        if (type == typeof(RichMultiString)) return new JsonObject { ["en"] = Value(typeof(RichString), name) };
        if (type.IsAssignableTo(typeof(IJsonPatchDocument))) return Patch(type.GetGenericArguments()[0]);
        if (type.IsAssignableTo(typeof(IDictionary)) || type == typeof(JsonElement)) return null;
        if (type != typeof(string) && type.IsAssignableTo(typeof(IEnumerable)))
            return new JsonArray(Value(type.GetElementType() ?? type.GetGenericArguments()[0], name));
        // The changes write the marks in members of their own, because an old app drops what it doesn't know in here
        if (type == typeof(ViewField)) return new JsonObject { [nameof(ViewField.FieldId)] = "text" };
        return Harmony.GetTypeInfo(type).Kind == JsonTypeInfoKind.Object ? Fill(type) : throw new NotSupportedException($"{type} of {name}");
    }

    /// <summary>Everything a span can have. Only the character for an embedded object can have an object</summary>
    private static JsonArray RichSpans()
    {
        var withObject = Fill(typeof(RichSpan));
        withObject[nameof(RichSpan.Text)] = "\uFFFC";
        var plain = withObject.DeepClone().AsObject();
        plain[nameof(RichSpan.Text)] = "text";
        plain.Remove(nameof(RichSpan.ObjData));
        return new JsonArray(withObject, plain);
    }

    private static JsonArray Patch(Type type)
    {
        var operations = new JsonArray();
        foreach (var property in Harmony.GetTypeInfo(type).Properties.Where(p => !p.IsExtensionData && p.Get is not null && p.Set is not null && p.Name != "$type"))
        {
            operations.Add(new JsonObject { ["op"] = "replace", ["path"] = $"/{property.Name}", ["value"] = Value(property.PropertyType, property.Name) });
            operations.Add(new JsonObject { ["op"] = "remove", ["path"] = $"/{property.Name}" });
        }
        return operations;
    }
}
