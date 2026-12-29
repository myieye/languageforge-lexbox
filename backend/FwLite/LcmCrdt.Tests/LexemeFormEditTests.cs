using System.Data;
using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Tests.LocalSync;
using LcmCrdt.Utils;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Tests;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests;

public class LexemeFormEditTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create(fileBacked: true);
    private readonly Entry _entry = new()
    {
        Id = Guid.NewGuid(),
        LexemeForm = { ["en"] = "sing" },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" } }]
    };
    // as in the app, with validation and normalization
    private IMiniLcmApi _api = null!;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _api = TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(_fixture.Api, null!);
        await _api.CreateEntry(_entry);
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task<Commit[]> Commits(MiniLcmApiFixture? fixture = null) =>
        await (fixture ?? _fixture).DbContext.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).DefaultOrder().ToArrayAsync();

    private static LexemeFormEdit? Read(Commit commit) =>
        commit.Metadata[LexemeFormEdit.MetadataKey] is { } json ? JsonSerializer.Deserialize<LexemeFormEdit>(json) : null;

    private async Task<LexemeFormEdit?> StampOfLastCommit() => Read((await Commits())[^1]);

    private async Task Edit(Action<Entry> edit, Action<Entry>? changeWhatWasShown = null)
    {
        var before = (await _api.GetEntry(_entry.Id))!;
        changeWhatWasShown?.Invoke(before);
        var after = before.Copy();
        edit(after);
        await _api.UpdateEntry(before, after);
    }

    /// <summary>As a device gets it from the server</summary>
    private Commit FieldWorksCommit(DateTimeOffset at, Guid? clientId = null)
    {
        var commit = new ServerCommit(Guid.NewGuid())
        {
            ClientId = clientId ?? CommitHelpers.FieldWorksClientId,
            HybridDateTime = new HybridDateTime(at, 0),
            Metadata = new CommitMetadata { AuthorName = CommitHelpers.FieldWorksAuthorName }
        };
        return JsonSerializer.Deserialize<Commit>(JsonSerializer.Serialize(commit), LocalSyncTestHelpers.JsonOptions(_fixture))!;
    }

    private Task Receive(params Commit[] commits) => ((ISyncable)_fixture.DataModel).AddRangeFromSync(commits);

    [Fact]
    public async Task TheStoredFormatNeverChanges()
    {
        var merge = FieldWorksCommit(DateTimeOffset.UtcNow);
        await Receive(merge);

        await Edit(e => e.LexemeForm["en"] = "sang");

        (await Commits())[^1].Metadata.ExtraMetadata["LexemeFormEdit"].Should().Be(
            """{"Seen":"MERGE","Shown":{"ENTRY":{"LexemeForm":{"en":"sing"},"MorphType":"Stem"}}}"""
                .Replace("MERGE", merge.Id.ToString()).Replace("ENTRY", _entry.Id.ToString()));
        CommitHelpers.FieldWorksClientId.Should().Be("4727b351-ef31-429d-9ab0-21a58faa8ea1");
    }

    [Fact]
    public async Task ItStoresTheWholeFormThatWasShown_NotOnlyTheChangedText()
    {
        const string audio = "sil-media://localhost/3f8b1c1e-0000-0000-0000-000000000001";
        await Edit(e =>
        {
            e.LexemeForm["fr"] = "chante";
            e.LexemeForm["en-Zxxx-x-audio"] = audio;
        });

        await Edit(e => e.LexemeForm["fr"] = "chanter");

        var shown = (await StampOfLastCommit())!.Shown[_entry.Id];
        shown.LexemeForm.Should().BeEquivalentTo(new MultiString { ["en"] = "sing", ["fr"] = "chante", ["en-Zxxx-x-audio"] = audio });
    }

    [Fact]
    public async Task AWritingSystemThatWasMissing_IsMissing()
    {
        await Edit(e => e.LexemeForm["fr"] = "chanter");

        (await StampOfLastCommit())!.Shown[_entry.Id].LexemeForm.Values.Keys.Should().Equal("en");
    }

    [Fact]
    public async Task ChangingOnlyTheMorphType_IsAnEditOfTheForm()
    {
        await Edit(e => e.MorphType = MorphTypeKind.BoundStem);

        (await StampOfLastCommit())!.Shown[_entry.Id].Should()
            .BeEquivalentTo(new LexemeFormEdit.Form(new() { ["en"] = "sing" }, MorphTypeKind.Stem));
    }

    [Fact]
    public async Task ClearingAText_IsAnEditOfTheForm()
    {
        await Edit(e => e.LexemeForm["fr"] = "chanter");
        await Edit(e => e.LexemeForm.Values.Remove("fr"));

        (await StampOfLastCommit())!.Shown[_entry.Id].LexemeForm["fr"].Should().Be("chanter");
    }

    [Fact]
    public async Task AnEditorThatWasOpenWhenTheFormChanged_StoresWhatItShowed()
    {
        await Edit(e => e.LexemeForm["en"] = "sang");

        await Edit(e => e.LexemeForm["en"] = "sing-corrected", shown => shown.LexemeForm["en"] = "sing");

        (await StampOfLastCommit())!.Shown[_entry.Id].LexemeForm["en"].Should().Be("sing");
    }

    [Fact]
    public async Task WhatWasShown_IsNormalizedLikeAllStoredText()
    {
        await Edit(e => e.LexemeForm["en"] = "x", shown => shown.LexemeForm["en"] = "\u00e9");

        (await StampOfLastCommit())!.Shown[_entry.Id].LexemeForm["en"].Should().Be("e\u0301");
    }

    [Fact]
    public async Task ACallerWithOnlyAPatch_StoresWhatTheDatabaseHad()
    {
        await _api.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "sang"));

        (await StampOfLastCommit())!.Shown[_entry.Id].LexemeForm["en"].Should().Be("sing");
    }

    [Fact]
    public async Task OtherWritesHaveNoStamp()
    {
        // the second entry with this form also promotes the first one's homograph number, with a patch on the entry
        await _api.CreateEntry(new Entry { LexemeForm = { ["en"] = "sing" } });
        await _api.BulkCreateEntries(new[] { new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "bulk" } } }.ToAsyncEnumerable());
        await Edit(e => e.CitationForm["en"] = "citation");
        await Edit(e => e.Senses[0].Gloss["en"] = "other");
        await Edit(_ => { });
        await _api.DeleteEntry(_entry.Id);
        await _api.CreateEntry(_entry, CreateEntryOptions.WithMainPublication with { AllowExistingIds = true });

        (await Commits()).Should().OnlyContain(c => Read(c) == null);
    }

    [Fact]
    public async Task ASaveWithOtherChanges_StampsOnlyTheCommitOfTheForm()
    {
        var before = (await Commits()).Length;
        await Edit(e =>
        {
            e.LexemeForm["en"] = "sang";
            e.CitationForm["en"] = "citation";
            e.Senses[0].Gloss["en"] = "other";
        });

        var commits = (await Commits())[before..];
        commits.Should().HaveCount(2);
        commits.Where(c => Read(c) != null).Should().ContainSingle()
            .Which.ChangeEntities.Should().ContainSingle().Which.Change.Should().BeOfType<JsonPatchChange<Entry>>();
    }

    [Fact]
    public async Task TheSyncsOwnWritesHaveNoStamp_EvenAfterAnEdit()
    {
        await Edit(e => e.LexemeForm["en"] = "sang");

        await _fixture.Api.SubmitUpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "sung"));

        (await StampOfLastCommit()).Should().BeNull();
    }

    [Fact]
    public async Task EditsAtTheSameTime_KeepTheirOwnStamps()
    {
        var entries = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => _api.CreateEntry(new Entry { LexemeForm = { ["en"] = $"word{i}" } })));

        await Task.WhenAll(entries.Select(before =>
        {
            var after = before.Copy();
            after.LexemeForm["en"] += "-edited";
            return Task.Run(() => _api.UpdateEntry(before, after));
        }));

        (await Commits()).Select(Read).OfType<LexemeFormEdit>().SelectMany(s => s.Shown)
            .Should().BeEquivalentTo(entries.ToDictionary(e => e.Id, e => new LexemeFormEdit.Form(e.LexemeForm, e.MorphType)));
    }

    [Fact]
    public async Task ChoosingAnotherFormInAMerge_AndUndoingIt_AreEditsOfTheForm()
    {
        var merge = FieldWorksCommit(DateTimeOffset.UtcNow);
        await Receive(merge);
        var target = (await _api.GetEntry(_entry.Id))!;
        var source = await _api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "song" }, MorphType = MorphTypeKind.BoundStem });

        await _api.MergeEntries(source, target, target with { LexemeForm = source.LexemeForm.Copy(), MorphType = source.MorphType });

        var stamp = (await StampOfLastCommit())!;
        stamp.Seen.Should().Be(merge.Id);
        stamp.Shown.Should().BeEquivalentTo(new Dictionary<Guid, LexemeFormEdit.Form> { [_entry.Id] = new(target.LexemeForm, MorphTypeKind.Stem) });

        await _api.UndoMergeEntries(source.Id);

        (await _api.GetEntry(_entry.Id))!.LexemeForm["en"].Should().Be("sing");
        stamp = (await StampOfLastCommit())!;
        stamp.Seen.Should().Be(merge.Id);
        stamp.Shown.Should().BeEquivalentTo(new Dictionary<Guid, LexemeFormEdit.Form> { [_entry.Id] = new(source.LexemeForm, MorphTypeKind.BoundStem) });
    }

    /// <summary>The first merge chose the form of a word that is part of a third one by now</summary>
    [Fact]
    public async Task UndoingAMerge_WhenTheRemainingWordWasMergedItself()
    {
        var target = (await _api.GetEntry(_entry.Id))!;
        var source = await _api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "song" } });
        var third = await _api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "third" } });
        var merged = await _api.MergeEntries(source, target, target with { LexemeForm = source.LexemeForm.Copy() });
        await _api.MergeEntries(merged, third, third);

        await _api.UndoMergeEntries(source.Id);

        (await _api.GetEntry(source.Id)).Should().NotBeNull();
        await _api.UndoMergeEntries(target.Id);
        (await _api.GetEntry(target.Id))!.LexemeForm["en"].Should().Be("sing");
    }

    [Fact]
    public async Task AFormChangedWhileSomeoneChoosesOneForAMerge_IsNotWhatWasShown()
    {
        var shown = (await _api.GetEntry(_entry.Id))!;
        var source = await _api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "song" } });
        var later = shown.Copy();
        later.LexemeForm["en"] = "sings";
        await _api.UpdateEntry(shown, later);

        await _api.MergeEntries(source, shown, shown with { LexemeForm = source.LexemeForm.Copy() });

        (await StampOfLastCommit())!.Shown.Should().BeEquivalentTo(new Dictionary<Guid, LexemeFormEdit.Form> { [_entry.Id] = new(shown.LexemeForm, shown.MorphType) });
    }

    [Fact]
    public async Task AMergeThatKeepsTheForm_AndItsUndo_AreNoEditsOfTheForm()
    {
        var target = (await _api.GetEntry(_entry.Id))!;
        var source = await _api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "song" }, Note = { ["en"] = new RichString("note", "en") } });

        await _api.MergeEntries(source, target, target with { Note = source.Note.Copy() });
        (await StampOfLastCommit()).Should().BeNull();

        await _api.UndoMergeEntries(source.Id);
        (await StampOfLastCommit()).Should().BeNull();
    }

    [Fact]
    public async Task TheAuthorSetByACaller_StaysBesideTheStamp()
    {
        using (_fixture.GetService<CommitMetadataInterceptor>().Intercept(m => { m.AuthorName = "Someone"; m["OAuthClientId"] = "app"; }))
            await Edit(e => e.LexemeForm["en"] = "sang");

        var commit = (await Commits())[^1];
        commit.Metadata.AuthorName.Should().Be("Someone");
        commit.Metadata["OAuthClientId"].Should().Be("app");
        Read(commit).Should().NotBeNull();
    }

    [Fact]
    public async Task AReadonlyProjectStillRefusesTheEdit()
    {
        await _fixture.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Observer);

        var edit = () => Edit(e => e.LexemeForm["en"] = "sang");

        (await edit.Should().ThrowAsync<Exception>()).Which.GetBaseException().Should().BeOfType<ReadOnlyException>();
        (await _api.GetEntry(_entry.Id))!.LexemeForm["en"].Should().Be("sing");
    }

    [Fact]
    public async Task WithoutAMerge_NothingWasSeen()
    {
        // for example a recording that the server added, which carries the same author name
        await Receive(FieldWorksCommit(DateTimeOffset.UtcNow, clientId: Guid.NewGuid()));

        await Edit(e => e.LexemeForm["en"] = "sang");

        (await StampOfLastCommit())!.Seen.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItNamesTheNewestMerge_HoweverTheyArrived(bool newestFirst)
    {
        var now = DateTimeOffset.UtcNow;
        Commit[] merges = [FieldWorksCommit(now.AddHours(-3)), FieldWorksCommit(now.AddHours(-2)), FieldWorksCommit(now.AddHours(-1))];
        await Edit(e => e.LexemeForm["en"] = "sang");
        if (newestFirst)
        {
            foreach (var merge in merges.Reverse()) await Receive(merge);
        }
        else
        {
            await Receive(merges);
        }
        await Receive(FieldWorksCommit(now.AddMinutes(-30), clientId: Guid.NewGuid()));

        await Edit(e => e.LexemeForm["en"] = "sung");

        (await StampOfLastCommit())!.Seen.Should().Be(merges[^1].Id);
    }

    [Fact]
    public async Task TheStampReachesAnotherDeviceThroughTheServer_BesideEditsWithoutOne()
    {
        const string text = "\u1230\u120b\u121d \"q\" \\ ' \U0001f600 e\u0301 " + "{\"a\":1}";
        await Edit(e => e.LexemeForm["en"] = text);
        await Edit(e => e.LexemeForm["en"] = "sang");
        // an app from before the stamp
        await _fixture.DataModel.AddChange(Guid.NewGuid(),
            new JsonPatchChange<Entry>(_entry.Id, new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], "sung")));
        var sent = await Commits();

        var options = _fixture.HarmonyConfig.MakeLcmCrdtSyncJsonOptions();
        var onServer = JsonSerializer.Deserialize<ServerCommit[]>(JsonSerializer.Serialize(sent, options), JsonSerializerOptions.Web)!;
        var received = JsonSerializer.Deserialize<Commit[]>(JsonSerializer.Serialize(onServer, JsonSerializerOptions.Web), options)!;
        await using var other = MiniLcmApiFixture.Create(seedWs: false);
        await other.InitializeAsync();
        await ((ISyncable)other.DataModel).AddRangeFromSync(received);
        await other.GetService<SyncRepository>().UpdateSyncDate(DateTimeOffset.UtcNow, received.Select(c => c.Id));

        (await other.Api.GetEntry(_entry.Id))!.LexemeForm["en"].Should().Be("sung");
        var arrived = (await Commits(other)).ToDictionary(c => c.Id);
        foreach (var commit in sent)
        {
            var copy = arrived[commit.Id];
            copy.SyncDate().Should().NotBeNull();
            copy.Metadata[LexemeFormEdit.MetadataKey].Should().Be(commit.Metadata[LexemeFormEdit.MetadataKey]);
        }
        Read(arrived[sent[^2].Id])!.Shown[_entry.Id].LexemeForm["en"].Should().Be(text);
        Read(arrived[sent[^1].Id]).Should().BeNull();
    }
}
