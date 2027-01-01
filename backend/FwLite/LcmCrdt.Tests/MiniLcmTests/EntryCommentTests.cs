using LcmCrdt.Data;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.MiniLcmTests;

/// <summary>Comments on an entry's senses and examples belong to the entry, whatever happens to what they are about.</summary>
public class EntryCommentTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = new();
    private CrdtMiniLcmApi Api => _fixture.Api;
    private Entry _entry = null!;
    private Entry _other = null!;
    private Guid SenseId => _entry.Senses[0].Id;
    private Guid ExampleId => _entry.Senses[0].ExampleSentences[0].Id;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.GetService<CurrentProjectService>().UpdateLastUser("author", "author");
        _entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "commented" } },
            Senses =
            [
                new Sense
                {
                    Gloss = { { "en", "first" } },
                    ExampleSentences = [new ExampleSentence { Sentence = { { "en", new RichString("sentence", "en") } } }]
                },
                new Sense { Gloss = { { "en", "second" } } }
            ]
        });
        _other = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "other" } }, Senses = [new Sense { Gloss = { { "en", "elsewhere" } } }] });
    }

    public async Task DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    private async Task<CommentThread> Comment(SubjectType type, Guid subjectId, bool unread = true)
    {
        var comment = CommentTests.NewComment();
        var thread = await Api.CreateCommentThread(CommentTests.NewThread(type, subjectId), comment);
        if (unread) await Api.MarkCommentsUnread([comment.Id]);
        return thread;
    }

    private async Task<Guid[]> Filter(string field)
    {
        var entries = await Api.GetEntries(new(Filter: new() { GridifyFilter = $"{field}!=null" })).ToArrayAsync();
        var others = await Api.GetEntries(new(Filter: new() { GridifyFilter = $"{field}=null" })).ToArrayAsync();
        others.Should().NotContain(e => entries.Any(found => found.Id == e.Id));
        (entries.Length + others.Length).Should().Be(await Api.CountEntries());
        return [.. entries.Select(e => e.Id)];
    }

    /// <summary>What the word, its unread mark, the filters and the number above the list say must agree</summary>
    private async Task ShouldBeOn(Entry entry, params CommentThread[] threads)
    {
        var comments = await Api.GetEntryComments(entry.Id);
        comments.Threads.Select(t => t.Id).Should().BeEquivalentTo(threads.Select(t => t.Id));
        comments.Threads.Should().AllSatisfy(t => t.Comments.Should().ContainSingle());
        (await Api.GetUnreadCommentsForEntry(entry.Id).ToArrayAsync()).Select(c => c.CommentThreadId)
            .Should().BeEquivalentTo(threads.Select(t => t.Id));
        foreach (var field in new[] { "CommentThreads", "OpenCommentThreads", "UnreadComments" })
        {
            (await Filter(field)).Should().Equal([entry.Id], field);
        }
        (await Api.CountUnreadComments()).Should().Be(threads.Length);
    }

    private async Task ShouldBeNowhere()
    {
        foreach (var field in new[] { "CommentThreads", "OpenCommentThreads", "UnreadComments" })
        {
            (await Filter(field)).Should().BeEmpty(field);
        }
        (await Api.CountUnreadComments()).Should().Be(0);
    }

    [Fact]
    public async Task CommentsOnAllPartsOfAnEntryBelongToIt()
    {
        await ShouldBeOn(_entry,
            await Comment(SubjectType.Entry, _entry.Id),
            await Comment(SubjectType.Sense, SenseId),
            await Comment(SubjectType.ExampleSentence, ExampleId));
        var comments = await Api.GetEntryComments(_entry.Id);
        comments.DeletedSenses.Should().BeEmpty();
        comments.DeletedExamples.Should().BeEmpty();
        (await Api.GetEntryComments(_other.Id)).Threads.Should().BeEmpty();
        (await Api.GetUnreadCommentsForEntry(_other.Id).ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task ThreadsAreNewestFirst_AndTheirCommentsOldestFirst()
    {
        var older = await Comment(SubjectType.Sense, SenseId);
        var newer = await Comment(SubjectType.Entry, _entry.Id);
        var now = DateTimeOffset.UtcNow;
        await Api.AddUserComment(older.Id, CommentTests.NewComment("third") with { CreatedAt = now.AddHours(2) });
        await Api.AddUserComment(older.Id, CommentTests.NewComment("second") with { CreatedAt = now.AddHours(1) });

        var threads = (await Api.GetEntryComments(_entry.Id)).Threads;

        threads.Select(t => t.Id).Should().Equal(newer.Id, older.Id);
        threads[1].Comments!.Select(c => c.Text).Should().Equal("Comment", "second", "third");
    }

    [Fact]
    public async Task AResolvedOrReadThreadOnASenseIsNotFoundAsUnresolvedOrUnread()
    {
        var thread = await Comment(SubjectType.Sense, SenseId);
        await Api.SetCommentThreadStatus(thread.Id, ThreadStatus.Closed);
        await Api.MarkCommentThreadRead(thread.Id);

        (await Filter("CommentThreads")).Should().Equal(_entry.Id);
        (await Filter("OpenCommentThreads")).Should().BeEmpty();
        (await Filter("UnreadComments")).Should().BeEmpty();
    }

    [Fact]
    public async Task CommentsOnADeletedSenseAndItsExampleStayOnTheEntry()
    {
        var onSense = await Comment(SubjectType.Sense, SenseId);
        var onExample = await Comment(SubjectType.ExampleSentence, ExampleId);
        var before = await Api.GetEntry(_entry.Id);
        await Api.UpdateSense(_entry.Id, before!.Senses[0], WithGloss(before.Senses[0], "changed"));

        await Api.DeleteSense(_entry.Id, SenseId);

        await ShouldBeOn(_entry, onSense, onExample);
        var comments = await Api.GetEntryComments(_entry.Id);
        comments.DeletedSenses.Should().ContainSingle().Which.Gloss["en"].Should().Be("changed");
        comments.DeletedExamples.Should().ContainSingle().Which.Sentence["en"].GetPlainText().Should().Be("sentence");
    }

    private static Sense WithGloss(Sense sense, string gloss)
    {
        var copy = sense.Copy();
        copy.Gloss["en"] = gloss;
        return copy;
    }

    [Fact]
    public async Task CommentsOnADeletedExampleStayOnTheEntry()
    {
        var thread = await Comment(SubjectType.ExampleSentence, ExampleId);
        await Api.DeleteExampleSentence(_entry.Id, SenseId, ExampleId);
        await ShouldBeOn(_entry, thread);
        (await Api.GetEntryComments(_entry.Id)).DeletedExamples.Should().ContainSingle();
    }

    [Fact]
    public async Task ACommentWrittenAfterItsSenseWasDeletedIsFoundToo()
    {
        await Api.DeleteSense(_entry.Id, SenseId);
        await ShouldBeOn(_entry, await Comment(SubjectType.Sense, SenseId));
    }

    [Fact]
    public async Task CommentsGoWithASenseToAnotherEntry_AlsoWhenItIsDeletedThere()
    {
        var onSense = await Comment(SubjectType.Sense, SenseId);
        var onExample = await Comment(SubjectType.ExampleSentence, ExampleId);

        await Api.MoveSense(_other.Id, SenseId, new BetweenPosition(_other.Senses[0].Id, null), MoveKind.Reparent);
        await ShouldBeOn(_other, onSense, onExample);
        (await Api.GetEntryComments(_entry.Id)).Threads.Should().BeEmpty();

        await Api.DeleteSense(_other.Id, SenseId);
        await ShouldBeOn(_other, onSense, onExample);
        (await Api.GetEntryComments(_entry.Id)).Threads.Should().BeEmpty();
    }

    [Fact]
    public async Task CommentsOnASubsenseStayWithIt_WhenItsParentMovesAlone_AndWhenItsEntryIsMerged()
    {
        var subsense = await Api.CreateSense(_entry.Id, new Sense { ParentSenseId = SenseId, Gloss = { { "en", "a part of it" } } });
        var onSubsense = await Comment(SubjectType.Sense, subsense.Id);

        await Api.MoveSense(_other.Id, SenseId, new BetweenPosition(_other.Senses[0].Id, null), MoveKind.Reparent);
        (await Api.GetEntry(_entry.Id))!.Senses.Should().ContainSingle(s => s.Id == subsense.Id, "only its parent moves");
        await ShouldBeOn(_entry, onSubsense);

        var (source, target) = ((await Api.GetEntry(_entry.Id))!, (await Api.GetEntry(_other.Id))!);
        await Api.MergeEntries(source, target, target, new Dictionary<Guid, Guid>());
        (await Api.GetEntry(_other.Id))!.Senses.Should().ContainSingle(s => s.Id == subsense.Id);
        await ShouldBeOn(_other, onSubsense);
    }

    [Fact]
    public async Task CommentsFollowAMergedSense()
    {
        var onSense = await Comment(SubjectType.Sense, SenseId);
        var onExample = await Comment(SubjectType.ExampleSentence, ExampleId);
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new LcmCrdt.Changes.Merging.MergeChange<Sense>(SenseId, _other.Senses[0].Id));
        await ShouldBeOn(_other, onSense, onExample);
        var comments = await Api.GetEntryComments(_other.Id);
        comments.Threads.Should().ContainSingle(t => t.SubjectId == _other.Senses[0].Id);
        comments.DeletedSenses.Should().BeEmpty();
    }

    [Fact]
    public async Task CommentsFollowAMergedEntry()
    {
        var onEntry = await Comment(SubjectType.Entry, _entry.Id);
        var onSense = await Comment(SubjectType.Sense, SenseId);
        var onExample = await Comment(SubjectType.ExampleSentence, ExampleId);
        await Api.MergeEntries(_entry, _other, _other, new Dictionary<Guid, Guid>());
        await ShouldBeOn(_other, onEntry, onSense, onExample);
        await Api.UndoMergeEntries(_entry.Id);
        await ShouldBeOn(_entry, onEntry, onSense, onExample);
    }

    /// <summary>A merge only moves comments on what was there. In each case the comment was written before the delete</summary>
    [Theory]
    [InlineData(SubjectType.Sense, false, false)]
    [InlineData(SubjectType.Sense, false, true)]
    [InlineData(SubjectType.ExampleSentence, false, false)]
    [InlineData(SubjectType.ExampleSentence, false, true)]
    [InlineData(SubjectType.ExampleSentence, true, false)]
    [InlineData(SubjectType.ExampleSentence, true, true)]
    public async Task CommentsOnADeletedPartGoWithItsEntryIntoAnother(SubjectType deleted, bool isSenseCombined, bool isChain)
    {
        var thread = await Comment(deleted, deleted == SubjectType.Sense ? SenseId : ExampleId);
        await (deleted == SubjectType.Sense ? Api.DeleteSense(_entry.Id, SenseId) : Api.DeleteExampleSentence(_entry.Id, SenseId, ExampleId));
        var into = _other;
        var combined = isSenseCombined ? new Dictionary<Guid, Guid> { [SenseId] = _other.Senses[0].Id } : [];
        await Api.MergeEntries((await Api.GetEntry(_entry.Id))!, _other, _other, combined);
        if (isChain)
        {
            into = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "third" } } });
            await Api.MergeEntries((await Api.GetEntry(_other.Id))!, into, into, new Dictionary<Guid, Guid>());
        }
        await ShouldBeOn(into, thread);

        if (isSenseCombined)
        {
            // The sense that it became part of can go elsewhere
            var elsewhere = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "elsewhere" } } });
            await Api.MoveSense(elsewhere.Id, _other.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
            await ShouldBeOn(elsewhere, thread);
        }

        if (isChain) await Api.UndoMergeEntries(_other.Id);
        await Api.UndoMergeEntries(_entry.Id);
        await ShouldBeOn(_entry, thread);
    }

    [Fact]
    public async Task ACommentWrittenAfterItsSenseWasMergedGoesToTheOtherSense()
    {
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new LcmCrdt.Changes.Merging.MergeChange<Sense>(SenseId, _other.Senses[0].Id));
        await ShouldBeOn(_other, await Comment(SubjectType.Sense, SenseId));
    }

    [Fact]
    public async Task CommentsOnADeletedExampleGoWithItsSenseToAnotherEntry()
    {
        var thread = await Comment(SubjectType.ExampleSentence, ExampleId);
        await Api.DeleteExampleSentence(_entry.Id, SenseId, ExampleId);
        await Api.MoveSense(_other.Id, SenseId, new BetweenPosition(_other.Senses[0].Id, null), MoveKind.Reparent);
        await ShouldBeOn(_other, thread);
        (await Api.GetEntryComments(_other.Id)).DeletedExamples.Should().ContainSingle();
    }

    [Fact]
    public async Task AMoveAndADeleteAtTheSameTimeCountInTheirOrder()
    {
        // As after the clock was set back: all commits have this time, and only their counter tells the order
        _fixture.GetService<IHybridDateTimeProvider>().TakeLatestTime([new HybridDateTime(DateTimeOffset.UtcNow.AddHours(1), 0)]);
        List<CommentThread> threads = [];
        for (var i = 0; i < 10; i++)
        {
            var sense = await Api.CreateSense(_entry.Id, new Sense { Gloss = { { "en", $"sense {i}" } } });
            threads.Add(await Comment(SubjectType.Sense, sense.Id));
            await Api.MoveSense(_other.Id, sense.Id, new BetweenPosition(_other.Senses[0].Id, null), MoveKind.Reparent);
            await Api.DeleteSense(_other.Id, sense.Id);
        }
        await ShouldBeOn(_other, [.. threads]);
    }

    [Fact]
    public async Task ACommentThatArrivesBeforeItsSenseIsFoundOnceThatIsThere()
    {
        var senseId = Guid.NewGuid();
        var thread = await Comment(SubjectType.Sense, senseId);
        await ShouldBeNowhere();
        await Api.CreateSense(_entry.Id, new Sense { Id = senseId, Gloss = { { "en", "late" } } });
        await ShouldBeOn(_entry, thread);
    }

    [Fact]
    public async Task CommentsOfADeletedEntryAreNotCounted_AndNotMarkedAsReadWithAll()
    {
        var onEntry = await Comment(SubjectType.Entry, _entry.Id);
        var onSense = await Comment(SubjectType.Sense, SenseId);
        var elsewhere = await Comment(SubjectType.Entry, _other.Id);

        await Api.DeleteEntry(_entry.Id);

        await ShouldBeOn(_other, elsewhere);
        (await Api.MarkAllCommentsRead()).Should().ContainSingle();
        await ShouldBeNowhereUnread();
        // still there for the page of a deleted word
        (await Api.GetUnreadCommentsForEntry(_entry.Id).ToArrayAsync()).Select(c => c.CommentThreadId).Should().BeEquivalentTo([onEntry.Id, onSense.Id]);
        (await Api.GetEntryComments(_entry.Id)).DeletedSenses.Should().ContainSingle();

        async Task ShouldBeNowhereUnread()
        {
            (await Filter("UnreadComments")).Should().BeEmpty();
            (await Api.CountUnreadComments()).Should().Be(0);
        }
    }

    [Fact]
    public async Task CommentsOfARestoredEntryComeBackAsUnread()
    {
        var onEntry = await Comment(SubjectType.Entry, _entry.Id);
        var onSense = await Comment(SubjectType.Sense, SenseId);
        await Api.DeleteEntry(_entry.Id);
        await ShouldBeNowhere();

        // like the button Restore
        await _fixture.GetService<EntryRestoreService>().RestoreEntry(_entry.Id);

        await ShouldBeOn(_entry, onEntry, onSense);
        (await Api.GetEntryComments(_entry.Id)).DeletedSenses.Should().BeEmpty();
    }

    [Fact]
    public async Task AThreadWithoutAKnownSubjectIsCountedNowhere()
    {
        await Comment(SubjectType.Sense, Guid.NewGuid());
        await Comment(SubjectType.ExampleSentence, Guid.NewGuid());
        await Comment(SubjectType.Unknown, SenseId);
        await ShouldBeNowhere();
    }
}
