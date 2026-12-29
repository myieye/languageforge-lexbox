using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text.Json;
using LcmCrdt.Changes;
using SIL.Harmony;
using SIL.Harmony.Changes;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.Lab;

/// <summary>
/// Lab, never to be merged. Four ways to store what a reviewer had seen, in the same situations.
/// Every row says what each way answers, the wrong answers included, so a change of any answer fails the test.
/// </summary>
public class WhatWasSeenTests(ITestOutputHelper output)
{
    private static async Task<string> Hash(MiniLcmApiFixture d, Guid id) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(await d.Api.GetEntry(id))));

    private static async Task<Guid?> Latest(MiniLcmApiFixture d, Guid id) => (await LabTouches.Of(d, id)).LastOrDefault()?.CommitId;

    private static async Task<Dictionary<Guid, long>> Heads(MiniLcmApiFixture d, Guid id) =>
        (await LabTouches.Of(d, id)).GroupBy(t => t.ClientId).ToDictionary(g => g.Key, g => g.Max(t => t.Time.ToUnixTimeMilliseconds()));

    private static async Task<HashSet<Guid>> Commits(MiniLcmApiFixture d, Guid id) => [.. (await LabTouches.Of(d, id)).Select(t => t.CommitId)];

    /// <param name="answers">H, L, C, A: hash, latest commit, newest per client, all commits. Capital if it says "changed since"</param>
    private async Task Check(string situation, bool isChanged, string answers, LabDevices devices, Guid entryId, Func<Task> happens)
    {
        var d = devices.First;
        var (hash, latest, heads, commits) = (await Hash(d, entryId), await Latest(d, entryId), await Heads(d, entryId), await Commits(d, entryId));
        await happens();
        foreach (var replayed in new[] { false, true })
        {
            if (replayed) await d.DataModel.RegenerateSnapshots();
            var now = await Heads(d, entryId);
            var actual = string.Concat(
                await Hash(d, entryId) == hash ? 'h' : 'H',
                await Latest(d, entryId) == latest ? 'l' : 'L',
                now.Any(c => c.Value > heads.GetValueOrDefault(c.Key, long.MinValue)) ? 'C' : 'c',
                (await Commits(d, entryId)).IsSubsetOf(commits) ? 'a' : 'A');
            output.WriteLine($"{situation}: should be {(isChanged ? "changed" : "still reviewed")}, answers {actual}{(replayed ? " after a replay" : "")}");
            actual.Should().Be(answers, "{0}, replayed: {1}", situation, replayed);
        }
    }

    private static async Task Edit(MiniLcmApiFixture d, Guid id, string text)
    {
        var before = (await d.Api.GetEntry(id))!;
        var after = before.Copy();
        after.CitationForm["en"] = text;
        await d.Api.UpdateEntry(before, after);
    }

    private static async Task EditGloss(MiniLcmApiFixture d, Guid id, string text)
    {
        var before = (await d.Api.GetEntry(id))!;
        var after = before.Copy();
        after.Senses[0].Gloss["en"] = text;
        await d.Api.UpdateEntry(before, after);
    }

    private static async Task<(LabDevices, Entry)> Start(string word = "word")
    {
        var devices = await LabDevices.Create();
        var entry = await devices.First.SeedEntry(word);
        await devices.Sync();
        return (devices, entry);
    }

    [Fact]
    public async Task NothingHappens()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await Check("nothing", false, "hlca", devices, entry.Id, () => Task.CompletedTask);
    }

    [Fact]
    public async Task LaterEdit()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await Check("a later edit", true, "HLCA", devices, entry.Id, async () =>
        {
            await EditGloss(devices.Second, entry.Id, "later");
            await devices.Sync();
        });
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task OfflineEditOlderThanWhatWasSeen(bool order)
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await EditGloss(devices.Second, entry.Id, "offline");
        await Edit(devices.First, entry.Id, "seen");
        await Check("an offline edit that is older than the newest one seen", true, "HlCA", devices, entry.Id, () => devices.Sync(order));
    }

    /// <summary>Two people changed one field, and the reviewer's text wins: the word looks the same, but somebody's work was lost</summary>
    [Fact]
    public async Task OfflineEditThatLoses()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await Edit(devices.Second, entry.Id, "loses");
        await Edit(devices.First, entry.Id, "wins");
        await Check("an offline edit that loses against the one seen", true, "hlCA", devices, entry.Id, () => devices.Sync());
    }

    /// <summary>Harmony repairs such gaps itself, so they happen</summary>
    [Fact]
    public async Task EarlierCommitOfTheSameDeviceComesLater()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        var known = devices.Second.DbContext.Set<Commit>().Select(c => c.Id).ToHashSet();
        await EditGloss(devices.Second, entry.Id, "missing at first");
        await Task.Delay(5);
        await Edit(devices.Second, entry.Id, "came first");
        var options = devices.First.HarmonyConfig.JsonSerializerOptions;
        var commits = devices.Second.DbContext.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).AsEnumerable()
            .Where(c => !known.Contains(c.Id)).Order()
            .Select(c => JsonSerializer.Deserialize<Commit>(JsonSerializer.Serialize(c, options), options)!).ToArray();
        commits.Should().HaveCount(2);
        await ((ISyncable)devices.First.DataModel).AddRangeFromSync([commits[1]]);
        await Check("a commit that was missing", true, "HlcA", devices, entry.Id, () => ((ISyncable)devices.First.DataModel).AddRangeFromSync([commits[0]]));
    }

    [Fact]
    public async Task PartOfSpeechIsRenamed()
    {
        await using var devices = await LabDevices.Create();
        var pos = await devices.First.Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { ["en"] = "Noun" } });
        var entry = await devices.First.Api.CreateEntry(new()
        {
            LexemeForm = { ["en"] = "word" }, Senses = [new() { Gloss = { ["en"] = "gloss" }, PartOfSpeechId = pos.Id, PartOfSpeech = pos }]
        });
        await Check("a renamed part of speech", false, "Hlca", devices, entry.Id, async () =>
        {
            var after = pos.Copy();
            after.Name["en"] = "Substantive";
            await devices.First.Api.UpdatePartOfSpeech(pos, after, null);
        });
    }

    [Fact]
    public async Task Comment()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await devices.First.GetService<CurrentProjectService>().UpdateLastUser("somebody", "somebody");
        await Check("a comment", false, "hlca", devices, entry.Id, () => devices.First.Api.CreateCommentThread(
            new() { SubjectId = entry.Id, SubjectType = SubjectType.Entry }, new() { Text = "Is this right?" }));
    }

    [Fact]
    public async Task HomographIsRenumbered()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await Check("a new homograph gives this one a number", false, "Hlca", devices, entry.Id, async () =>
        {
            await devices.First.SeedEntry();
            (await devices.First.Api.GetEntry(entry.Id))!.HomographNumber.Should().Be(1);
        });
    }

    [Fact]
    public async Task SenseIsDeleted()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await Check("a deleted sense", true, "HLCA", devices, entry.Id, () => devices.First.Api.DeleteSense(entry.Id, entry.Senses[0].Id));
    }

    [Fact]
    public async Task SenseIsMovedAway()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        var other = await devices.First.SeedEntry("other");
        await Check("a sense that is moved to another word", true, "HLCA", devices, entry.Id,
            () => devices.First.Api.MoveSense(other.Id, entry.Senses[0].Id, new(other.Senses[0].Id, null), MoveKind.Reparent));
        await Check("an edit of that sense in its new word", false, "hlca", devices, entry.Id,
            () => devices.First.Add(new JsonPatchChange<Sense>(entry.Senses[0].Id, new() { Operations = { new("replace", "/Gloss/en", null, "new") } })));
    }

    [Fact]
    public async Task DeletedAndRestored()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await Check("deleted and restored", true, "hLCA", devices, entry.Id, async () =>
        {
            await devices.First.Api.DeleteEntry(entry.Id);
            await devices.First.RestoreEntry(entry);
        });
    }

    [Fact]
    public async Task ChangedAndChangedBack()
    {
        var (devices, entry) = await Start();
        await using var _ = devices;
        await Check("changed and changed back", false, "hLCA", devices, entry.Id, async () =>
        {
            await EditGloss(devices.First, entry.Id, "other");
            await EditGloss(devices.First, entry.Id, "gloss");
        });
    }

    [Fact]
    public async Task PartOfSpeechIsDeleted()
    {
        await using var devices = await LabDevices.Create();
        var pos = await devices.First.Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { ["en"] = "Noun" } });
        var entry = await devices.First.Api.CreateEntry(new()
        {
            LexemeForm = { ["en"] = "word" }, Senses = [new() { Gloss = { ["en"] = "gloss" }, PartOfSpeechId = pos.Id, PartOfSpeech = pos }]
        });
        await Check("a deleted part of speech", true, "Hlca", devices, entry.Id, () => devices.First.Api.DeletePartOfSpeech(pos.Id));
    }
}
