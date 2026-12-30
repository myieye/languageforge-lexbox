using System.Diagnostics.CodeAnalysis;
using FwLiteShared.Sync;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Merging;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SystemTextJsonPatch;

namespace FwLiteShared.Tests.Sync;

public class SyncResultsProcessorTests
{
    [Fact]
    public void GetUnreadCommentsFromSyncResults_ReturnsCreatedUserComments()
    {
        var threadId = Guid.NewGuid();
        var comment = new UserComment
        {
            Id = Guid.NewGuid(),
            CommentThreadId = threadId,
            Text = "synced comment"
        };
        var commentChange = new CreateUserCommentChange(comment);
        var commitId = Guid.NewGuid();
        var commit = new FakeCommit(commitId, new HybridDateTime(DateTimeOffset.UtcNow, 0))
        {
            ChangeEntities =
            [
                new ChangeEntity<IChange>
                {
                    Change = commentChange,
                    CommitId = commitId,
                    EntityId = commentChange.EntityId,
                    Index = 0
                },
                new ChangeEntity<IChange>
                {
                    Change = new EditUserCommentChange(comment.Id, "edited", DateTimeOffset.UtcNow),
                    CommitId = commitId,
                    EntityId = comment.Id,
                    Index = 1
                }
            ]
        };

        var results = new SyncResults([commit], [], true);

        var unreadComments = SyncResultsProcessor.GetUnreadCommentsFromSyncResults(results, ownAuthorIds: ["current-user"]).ToArray();

        unreadComments.Should().ContainSingle()
            .Which.Should().Be((comment.Id, threadId));
    }

    [Fact]
    public void GetUnreadCommentsFromSyncResults_ExcludesCommentsAuthoredByCurrentUser()
    {
        var threadId = Guid.NewGuid();
        var mine = new CreateUserCommentChange(new UserComment
        {
            Id = Guid.NewGuid(),
            CommentThreadId = threadId,
            Text = "authored by me on another device",
            AuthorId = "current-user"
        });
        var theirs = new CreateUserCommentChange(new UserComment
        {
            Id = Guid.NewGuid(),
            CommentThreadId = threadId,
            Text = "authored by someone else",
            AuthorId = "other-user"
        });
        var commitId = Guid.NewGuid();
        var commit = new FakeCommit(commitId, new HybridDateTime(DateTimeOffset.UtcNow, 0))
        {
            ChangeEntities =
            [
                new ChangeEntity<IChange> { Change = mine, CommitId = commitId, EntityId = mine.EntityId, Index = 0 },
                new ChangeEntity<IChange> { Change = theirs, CommitId = commitId, EntityId = theirs.EntityId, Index = 1 }
            ]
        };

        var results = new SyncResults([commit], [], true);

        var unreadComments = SyncResultsProcessor.GetUnreadCommentsFromSyncResults(results, ownAuthorIds: ["current-user"]).ToArray();

        unreadComments.Should().ContainSingle("comments authored by other users are unread, the current user's own are not")
            .Which.Should().Be((theirs.EntityId, threadId));
    }

    [Fact]
    public void GetUnreadCommentsFromSyncResults_WithoutCurrentUser_IncludesCommentWithNullAuthor()
    {
        var threadId = Guid.NewGuid();
        var comment = new UserComment
        {
            Id = Guid.NewGuid(),
            CommentThreadId = threadId,
            Text = "synced comment with no author"
        };
        var change = new CreateUserCommentChange(comment);
        var commitId = Guid.NewGuid();
        var commit = new FakeCommit(commitId, new HybridDateTime(DateTimeOffset.UtcNow, 0))
        {
            ChangeEntities =
            [
                new ChangeEntity<IChange> { Change = change, CommitId = commitId, EntityId = change.EntityId, Index = 0 }
            ]
        };

        var results = new SyncResults([commit], [], true);

        var unreadComments = SyncResultsProcessor.GetUnreadCommentsFromSyncResults(results, ownAuthorIds: []).ToArray();

        unreadComments.Should().ContainSingle("with no current user, even an author-less synced comment is unread")
            .Which.Should().Be((comment.Id, threadId));
    }

    [Fact]
    public void GetDeletedCommentsFromSyncResults_ReturnsDeletedCommentsAndThreads()
    {
        var threadId = Guid.NewGuid();
        var commentId = Guid.NewGuid();
        var deletedThreadId = Guid.NewGuid();
        var commitId = Guid.NewGuid();
        var commit = new FakeCommit(commitId, new HybridDateTime(DateTimeOffset.UtcNow, 0))
        {
            ChangeEntities =
            [
                new ChangeEntity<IChange>
                {
                    Change = new DeleteChange<UserComment>(commentId),
                    CommitId = commitId,
                    EntityId = commentId,
                    Index = 0
                },
                new ChangeEntity<IChange>
                {
                    Change = new DeleteChange<CommentThread>(deletedThreadId),
                    CommitId = commitId,
                    EntityId = deletedThreadId,
                    Index = 1
                },
                new ChangeEntity<IChange>
                {
                    Change = new CreateUserCommentChange(new UserComment
                    {
                        Id = Guid.NewGuid(),
                        CommentThreadId = threadId,
                        Text = "still here"
                    }),
                    CommitId = commitId,
                    EntityId = Guid.NewGuid(),
                    Index = 2
                }
            ]
        };

        var results = new SyncResults([commit], [], true);

        var (deletedCommentIds, deletedThreadIds) = SyncResultsProcessor.GetDeletedCommentsFromSyncResults(results);

        deletedCommentIds.Should().ContainSingle().Which.Should().Be(commentId);
        deletedThreadIds.Should().ContainSingle().Which.Should().Be(deletedThreadId);
    }

    public static TheoryData<IChange, bool> CustomFieldChanges() => new()
    {
        { new CreateCustomFieldDefinitionChange(Guid.NewGuid(), "LexSense", "String", "Speaker", "Speaker", null, -1, null, null, true), true },
        { new EditCustomFieldDefinitionChange(Guid.NewGuid(), "Renamed", null, -1, null, null, true), true },
        { new DeleteChange<CustomFieldDefinition>(Guid.NewGuid()), true },
        { new SetCustomFieldTextChange<Sense>(Guid.NewGuid(), Guid.NewGuid(), "en", new RichString("text", "en")), false },
        { new DeleteChange<Entry>(Guid.NewGuid()), false },
    };

    [Theory]
    [MemberData(nameof(CustomFieldChanges))]
    public void SyncResultsHaveCustomFieldChanges_ForDefinitionsOnly(IChange change, bool expected)
    {
        SyncResultsProcessor.SyncResultsHaveCustomFieldChanges(ResultsWith(change)).Should().Be(expected);
    }

    [Fact]
    public void SyncResultsHaveCommentChanges_TrueForCreatedComment()
    {
        var change = new CreateUserCommentChange(new UserComment
        {
            Id = Guid.NewGuid(),
            CommentThreadId = Guid.NewGuid(),
            Text = "synced comment"
        });

        SyncResultsProcessor.SyncResultsHaveCommentChanges(ResultsWith(change)).Should().BeTrue();
    }

    [Fact]
    public void SyncResultsHaveCommentChanges_TrueForThreadStatusChange()
    {
        var change = new SetCommentThreadStatusChange(Guid.NewGuid(), ThreadStatus.Closed, DateTimeOffset.UtcNow);

        SyncResultsProcessor.SyncResultsHaveCommentChanges(ResultsWith(change)).Should().BeTrue();
    }

    [Fact]
    public void SyncResultsHaveCommentChanges_TrueForDeletedThread()
    {
        var change = new DeleteChange<CommentThread>(Guid.NewGuid());

        SyncResultsProcessor.SyncResultsHaveCommentChanges(ResultsWith(change)).Should().BeTrue();
    }

    [Fact]
    public void SyncResultsHaveCommentChanges_TrueForMerges()
    {
        SyncResultsProcessor.SyncResultsHaveCommentChanges(ResultsWith(new MergeChange<Entry>(Guid.NewGuid(), Guid.NewGuid()))).Should().BeTrue();
        SyncResultsProcessor.SyncResultsHaveCommentChanges(ResultsWith(new UndoMergeChange<Entry>(Guid.NewGuid()))).Should().BeTrue();
    }

    [Fact]
    public void SyncResultsHaveCommentChanges_FalseForNonCommentChanges()
    {
        // an entry deletion is not a comment change, so it must not trigger a comments-changed notification
        var change = new DeleteChange<Entry>(Guid.NewGuid());

        SyncResultsProcessor.SyncResultsHaveCommentChanges(ResultsWith(change)).Should().BeFalse();
    }

    [Fact]
    public void SyncResultsHaveCommentChanges_FalseWhenNothingSynced()
    {
        SyncResultsProcessor.SyncResultsHaveCommentChanges(new SyncResults([], [], true)).Should().BeFalse();
    }

    public static TheoryData<IChange> WritingSystemChanges => new()
    {
        new CreateWritingSystemChange(new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = "en-Zxxx-x-audio", Type = WritingSystemType.Vernacular, Name = "English", Abbreviation = "Eng", Font = "",
        }, Guid.NewGuid(), 1),
        new JsonPatchChange<WritingSystem>(Guid.NewGuid(), new JsonPatchDocument<WritingSystem>().Replace(ws => ws.Abbreviation, "En")),
        new LcmCrdt.Changes.SetOrderChange<WritingSystem>(Guid.NewGuid(), 2),
    };

    [Theory]
    [MemberData(nameof(WritingSystemChanges))]
    public void SyncResultsHaveWritingSystemChanges_TrueForWritingSystemChanges(IChange change)
    {
        SyncResultsProcessor.SyncResultsHaveWritingSystemChanges(ResultsWith(change)).Should().BeTrue();
    }

    [Fact]
    public void SyncResultsHaveWritingSystemChanges_FalseForOtherChanges()
    {
        SyncResultsProcessor.SyncResultsHaveWritingSystemChanges(ResultsWith(new DeleteChange<Entry>(Guid.NewGuid()))).Should().BeFalse();
    }

    private static SyncResults ResultsWith(IChange change)
    {
        var commitId = Guid.NewGuid();
        var commit = new FakeCommit(commitId, new HybridDateTime(DateTimeOffset.UtcNow, 0))
        {
            ChangeEntities =
            [
                new ChangeEntity<IChange> { Change = change, CommitId = commitId, EntityId = change.EntityId, Index = 0 }
            ]
        };
        return new SyncResults([commit], [], true);
    }

    private class FakeCommit : Commit
    {
        [SetsRequiredMembers]
        public FakeCommit(Guid id, HybridDateTime hybridDateTime) : base(id, hybridDateTime)
        {
            HybridDateTime = hybridDateTime;
        }
    }
}
