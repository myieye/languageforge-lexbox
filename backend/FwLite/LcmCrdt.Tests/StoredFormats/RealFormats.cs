using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.FieldWorks;
using MiniLcm.Models.FieldWorks;
using MiniLcm.Models.Lcm;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>
/// LAB ONLY, never to be merged: see lab-notes/stored-formats/04-real-code-facts.md. What the tests of the two formats on this
/// branch share. A is FieldWorksData, B is ILcmEntity and Details. Tests assert what was measured, not what would be right.
/// </summary>
internal static class RealFormats
{
    public static Task Add(this MiniLcmApiFixture device, params IChange?[] changes) =>
        device.DataModel.AddChanges(Guid.NewGuid(), [.. changes.Select(change => change ?? throw new ArgumentException("nothing changed"))]);

    public static async Task<Entry> Word(this MiniLcmApiFixture device, string form, int senses = 1) => await device.Api.CreateEntry(new Entry
    {
        LexemeForm = { ["en"] = form },
        Senses = [.. Enumerable.Range(1, senses).Select(i => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"{form}{i}" } })]
    });

    /// <summary>Both people edit without knowing of the other, then sync. The device whose change is later gets the earlier one late, so each run has both orders of arrival.</summary>
    public static async Task AtOnce(this TwoDevices devices, bool firstIsEarlier, IChange onFirst, IChange onSecond)
    {
        if (firstIsEarlier) await devices.First.Add(onFirst);
        await devices.Second.Add(onSecond);
        if (!firstIsEarlier) await devices.First.Add(onFirst);
        await devices.Sync();
    }

    /// <summary>B: what liblcm's save writes for an entity that had one value and now has another</summary>
    public static IChange EditB<T>(T before, T after) where T : class, IObjectWithId => new EditFieldsChange<T>(before.Id, FieldEdits.DiffEntity(before, after));

    /// <summary>A: what the sync writes for data that had one value and now has another</summary>
    public static IChange EditA(FieldWorksData before, FieldWorksData after) => EditFieldWorksDataChange.Diff(before, after) ?? throw new ArgumentException("nothing changed");

    public static FieldWorksData DataA<T>(FieldWorksDataType type, Guid objectId, Guid? ownerId, T value) where T : class => new()
    {
        Id = FieldWorksData.IdFor(type, objectId), Type = type.ToString(), ObjectId = objectId, OwnerId = ownerId, Data = new FieldWorksDataSerializer().Write(value)
    };

    public static FieldWorksCrdtReadApi ReaderA(this MiniLcmApiFixture device) => device.GetService<FieldWorksDataService>().OpenReader();

    /// <summary>What a restore writes on both branches</summary>
    public static IChange Undelete<T>(Guid id) where T : class, IObjectWithId => new JsonPatchChange<T>(id, new JsonPatchDocument<T>().Replace(e => e.DeletedAt, null));

    /// <summary>A commit as it arrives from the server, with a change that is written out</summary>
    public static async Task Receive(this MiniLcmApiFixture device, Guid entityId, string change, int authoredModelVersion)
    {
        var commitId = Guid.NewGuid();
        var json = $$$"""
            {"Id":"{{{commitId}}}","ClientId":"{{{Guid.NewGuid()}}}","HybridDateTime":{"DateTime":"{{{DateTimeOffset.UtcNow:O}}}","Counter":0},"Metadata":{"AuthorName":"A","AuthorId":"a"},
             "ChangeEntities":[{"Index":0,"CommitId":"{{{commitId}}}","EntityId":"{{{entityId}}}","AuthoredModelVersion":{{{authoredModelVersion}}},"Change":{{{change}}}}]}
            """;
        await ((ISyncable)device.DataModel).AddRangeFromSync([JsonSerializer.Deserialize<Commit>(json, device.HarmonyConfig.JsonSerializerOptions)!]);
    }

    public static MultiString Plain(params (string Ws, string Text)[] texts)
    {
        var result = new MultiString();
        foreach (var (ws, text) in texts) result[ws] = text;
        return result;
    }

    public static RichMultiString Rich(params (string Ws, string Text)[] texts)
    {
        var result = new RichMultiString();
        foreach (var (ws, text) in texts) result[ws] = new RichString(text, ws);
        return result;
    }

    public static string Show(MultiString? text) => string.Join(",", (text?.Values ?? new Dictionary<WritingSystemId, string>()).OrderBy(t => t.Key.Code).Select(t => $"{t.Key}={t.Value}"));
    public static string Show(RichMultiString? text) => string.Join(",", (text ?? []).OrderBy(t => t.Key.Code).Select(t => $"{t.Key}={t.Value.GetPlainText()}"));
}

internal static class LcmCrdtKernelVersions
{
    /// <summary>The last model version on this branch</summary>
    public const int Current = 5;

    public static async Task ShouldBothHaveAfterSync<T>(this TwoDevices devices, Func<MiniLcmApiFixture, Task<T[]>> read, params T[] expected)
    {
        await devices.Sync();
        await devices.ShouldBothHave(read, expected);
    }
}
