using System.Text.Json;
using LcmCrdt.Changes;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>
/// LAB ONLY, never to be merged: the cases of claude/lab-stored-formats-real run on this side's formats, with the same names.
/// See lab-notes/stored-formats/04-real-code-facts.md there. Tests assert what was measured, not what would be right.
/// </summary>
internal static class ForkFormats
{
    public const int Now = 10;

    public static Task Add(this MiniLcmApiFixture device, params IChange[] changes) => device.DataModel.AddChanges(Guid.NewGuid(), changes);

    public static async Task<Entry> Word(this MiniLcmApiFixture device, string form, int senses = 1) => await device.Api.CreateEntry(new Entry
    {
        LexemeForm = { ["en"] = form },
        Senses = [.. Enumerable.Range(1, senses).Select(i => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = $"{form}{i}" } })]
    });

    public static async Task AtOnce(this TwoDevices devices, bool firstIsEarlier, IChange[] onFirst, IChange[] onSecond)
    {
        if (firstIsEarlier) await devices.First.Add(onFirst);
        await devices.Second.Add(onSecond);
        if (!firstIsEarlier) await devices.First.Add(onFirst);
        await devices.Sync();
    }

    public static async Task ShouldBothHaveAfterSync<T>(this TwoDevices devices, Func<MiniLcmApiFixture, Task<T[]>> read, params T[] expected)
    {
        await devices.Sync();
        await devices.ShouldBothHave(read, expected);
    }

    public static IChange Undelete<T>(Guid id) where T : class, IObjectWithId => new JsonPatchChange<T>(id, new JsonPatchDocument<T>().Replace(e => e.DeletedAt, null));

    public static async Task Receive(this MiniLcmApiFixture device, Guid entityId, string change, int authoredModelVersion)
    {
        var commitId = Guid.NewGuid();
        var json = $$$"""
            {"Id":"{{{commitId}}}","ClientId":"{{{Guid.NewGuid()}}}","HybridDateTime":{"DateTime":"{{{DateTimeOffset.UtcNow:O}}}","Counter":0},"Metadata":{"AuthorName":"A","AuthorId":"a"},
             "ChangeEntities":[{"Index":0,"CommitId":"{{{commitId}}}","EntityId":"{{{entityId}}}","AuthoredModelVersion":{{{authoredModelVersion}}},"Change":{{{change}}}}]}
            """;
        await ((ISyncable)device.DataModel).AddRangeFromSync([JsonSerializer.Deserialize<Commit>(json, device.HarmonyConfig.JsonSerializerOptions)!]);
    }

    public static RichMultiString Rich(params (string Ws, string Text)[] texts)
    {
        var result = new RichMultiString();
        foreach (var (ws, text) in texts) result[ws] = new RichString(text, ws);
        return result;
    }

    public static MultiString Plain(params (string Ws, string Text)[] texts)
    {
        var result = new MultiString();
        foreach (var (ws, text) in texts) result[ws] = text;
        return result;
    }

    public static string Show(MultiString? text) => string.Join(",", (text?.Values ?? new Dictionary<WritingSystemId, string>()).OrderBy(t => t.Key.Code).Select(t => $"{t.Key}={t.Value}"));
    public static string Show(RichMultiString? text) => string.Join(",", (text ?? []).OrderBy(t => t.Key.Code).Select(t => $"{t.Key}={t.Value.GetPlainText()}"));
}
