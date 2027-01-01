using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.MiniLcmImp;
using LcmCrdt.Tests.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

namespace LcmCrdt.Tests.Merging;

/// <summary>A merge says which edits of its words and meanings its author had, by commit. Nobody can find that out later</summary>
public class SeenCommitsTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _ann = MiniLcmApiFixture.Create();
    private readonly MiniLcmApiFixture _ben = MiniLcmApiFixture.Create(seedWs: false);
    private Entry _source = null!, _target = null!, _other = null!;

    public async Task InitializeAsync()
    {
        await _ann.InitializeAsync();
        await _ben.InitializeAsync();
        _source = await CreateWord("source");
        _target = await CreateWord("target");
        _other = await CreateWord("other");
        await _ann.DataModel.SyncWith(_ben.DataModel);
    }

    public async Task DisposeAsync()
    {
        await _ann.DisposeAsync();
        await _ben.DisposeAsync();
    }

    private Task<Entry> CreateWord(string word) => _ann.Api.CreateEntry(new() { LexemeForm = { ["en"] = word }, Senses = [new() { Gloss = { ["en"] = word } }] });

    /// <returns>the commit</returns>
    private static async Task<Guid> SetNote(MiniLcmApiFixture device, Entry entry, string text)
    {
        await device.Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.Note["en"], new RichString(text, "en")));
        return (await Commits(device))[^1].Id;
    }

    private static async Task<Commit[]> Commits(MiniLcmApiFixture device)
    {
        await using var db = await device.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return [.. (await db.Set<Commit>().AsNoTracking().Include(c => c.ChangeEntities).ToArrayAsync()).OrderBy(c => c.CompareKey)];
    }

    /// <returns>what the merge that was written last says</returns>
    private static async Task<Guid[]> Seen(MiniLcmApiFixture device) => (await Commits(device)).SelectMany(c => c.ChangeEntities).Select(e => e.Change switch
    {
        MergeChange<Entry> merge => merge.SeenCommits,
        MergeChange<Sense> merge => merge.SeenCommits,
        _ => null
    }).Last(seen => seen is not null)!;

    private async Task<Guid[]> CommitsOf(params Guid[] ids) => [.. (await Commits(_ann)).Where(c => c.ChangeEntities.Any(e => ids.Contains(e.EntityId))).Select(c => c.Id)];

    private async Task Merge(Entry result, bool withMeanings = false) =>
        await _ann.Api.MergeEntries((await _ann.Api.GetEntry(_source.Id))!, (await _ann.Api.GetEntry(_target.Id))!, result, withMeanings ? new Dictionary<Guid, Guid> { [_source.Senses[0].Id] = _target.Senses[0].Id } : null);

    /// <summary>The newest commit of each device would say that she had both</summary>
    [Fact]
    public async Task WhenALaterEditOfSomebodyArrivesBeforeAnEarlierOne_OnlyTheOneThatArrivedIsNamed()
    {
        var missing = await SetNote(_ben, _source, "earlier");
        var arrived = await SetNote(_ben, _target, "later");
        var later = (await Commits(_ben)).Single(c => c.Id == arrived);
        await ((ISyncable)_ann.DataModel).AddRangeFromSync([later]);
        var ofOther = await SetNote(_ann, _other, "not about them");

        await Merge(_target);

        (await Seen(_ann)).Should().Contain(arrived).And.NotContain([missing, ofOther]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItNamesTheEditsOfTheWords_AndOfTheMeaningsThatItCombinesOrGivesAText(bool combinesMeanings)
    {
        foreach (var entry in new[] { _source, _target, _other })
        {
            await SetNote(_ann, entry, "note");
            await _ann.Api.UpdateSense(entry.Id, entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "changed"));
        }
        var target = (await _ann.Api.GetEntry(_target.Id))!;
        var result = target.Copy();
        if (!combinesMeanings) result.Senses[0].Gloss["en"] = "chosen";
        var expected = combinesMeanings
            ? await CommitsOf(_source.Id, _target.Id, _source.Senses[0].Id, _target.Senses[0].Id)
            : await CommitsOf(_source.Id, _target.Id, _target.Senses[0].Id);

        await Merge(result, combinesMeanings);

        (await Seen(_ann)).Should().BeEquivalentTo(expected);
    }

    /// <summary>A sync can come between looking at the two and merging them. Nobody has decided about what it brought</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatArrivedSinceTheUserLooked_IsNotNamed(bool isInMeaning)
    {
        var seen = await SetNote(_ann, _source, "seen");
        var (source, target) = ((await _ann.Api.GetEntry(_source.Id))!, (await _ann.Api.GetEntry(_target.Id))!);
        if (isInMeaning) await _ben.Api.UpdateSense(_source.Id, _source.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "arrived"));
        else await _ben.Api.UpdateEntry(_source.Id, new UpdateObjectInput<Entry>().Set(e => e.LiteralMeaning["en"], new RichString("arrived", "en")));
        var arrived = (await Commits(_ben))[^1].Id;
        await _ann.DataModel.SyncWith(_ben.DataModel);

        await _ann.Api.MergeEntries(source, target, target, new Dictionary<Guid, Guid> { [_source.Senses[0].Id] = _target.Senses[0].Id });

        (await Seen(_ann)).Should().Contain(seen).And.NotContain(arrived);
    }

    /// <summary>The edits are inside a change of another word there</summary>
    [Fact]
    public async Task ItNamesEditsThatAreInsideAnotherMergeOrAnUndo()
    {
        var api = _ann.GetService<CrdtMergeApi>();
        var result = _target.Copy();
        result.Senses[0].Gloss["en"] = "chosen";
        await Merge(result);
        await api.UndoMergeEntries(_source.Id);
        var (undo, merge) = ((await Commits(_ann))[^1].Id, (await Commits(_ann))[^2].Id);

        await api.SubmitCombineSenses(_target.Senses[0].Id, _other.Senses[0].Id);

        (await Seen(_ann)).Should().Contain([merge, undo]);
    }

    /// <summary>What was typed between the merge and the same merge again was seen by then</summary>
    [Fact]
    public async Task AMergeAfterAnUndo_NamesWhatWasTypedMeanwhile()
    {
        await Merge(_target);
        await _ann.Api.UndoMergeEntries(_source.Id);
        var typed = await SetNote(_ann, _source, "typed");
        await Merge(_target);
        (await Seen(_ann)).Should().Contain(typed);
    }

    public enum FromNewerApp { UnknownType, UnknownField, UnknownFieldInsideAMerge, Readable, UnknownTypeAboutSomethingElse }

    /// <summary>An update brings the part that her app left out. She never decided about it</summary>
    [Theory]
    [InlineData(FromNewerApp.UnknownType, false)]
    [InlineData(FromNewerApp.UnknownField, false)]
    [InlineData(FromNewerApp.UnknownFieldInsideAMerge, false)]
    [InlineData(FromNewerApp.Readable, true)]
    [InlineData(FromNewerApp.UnknownTypeAboutSomethingElse, true)]
    public async Task WhatANewerAppWrote_IsNamedOnlyIfAllOfItCouldBeRead(FromNewerApp kind, bool isNamed)
    {
        // The first path could be applied
        IChange patch = Patch(new Operation<Entry>("replace", "/Note/en", null, new RichString("new", "en")));
        IChange unknownField = Patch(new Operation<Entry>("replace", "/Note/en", null, new RichString("new", "en")), new Operation<Entry>("add", "/FieldFromTheFuture", null, "text"));
        IChange[] changes = kind switch
        {
            FromNewerApp.UnknownType => [patch, Unknown(_source.Id)],
            FromNewerApp.UnknownField => [unknownField],
            FromNewerApp.UnknownFieldInsideAMerge => [new MergeChange<Entry>(_other.Id, _source.Id, edits: [unknownField])],
            FromNewerApp.Readable => [patch],
            FromNewerApp.UnknownTypeAboutSomethingElse => [patch, Unknown(Guid.NewGuid())],
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var commit = SyncedCommit.Create((await Commits(_ann))[^1].HybridDateTime.DateTime.AddSeconds(1), changes);
        foreach (var change in commit.ChangeEntities) change.AuthoredModelVersion = _ann.HarmonyConfig.CurrentModelVersion + 1;
        await ((ISyncable)_ann.DataModel).AddRangeFromSync([commit]);

        await Merge(_target);

        (await Seen(_ann)).Contains(commit.Id).Should().Be(isNamed);

        IChange Patch(params Operation<Entry>[] operations) => new JsonPatchChange<Entry>(_source.Id, new JsonPatchDocument<Entry>([.. operations], _ann.HarmonyConfig.JsonSerializerOptions));

        IChange Unknown(Guid id) => JsonSerializer.Deserialize<IChange>($$"""{"$type":"ChangeFromTheFuture","EntityId":"{{id}}"}""", _ann.HarmonyConfig.JsonSerializerOptions)!;
    }

    [Fact]
    public async Task AMergeByFieldWorks_NamesThemToo()
    {
        var (note, ids) = (await SetNote(_ann, _source, "note"), new[] { _source.Id, _target.Id, _source.Senses[0].Id, _target.Senses[0].Id });
        var expected = await CommitsOf(ids);
        await _ann.GetService<CrdtMergeApi>().SubmitMergeEntries(_source.Id, _target.Id, new Dictionary<Guid, Guid> { [_source.Senses[0].Id] = _target.Senses[0].Id });
        (await Seen(_ann)).Should().BeEquivalentTo(expected).And.Contain(note);
    }
}
