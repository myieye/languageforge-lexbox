using System.Data;
using System.Text;
using System.Text.Json;
using FwLiteShared.Events;
using FwLiteShared.Sync;
using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Tests.LocalSync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Reviews;

public class ReviewMarkTests
{
    /// <summary>This is stored for ever, in every project. Never change it</summary>
    [Fact]
    public void TheStoredFormat()
    {
        const string storedId = "0515230a-911e-586e-16e8-152a8597f83d";
        var id = new Guid("11111111-2222-3333-4444-555555555555");
        ReviewMark.IdFor(id).ToString().Should().Be(storedId);
        var options = TestJsonOptions.Harmony();
        JsonSerializer.Serialize<IChange>(new SetReviewMarkChange(ReviewMark.IdFor(id), id, [new("aaaaaaaa-0000-0000-0000-000000000001")]), options)
            .Should().Be($$"""{"$type":"SetReviewMarkChange","EntryId":"{{id}}","Seen":["aaaaaaaa-0000-0000-0000-000000000001"],"EntityId":"{{storedId}}"}""");
        JsonSerializer.Serialize<IChange>(new SetReviewMarkChange(ReviewMark.IdFor(id), id, null, removed: true), options)
            .Should().Be($$"""{"$type":"SetReviewMarkChange","EntryId":"{{id}}","Removed":true,"EntityId":"{{storedId}}"}""");
    }

    [Fact]
    public async Task MarkingAndUndoingIt_ReachesTheOtherDevice()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        (await devices.First.Review(entry.Id)).Should().Match<EntryReview>(r => r.State == ReviewState.NotReviewed && r.ReviewedAt == null && r.AuthorName == null);
        (await devices.First.Api.HasReviewMarks()).Should().BeFalse();
        var loaded = (await devices.First.Api.GetEntryWithReview(entry.Id))!;
        loaded.Entry.Id.Should().Be(entry.Id);
        (await devices.First.Api.MarkReviewed([new(entry.Id, loaded.Review.Seen)])).Should().Be(1);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
        (await devices.Second.Api.HasReviewMarks()).Should().BeTrue();
        var review = await devices.Second.Review(entry.Id);
        review.AuthorName.Should().Be("First");
        review.ReviewedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));

        await devices.Second.Api.RemoveReviewMark(entry.Id);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.NotReviewed);
        (await devices.First.Api.HasReviewMarks()).Should().BeFalse("a mark taken away is no use of reviewing");
        (await devices.First.Api.GetEntryWithReview(Guid.NewGuid())).Should().BeNull();
    }

    /// <summary>A default view belongs to no word, whichever device it comes from</summary>
    [Fact]
    public async Task ADefaultView_LeavesTheMarksAlone()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Mark(entry.Id);
        await devices.Second.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Manager);
        await devices.Second.Api.SetDefaultView(nameof(ViewBase.FieldWorks));
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
        (await devices.First.Api.GetDefaultView()).Should().Be(nameof(ViewBase.FieldWorks));
        (await devices.First.GetService<HistoryService>().ChangesSinceReview(entry.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task AnEditThatArrivesBetweenLoadingAndMarking_IsNotSeen()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        var loaded = (await devices.First.Api.GetEntryWithReview(entry.Id))!;
        await devices.Second.Add(entry.Gloss("arrives before the click"));
        await devices.Sync();
        await devices.First.Api.MarkReviewed([new(entry.Id, loaded.Review.Seen)]);
        (await devices.First.Review(entry.Id)).State.Should().Be(ReviewState.ChangedSince);
        await devices.First.Mark(entry.Id);
        (await devices.First.Review(entry.Id)).State.Should().Be(ReviewState.Reviewed);
    }

    /// <summary>
    /// Another person's edit and mark arrive while the word is on the screen. What that mark had seen must not count as seen here,
    /// or the word ends as reviewed although nobody saw both edits
    /// </summary>
    [Theory]
    [InlineData(true, ReviewState.ChangedSince)]
    [InlineData(false, ReviewState.Reviewed)]
    public async Task AnEditAndItsMarkThatArriveBetweenLoadingAndMarking(bool withAnEditTheOtherNeverSaw, ReviewState expected)
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        var (other, reviewer) = (devices.First, devices.Second);
        if (withAnEditTheOtherNeverSaw) await reviewer.Add(entry.Gloss("only the reviewer has this"));
        var loaded = (await reviewer.Api.GetEntryWithReview(entry.Id))!;
        await other.Add(new JsonPatchChange<Entry>(entry.Id, new() { Operations = { new("replace", "/CitationForm/en", null, "not on the reviewer's screen") } }));
        var editOfOther = (await other.Review(entry.Id)).Seen.Except(loaded.Review.Seen).Should().ContainSingle().Subject;
        await other.Mark(entry.Id);
        await devices.Sync();

        await reviewer.Api.MarkReviewed([new(entry.Id, loaded.Review.Seen)]);
        await devices.Sync();

        await devices.BothShouldSay(entry.Id, expected);
        var mark = await reviewer.DbContext.ReviewMarks.SingleAsync();
        mark.AuthorName.Should().Be(withAnEditTheOtherNeverSaw ? "Second" : "First", "a mark that covers everything stays");
        if (withAnEditTheOtherNeverSaw) mark.Seen.Should().NotContain(editOfOther);
        await reviewer.Mark(entry.Id);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ALateOfflineEdit_MakesItStale_AndMarkingAgainClearsThat(bool order)
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.Second.Add(entry.Gloss("offline"));
        await devices.First.Mark(entry.Id);
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);
        var history = devices.First.GetService<HistoryService>();
        var change = (await history.ChangesSinceReview(entry.Id)).Should().ContainSingle().Subject;
        change.Metadata.AuthorName.Should().Be("Second");
        change.Changes.Single().Info.Entry!.Headword.Should().Be("word");
        await devices.Second.Mark(entry.Id);
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
        (await history.ChangesSinceReview(entry.Id)).Should().BeEmpty();
    }

    /// <summary>Nobody saw the word as it is now</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoReviewersOffline_WhoSawDifferentEdits(bool order)
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        foreach (var device in new[] { devices.First, devices.Second })
        {
            await device.Add(entry.Gloss("edit of this device"));
            await device.Mark(entry.Id);
        }
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);
        await devices.First.DbContext.ReviewMarks.SingleAsync();
    }

    /// <summary>Somebody who was offline marks later. Words that others had edited and checked meanwhile stay checked, by the one who saw more</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ALaterMarkThatSawLess_DoesNotReplaceOneThatSawMore(bool order)
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Add(entry.Gloss("edited and checked"));
        await devices.First.Mark(entry.Id);
        await devices.Second.Mark(entry.Id);
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
        (await devices.Second.Review(entry.Id)).AuthorName.Should().Be("First");

        //and the word can still go stale and be cleared
        await devices.Second.Add(entry.Gloss("later"));
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);
        await devices.Second.Mark(entry.Id);
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
        (await devices.First.Review(entry.Id)).AuthorName.Should().Be("Second");
    }

    /// <summary>
    /// A mark that saw less is ignored, so the list must never lose a commit, or nobody could clear the word again.
    /// Here the commit that changed only a sense leaves the word with that sense
    /// </summary>
    [Fact]
    public async Task TheListOfWhatWasSeen_NeverGetsShorter()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        var device = devices.First;
        var other = await device.SeedEntry("other");
        await device.Add(entry.Gloss("only the sense"));
        await device.Mark(entry.Id);
        var before = (await device.Review(entry.Id)).Seen;
        await device.Api.MoveSense(other.Id, entry.Senses[0].Id, new(other.Senses[0].Id, null), MoveKind.Reparent);
        var after = await device.Review(entry.Id);
        after.State.Should().Be(ReviewState.ChangedSince);
        after.Seen.Should().HaveCount(before.Length + 1).And.Contain(before);
        await device.Mark(entry.Id);
        (await device.Review(entry.Id)).State.Should().Be(ReviewState.Reviewed);
    }

    /// <summary>The device that deleted the sense also has a snapshot of it in its old word. A replay doesn't make that one</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task ASenseDeletedByOneAndMovedByTheOther_GivesOneAnswer(bool order)
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        var other = await devices.Second.SeedEntry("other");
        await devices.Second.Api.MoveSense(other.Id, entry.Senses[0].Id, new(other.Senses[0].Id, null), MoveKind.Reparent);
        await devices.Second.Mark(entry.Id, other.Id);
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
        await devices.BothShouldSay(other.Id, ReviewState.ChangedSince);
    }

    /// <summary>An approval can write the text and the mark together, and nobody knows a commit's id before it is made</summary>
    [Fact]
    public async Task AMarkInTheSameCommitAsAnEdit()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Add(entry.Gloss("approved"), new SetReviewMarkChange(ReviewMark.IdFor(entry.Id), entry.Id, (await devices.First.Review(entry.Id)).Seen));
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
    }

    private static IChange FromJson(Guid entryId, string members) => JsonSerializer.Deserialize<IChange>(
        $$"""{"$type":"SetReviewMarkChange","EntryId":"{{entryId}}",{{members}}"EntityId":"{{ReviewMark.IdFor(entryId)}}"}""", TestJsonOptions.Harmony())!;

    /// <summary>A later app may write what was seen in another member. An app that can't read that knows only that somebody marked the word</summary>
    [Theory]
    [InlineData("")]
    [InlineData("\"Seen\":null,")]
    [InlineData("\"SeenUntil\":{\"Commit\":\"x\"},")]
    public async Task AMarkWhoseSeenThisAppCantRead_AsksForAnotherCheck(string members)
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        var mark = FromJson(entry.Id, members);
        foreach (var options in new[] { TestJsonOptions.Harmony(), TestJsonOptions.Sync() })
        {
            var sentOn = JsonSerializer.Serialize(mark, options);
            sentOn.Should().NotContainEquivalentOf("\"Removed\"");
            sentOn.Contains("SeenUntil").Should().Be(members.Contains("SeenUntil"), "it isn't ours to drop");
        }

        HistoryService.ChangeNameHelper(mark).Should().Be("Mark as reviewed");
        await devices.First.Add(mark);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);
        (await devices.Second.Review(entry.Id)).AuthorName.Should().Be("First");

        await devices.Second.Mark(entry.Id);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
        // This one can be read and saw everything this app knows of, so it still counts
        await devices.First.Add(mark);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
        await devices.Second.Add(entry.Gloss("later"));
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);

        await devices.First.Api.RemoveReviewMark(entry.Id);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.NotReviewed);
        await devices.First.Add(mark);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);
    }

    /// <summary>Two people edit, mark and take marks away, partly offline, and one of them has a later app whose marks can't be read here</summary>
    [Theory, InlineData(1), InlineData(2), InlineData(3)]
    public async Task MarksThatThisAppCantRead_GiveOneAnswer_InAnyOrderOfArrival(int seed)
    {
        var random = new Random(seed);
        var (devices, first) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        Entry[] words = [first, await devices.First.SeedEntry("second"), await devices.First.SeedEntry("third")];
        await devices.Sync();
        var before = (await Commits(devices.First)).Select(c => c.Id).ToHashSet();
        for (var i = 0; i < 40; i++)
        {
            var (device, word) = (random.Next(2) == 0 ? devices.First : devices.Second, random.GetItems(words, 1)[0]);
            switch (random.Next(6))
            {
                case 0: await device.Add(word.Gloss($"edit {i}")); break;
                case 1: await device.Api.RemoveReviewMark(word.Id); break;
                case 2: await devices.Sync(random.Next(2) == 0); break;
                case 3: await device.Add(FromJson(word.Id, "\"SeenUntil\":1,")); break;
                default: await device.Mark(word.Id); break;
            }
        }
        await devices.Sync();
        Task<EntryReview[]> Answer(MiniLcmApiFixture device) => device.Api.GetEntryReviews([.. words.Select(w => w.Id)]);
        var expected = await Answer(devices.First);
        (await Answer(devices.Second)).Should().BeEquivalentTo(expected);

        await using var late = MiniLcmApiFixture.Create(seedWs: false, projectId: devices.First.Api.ProjectData.Id);
        await late.InitializeAsync();
        var commits = await Commits(devices.First);
        await ((ISyncable)late.DataModel).AddRangeFromSync(commits.Where(c => before.Contains(c.Id)));
        var arriving = commits.Where(c => !before.Contains(c.Id)).ToArray();
        random.Shuffle(arriving);
        foreach (var batch in arriving.Chunk(random.Next(1, 6))) await ((ISyncable)late.DataModel).AddRangeFromSync(batch);
        (await Answer(late)).Should().BeEquivalentTo(expected);
        await late.DataModel.RegenerateSnapshots();
        (await Answer(late)).Should().BeEquivalentTo(expected);

        // Read again for each device, because a device attaches its snapshots to them
        static async Task<Commit[]> Commits(MiniLcmApiFixture device) =>
            [.. (await device.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()))).MissingFromClient.DefaultOrder()];
    }

    [Fact]
    public async Task TakingAMarkAway_SaysSo_WhateverElseItHas()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        foreach (var members in new[] { "", "\"Seen\":null,", "\"Seen\":[],", "\"AddedByALaterApp\":1," })
        {
            await devices.First.Mark(entry.Id);
            await devices.First.Add(FromJson(entry.Id, members + "\"Removed\":true,"));
            await devices.Sync();
            await devices.BothShouldSay(entry.Id, ReviewState.NotReviewed);
        }
    }

    /// <summary>One takes the mark away because something is wrong. The other marks the word later without knowing that</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task AMarkByAPersonWhoDidNotKnowThatOneWasTakenAway(bool order)
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Mark(entry.Id);
        await devices.Sync();
        await devices.Second.Add(entry.Gloss("so that it can be marked"));
        await devices.First.Api.RemoveReviewMark(entry.Id);
        await devices.Second.Mark(entry.Id);
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);
        var why = (await devices.Second.GetService<HistoryService>().ChangesSinceReview(entry.Id)).Should().ContainSingle().Subject;
        why.ChangeName.Should().Be("Remove reviewed mark");
        why.Metadata.AuthorName.Should().Be("First");
        await devices.Second.Mark(entry.Id);
        await devices.Sync(order);
        await devices.BothShouldSay(entry.Id, ReviewState.Reviewed);
    }

    /// <summary>The mark of an older app names a commit it had but couldn't read completely. An app that can read it asks for another look</summary>
    [Fact]
    public async Task AChangeThatTheMarkersAppWasTooOldToRead()
    {
        var nextVersion = 0;
        var (devices, entry) = await TwoDevices.CreateWithEntry(services => services.Configure<HarmonyConfig>(config =>
        {
            nextVersion = config.CurrentModelVersion + 1;
            config.ModelVersionBuilder.Add(nextVersion, "A new field in senses", v => v.Change<JsonPatchChange<Sense>>());
        }));
        await using var _ = devices;
        var (newer, older) = (devices.First, devices.Second);
        newer.HarmonyConfig.CurrentModelVersion.Should().Be(nextVersion);
        await newer.Add(entry.Gloss("stands for something the older app can't read"));
        await devices.Sync();
        await older.Mark(entry.Id);
        await devices.Sync();
        (await older.Review(entry.Id)).State.Should().Be(ReviewState.Reviewed, "its user can't do more");
        (await newer.Review(entry.Id)).State.Should().Be(ReviewState.ChangedSince);
        (await newer.GetService<HistoryService>().ChangesSinceReview(entry.Id)).Should().ContainSingle();
        await newer.Mark(entry.Id);
        await devices.Sync();
        (await newer.Review(entry.Id)).State.Should().Be(ReviewState.Reviewed);
        (await older.Review(entry.Id)).State.Should().Be(ReviewState.Reviewed);
    }

    [Fact]
    public async Task AChangeOfAnUnknownType_CountsAndCanBeCleared()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        var device = devices.First;
        await device.Mark(entry.Id);
        var commit = await devices.Second.DataModel.AddChange(Guid.NewGuid(), entry.Gloss("x"));
        var options = device.HarmonyConfig.JsonSerializerOptions;
        var json = JsonSerializer.Serialize(commit, options).Replace("jsonPatch:Sense", "FromTheFuture");
        await ((ISyncable)device.DataModel).AddRangeFromSync([JsonSerializer.Deserialize<Commit>(json, options)!]);
        (await device.Review(entry.Id)).State.Should().Be(ReviewState.ChangedSince);
        (await device.GetService<HistoryService>().ChangesSinceReview(entry.Id)).Single().Changes.Single().Entity.Change.Should().BeOfType<OpaqueChange>();
        await device.Mark(entry.Id);
        (await device.Review(entry.Id)).State.Should().Be(ReviewState.Reviewed);
    }

    [Fact]
    public async Task TheScreenIsTold_WhenAMarkComesOrGoesBySync()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry(LocalSyncTestHelpers.AddLocalSyncServices);
        await using var _ = devices;
        var told = new List<Guid>();
        using var subscription = devices.First.GetService<ProjectEventBus>()
            .OnEntriesChanged(devices.First.GetService<CurrentProjectService>().Project).Subscribe(e => told.AddRange(e.ChangedEntryIds));
        async Task Sync() => await devices.First.GetService<SyncResultsProcessor>().SendNotifications(await devices.First.SyncWith(devices.Second));

        await devices.Second.Mark(entry.Id);
        await Sync();
        told.Should().Equal(entry.Id);
        await devices.Second.Api.RemoveReviewMark(entry.Id);
        await Sync();
        told.Should().Equal(entry.Id, entry.Id);
        await Sync();
        told.Should().HaveCount(2, "nothing came");
    }

    /// <summary>Such a mark would only say that somebody marked the word</summary>
    [Fact]
    public async Task MarkingWithoutWhatWasSeen_IsRefused()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Mark(entry.Id);
        await devices.First.Add(entry.Gloss("later"));
        var mark = () => devices.First.Api.MarkReviewed([JsonSerializer.Deserialize<CheckedEntry>($$"""{"EntryId":"{{entry.Id}}"}""")!]);
        await mark.Should().ThrowAsync<ArgumentException>();
        (await devices.First.Review(entry.Id)).State.Should().Be(ReviewState.ChangedSince);
    }

    /// <summary>Every query from the screen is normalized first</summary>
    [Fact]
    public void ANormalizedQuery_StillAsksForWhatNeedsReview()
    {
        FilterQueryOptions[] queries = [new(NeedsReview: true), new GlossRowOptions { NeedsReview = true }, new QueryOptions(NeedsReview: true), new IndexQueryOptions(NeedsReview: true)];
        queries.Select(q => q.Normalized(NormalizationForm.FormD)).Should().OnlyContain(q => q.NeedsReview).And.OnlyContain(q => q.HasFilter);
    }

    /// <summary>The edit doesn't say which word it is in, and the sense is no longer there to tell</summary>
    [Fact]
    public async Task ALateEditOfADeletedSense_AlsoReachesTheList()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        await devices.First.Mark(entry.Id);
        (await devices.First.ToReview()).Should().BeEmpty();
        await devices.Second.Add(entry.Gloss("offline"));
        await devices.Sync();
        (await devices.First.Review(entry.Id)).State.Should().Be(ReviewState.ChangedSince);
    }

    /// <summary>A patch can also restore a sense, and put it into another word. The word it was in then has nothing left that wasn't seen</summary>
    [Fact]
    public async Task ASenseThatIsRestoredInAnotherWord_ReachesTheListForBoth()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        var other = await devices.First.SeedEntry("other");
        await devices.First.Mark(entry.Id, other.Id);
        await devices.First.Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        (await devices.First.ToReview()).Should().Equal(entry.Id);

        await devices.First.Add(new JsonPatchChange<Sense>(entry.Senses[0].Id, new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null).Replace(s => s.EntryId, other.Id)));

        (await devices.First.Api.GetEntry(other.Id))!.Senses.Should().HaveCount(2);
        var reviews = await devices.First.Api.GetEntryReviews([entry.Id, other.Id]);
        (await devices.First.ToReview()).Should().BeEquivalentTo(reviews.Where(r => r.State != ReviewState.Reviewed).Select(r => r.EntryId));
    }

    [Fact]
    public async Task MoreEditsAtOnceThanAreLookedAtOneByOne_AllReachTheList()
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        await device.GetService<CurrentProjectService>().UpdateLastUser("somebody", "somebody");
        var (first, second) = (await device.SeedEntry("first"), await device.SeedEntry("second"));
        await device.Mark(first.Id, second.Id);
        (await device.ToReview()).Should().BeEmpty();
        await device.Add([.. Enumerable.Range(0, 600).Select(i => first.Gloss($"{i}"))]);
        await device.Add(second.Gloss("last"));
        (await device.ToReview()).Should().BeEquivalentTo([first.Id, second.Id]);
    }

    /// <summary>As VACUUM may do. The list is kept with the number of the last commit it knows</summary>
    [Fact]
    public async Task CommitsThatAreNumberedAnew_DoNotHideAnEdit()
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        await device.GetService<CurrentProjectService>().UpdateLastUser("somebody", "somebody");
        var (first, second) = (await device.SeedEntry("first"), await device.SeedEntry("second"));
        await device.Mark(first.Id, second.Id);
        (await device.ToReview()).Should().BeEmpty();
        await device.DbContext.Database.ExecuteSqlRawAsync("UPDATE Commits SET rowid = rowid - 1000; UPDATE Commits SET rowid = rowid + 998");
        await device.Add(first.Gloss("1"));
        for (var i = 0; i < 3; i++) await device.Add(second.Gloss($"{i}"));
        (await device.ToReview()).Should().BeEquivalentTo([first.Id, second.Id]);
    }

    /// <summary>With every word of a large project marked, reading it all took seconds after each edit, because the screen shows how many are left</summary>
    [Fact]
    public async Task AnEditOrMarkOfOneWord_DoesNotLookAtTheWholeProjectAgain()
    {
        await using var device = MiniLcmApiFixture.Create();
        await device.InitializeAsync();
        await device.GetService<CurrentProjectService>().UpdateLastUser("somebody", "somebody");
        var (first, second) = (await device.SeedEntry("first"), await device.SeedEntry("second"));
        await device.Mark(first.Id, second.Id);
        (await device.ToReview()).Should().BeEmpty();
        var queries = device.GetService<ReviewQueries>();
        var reads = queries.WholeProjectReads;
        reads.Should().BePositive();

        await device.Add(first.Gloss("later"));
        (await device.ToReview()).Should().Equal(first.Id);
        await device.Api.UpdateEntry(second.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm["en"], "renamed"));
        (await device.ToReview()).Should().BeEquivalentTo([first.Id, second.Id]);
        await device.Mark(first.Id);
        (await device.ToReview()).Should().Equal(second.Id);
        queries.WholeProjectReads.Should().Be(reads);

        await device.Api.DeleteSense(first.Id, first.Senses[0].Id);
        (await device.ToReview()).Should().BeEquivalentTo([first.Id, second.Id]);
        queries.WholeProjectReads.Should().Be(reads + 1, "the sense is gone, so nothing says which word it was in");
    }

    /// <summary>The list scrolls to the selected word with this</summary>
    [Fact]
    public async Task ThePlaceInTheListOfWordsToReview()
    {
        var (devices, first) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        var second = await devices.First.SeedEntry("word that comes later");
        await devices.First.Mark(first.Id);
        var options = new IndexQueryOptions(NeedsReview: true);
        (await devices.First.Api.GetEntryIndex(second.Id, null, options)).Should().Be(0);
        (await devices.First.Api.GetEntryIndex(first.Id, null, options)).Should().Be(-1);
    }

    [Fact]
    public async Task MarkingMany_SkipsWhatIsReviewed()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        var (stale, fresh) = (await devices.First.SeedEntry("stale"), await devices.First.SeedEntry("fresh"));
        await devices.First.Mark(entry.Id, stale.Id);
        await devices.First.Add(stale.Gloss("later"));
        await devices.Sync();
        (await devices.Second.Mark(entry.Id, stale.Id, fresh.Id)).Should().Be(2);
        (await devices.Second.Mark(entry.Id, stale.Id, fresh.Id)).Should().Be(0);
        await devices.Sync();
        (await devices.First.Review(entry.Id)).AuthorName.Should().Be("First");
        (await devices.First.Review(stale.Id)).AuthorName.Should().Be("Second");
        (await devices.First.ToReview()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(UserProjectRole.Manager, true)]
    [InlineData(UserProjectRole.Editor, true)]
    [InlineData(UserProjectRole.Commenter, false)]
    [InlineData(UserProjectRole.Observer, false)]
    public async Task OnlyEditorsAndManagersMayMark(UserProjectRole role, bool may)
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Mark(entry.Id);
        var other = await devices.First.SeedEntry("other");
        await devices.First.GetService<CurrentProjectService>().UpdateUserRole(role);
        var mark = () => devices.First.Mark(other.Id);
        var remove = () => devices.First.Api.RemoveReviewMark(entry.Id);
        if (may)
        {
            await mark.Should().NotThrowAsync();
            await remove.Should().NotThrowAsync();
        }
        else
        {
            await mark.Should().ThrowAsync<ReadOnlyException>();
            await remove.Should().ThrowAsync<ReadOnlyException>();
        }
    }

    [Fact]
    public async Task ADeletedWord_KeepsItsMark()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Api.DeleteEntry(entry.Id);
        await devices.Second.Mark(entry.Id);
        await devices.Sync();
        foreach (var device in new[] { devices.First, devices.Second })
        {
            (await device.ToReview()).Should().BeEmpty();
            (await device.DbContext.ReviewMarks.SingleAsync()).Seen.Should().NotBeEmpty();
            (await device.Review(entry.Id)).State.Should().Be(ReviewState.ChangedSince);
        }
    }

    /// <summary>
    /// An app or FwHeadless that doesn't know the mark stores it as it came, with camelCase names, and can't apply it.
    /// The rule also reads the stored changes themselves
    /// </summary>
    [Theory, InlineData(2), InlineData(LcmCrdtKernel.ReviewedMarkModelVersion - 1)]
    public async Task MarksStoredByAnOlderApp_AreThereAfterTheUpgrade(int version)
    {
        await using var app = MiniLcmApiFixture.Create();
        await app.InitializeAsync();
        var (reviewed, unmarked, unseenUnmark) = (await app.SeedEntry("reviewed"), await app.SeedEntry("unmarked"), await app.SeedEntry("unseen"));
        var unreadable = await app.SeedEntry("unreadable");
        await app.Mark(reviewed.Id, unmarked.Id, unseenUnmark.Id);
        var seen = (await app.Review(unseenUnmark.Id)).Seen;
        await app.Api.RemoveReviewMark(unmarked.Id);
        await app.Api.RemoveReviewMark(unseenUnmark.Id);
        await app.Api.MarkReviewed([new(unseenUnmark.Id, seen)]);
        await app.Add(FromJson(unreadable.Id, "\"SeenUntil\":1,"));
        var ids = new[] { reviewed.Id, unmarked.Id, unseenUnmark.Id, unreadable.Id };
        var expected = await app.Api.GetEntryReviews(ids);
        expected.Select(r => r.State).Should().Equal(ReviewState.Reviewed, ReviewState.NotReviewed, ReviewState.ChangedSince, ReviewState.ChangedSince);

        await app.DbContext.Database.ExecuteSqlAsync($"DELETE FROM ReviewMark");
        await app.DbContext.Database.ExecuteSqlAsync($"DELETE FROM Snapshots WHERE TypeName = 'ReviewMark'");
        (await OlderApp.StoreChanges(app, version)).Should().BeEquivalentTo(nameof(SetReviewMarkChange));
        await OlderApp.StoreModelVersion(app.DataModel, version);
        (await app.Api.GetEntryReviews(ids)).Should().OnlyContain(r => r.State == ReviewState.NotReviewed);

        (await app.DataModel.ReconcileModelVersions()).StoredVersion.Should().Be(version);

        (await app.Api.GetEntryReviews(ids)).Should().BeEquivalentTo(expected);
        (await app.GetService<HistoryService>().ChangesSinceReview(unseenUnmark.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task AWordDeletedAndMarkedOffline_ThenRestored_NeedsAnotherCheck()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Api.DeleteEntry(entry.Id);
        await devices.Second.Mark(entry.Id);
        await devices.Sync();
        await devices.First.GetService<EntryRestoreService>().RestoreEntry(entry.Id);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);
    }

    [Fact]
    public async Task ARestoredWordThatGetsALatePart_ReachesTheList()
    {
        var (devices, entry) = await TwoDevices.CreateWithEntry();
        await using var _ = devices;
        await devices.First.Mark(entry.Id);
        await devices.Sync();
        (await devices.First.ToReview()).Should().BeEmpty();
        var restore = devices.First.GetService<EntryRestoreService>();
        await devices.First.Api.DeleteEntry(entry.Id);
        await devices.Second.Api.CreateSense(entry.Id, new Sense { Gloss = { ["en"] = "added offline" } });
        await restore.RestoreEntry(entry.Id);
        await devices.First.ToReview();
        await devices.Sync();

        (await restore.RestoreLateParts()).Should().Equal(entry.Id);

        (await devices.First.Api.GetEntry(entry.Id))!.Senses.Should().HaveCount(entry.Senses.Count + 1);
        (await devices.First.ToReview()).Should().Equal(entry.Id);
        await devices.Sync();
        await devices.BothShouldSay(entry.Id, ReviewState.ChangedSince);
    }

    /// <summary>The other way round, a change that is stored between the two would count as seen though the text doesn't have it</summary>
    [Fact]
    public async Task AWordThatChangesWhileItIsLoaded_NeverComesWithAChangeThatItsTextLacks()
    {
        await using var device = MiniLcmApiFixture.Create(fileBacked: true);
        await device.InitializeAsync();
        var entry = await device.SeedEntry();
        var before = (await device.Api.GetEntryReviews([entry.Id])).Single().Seen.Length;
        var edits = Task.Run(async () =>
        {
            for (var i = 1; i <= 40; i++) await device.Add(entry.Gloss($"{i}"));
        });
        while (!edits.IsCompleted)
        {
            var loaded = (await device.Api.GetEntryWithReview(entry.Id))!;
            var shown = int.TryParse(loaded.Entry.Senses[0].Gloss["en"], out var edit) ? edit : 0;
            (loaded.Review.Seen.Length - before).Should().BeLessThanOrEqualTo(shown);
        }
        await edits;
    }
}
