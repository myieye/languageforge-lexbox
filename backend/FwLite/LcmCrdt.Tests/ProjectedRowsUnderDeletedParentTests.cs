using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Tests.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Tests;

/// <summary>
/// Harmony writes one batch of projected rows as deletes first, then upserts, so a row that moves off a parent
/// deleted in the same batch still points at it when the parent goes. The database must not cascade that delete:
/// only the moved row is written back, not the rows below it.
/// </summary>
public class ProjectedRowsUnderDeletedParentTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly Guid _firstEntryId = Guid.NewGuid();
    private readonly Guid _secondEntryId = Guid.NewGuid();
    private readonly Guid _thirdEntryId = Guid.NewGuid();
    private readonly Guid _complexFormId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private readonly Guid _otherSenseId = Guid.NewGuid();
    private readonly Guid _exampleId = Guid.NewGuid();
    private readonly Guid _componentId = Guid.NewGuid();
    private DateTimeOffset _created;

    private LcmCrdtDbContext Db => _fixture.DbContext;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.Api.CreateEntry(new Entry
        {
            Id = _firstEntryId,
            LexemeForm = { { "en", "first" } },
            Senses =
            [
                new Sense
                {
                    Id = _senseId,
                    Gloss = { { "en", "sense" } },
                    ExampleSentences = [new ExampleSentence { Id = _exampleId, Sentence = { { "en", new RichString("example") } } }]
                }
            ]
        });
        await _fixture.Api.CreateEntry(new Entry { Id = _secondEntryId, LexemeForm = { { "en", "second" } } });
        await _fixture.Api.CreateEntry(new Entry
        {
            Id = _thirdEntryId,
            LexemeForm = { { "en", "third" } },
            Senses = [new Sense { Id = _otherSenseId, Gloss = { { "en", "other sense" } } }]
        });
        await _fixture.Api.CreateEntry(new Entry { Id = _complexFormId, LexemeForm = { { "en", "complex form" } } });
        await _fixture.DataModel.AddChange(Guid.NewGuid(),
            new AddEntryComponentChange(_componentId, 1, _complexFormId, _firstEntryId, _senseId), new CommitMetadata());
        _created = await ((ICrdtDbContext)Db).Commits.MaxAsync(c => c.HybridDateTime.DateTime);

        (await Db.ExampleSentences.SingleAsync(e => e.Id == _exampleId)).SenseId.Should().Be(_senseId);
        (await Db.ComplexFormComponents.SingleAsync(c => c.Id == _componentId)).ComponentSenseId.Should().Be(_senseId);
    }

    public async Task DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task SenseMovedOffAnEntryDeletedInTheSameSync_KeepsItsExampleSentence()
    {
        await Sync(
            CommitAt(1, new MoveSenseToEntryChange(_senseId, _secondEntryId, 1)),
            CommitAt(2, new DeleteChange<Entry>(_firstEntryId)));

        await AssertSenseIsOn(_secondEntryId);
        await AssertProjectedTablesMatchTheHistory();
    }

    /// <summary>The commits sort before one that is already applied, so Harmony rolls back and replays.</summary>
    [Fact]
    public async Task SenseMovedOffAnEntryDeletedByLateCommits_KeepsItsExampleSentence()
    {
        await Sync(CommitAt(3, new SetPartOfSpeechChange(_senseId, null)));

        await Sync(
            CommitAt(1, new MoveSenseToEntryChange(_senseId, _secondEntryId, 1)),
            CommitAt(2, new DeleteChange<Entry>(_firstEntryId)));

        await AssertSenseIsOn(_secondEntryId);
        await AssertProjectedTablesMatchTheHistory();
    }

    [Fact]
    public async Task SenseMovedOffAnEntryDeletedInTheSameSync_KeepsComponentsThatUseIt()
    {
        // the component names the sense's first entry, so only the sense links it to the deleted one
        await Sync(CommitAt(1, new MoveSenseToEntryChange(_senseId, _secondEntryId, 1)));

        await Sync(
            CommitAt(2, new MoveSenseToEntryChange(_senseId, _thirdEntryId, 1)),
            CommitAt(3, new DeleteChange<Entry>(_secondEntryId)));

        await AssertSenseIsOn(_thirdEntryId);
        (await Db.ComplexFormComponents.AnyAsync(c => c.Id == _componentId)).Should().BeTrue();
        await AssertProjectedTablesMatchTheHistory();
    }

    [Fact]
    public async Task ExampleSentenceMovedOffASenseDeletedInTheSameSync_IsKept()
    {
        await Sync(
            CommitAt(1, new MoveExampleSentenceToSenseChange(_exampleId, _otherSenseId, 1)),
            CommitAt(2, new DeleteChange<Sense>(_senseId)));

        (await Db.ExampleSentences.SingleAsync(e => e.Id == _exampleId)).SenseId.Should().Be(_otherSenseId);
        await AssertProjectedTablesMatchTheHistory();
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public async Task SenseMovedOntoAnEntryDeletedInTheSameSync_IsDeleted(int moveHour, int deleteHour)
    {
        await Sync(
            CommitAt(moveHour, new MoveSenseToEntryChange(_senseId, _secondEntryId, 1)),
            CommitAt(deleteHour, new DeleteChange<Entry>(_secondEntryId)));

        (await Db.Senses.AnyAsync(s => s.Id == _senseId)).Should().BeFalse();
        (await Db.ExampleSentences.AnyAsync(e => e.Id == _exampleId)).Should().BeFalse();
        (await Db.ComplexFormComponents.AnyAsync(c => c.Id == _componentId)).Should().BeFalse();
        await AssertProjectedTablesMatchTheHistory();
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public async Task ExampleSentenceMovedOntoASenseDeletedInTheSameSync_IsDeleted(int moveHour, int deleteHour)
    {
        await Sync(
            CommitAt(moveHour, new MoveExampleSentenceToSenseChange(_exampleId, _otherSenseId, 1)),
            CommitAt(deleteHour, new DeleteChange<Sense>(_otherSenseId)));

        (await Db.ExampleSentences.AnyAsync(e => e.Id == _exampleId)).Should().BeFalse();
        await AssertProjectedTablesMatchTheHistory();
    }

    // Without the cascade, a dependent Harmony leaves behind fails the commit.
    [Fact]
    public async Task DeletingAnEntry_DeletesItsSensesExampleSentencesAndComponents()
    {
        await _fixture.DataModel.AddChange(Guid.NewGuid(),
            new AddEntryComponentChange(Guid.NewGuid(), 1, _firstEntryId, _secondEntryId), new CommitMetadata());

        await _fixture.Api.DeleteEntry(_firstEntryId);

        (await Db.Senses.AnyAsync(s => s.Id == _senseId)).Should().BeFalse();
        (await Db.ExampleSentences.AnyAsync()).Should().BeFalse();
        (await Db.ComplexFormComponents.AnyAsync()).Should().BeFalse();
        await AssertProjectedTablesMatchTheHistory();
    }

    [Fact]
    public async Task DeletingASense_DeletesItsExampleSentencesAndComponentsThatUseIt()
    {
        await _fixture.Api.DeleteSense(_firstEntryId, _senseId);

        (await Db.ExampleSentences.AnyAsync()).Should().BeFalse();
        (await Db.ComplexFormComponents.AnyAsync()).Should().BeFalse();
        await AssertProjectedTablesMatchTheHistory();
    }

    [Fact]
    public async Task DeletingAnEntry_DeletesVariantLinksOnBothSides()
    {
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new AddVariantChange(Guid.NewGuid(), _firstEntryId, _secondEntryId));
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new AddVariantChange(Guid.NewGuid(), _thirdEntryId, _firstEntryId));
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new AddVariantChange(Guid.NewGuid(), _thirdEntryId, _firstEntryId, _senseId));
        (await Db.Variants.CountAsync()).Should().Be(3);

        await _fixture.Api.DeleteEntry(_firstEntryId);

        (await Db.Variants.AnyAsync()).Should().BeFalse();
        await AssertProjectedTablesMatchTheHistory();
    }

    [Fact]
    public async Task SenseMovedOffAnEntryDeletedInTheSameSync_KeepsAVariantLinkedAfterTheMove()
    {
        var variantId = Guid.NewGuid();
        await Sync(
            CommitAt(1, new MoveSenseToEntryChange(_senseId, _secondEntryId, 1)),
            CommitAt(2, new AddVariantChange(variantId, _thirdEntryId, _firstEntryId, _senseId)),
            CommitAt(3, new DeleteChange<Entry>(_firstEntryId)));

        (await Db.Variants.SingleAsync(v => v.Id == variantId)).MainEntryId.Should().Be(_secondEntryId);
        await AssertProjectedTablesMatchTheHistory();
    }

    /// <summary>The late commits put each link on the entry the other one was on</summary>
    [Fact]
    public async Task TwoLinksCanSwapTheirEntriesInOneSync()
    {
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await Sync(
            CommitAt(1, new AddVariantChange(first, _thirdEntryId, _firstEntryId, _senseId)),
            CommitAt(5, new MoveSenseToEntryChange(_senseId, _secondEntryId, 1)),
            CommitAt(7, new AddVariantChange(second, _thirdEntryId, _firstEntryId, _senseId)));
        (await Db.Variants.SingleAsync(v => v.Id == first)).MainEntryId.Should().Be(_firstEntryId);
        (await Db.Variants.SingleAsync(v => v.Id == second)).MainEntryId.Should().Be(_secondEntryId);

        await Sync(
            CommitAt(2, new MoveSenseToEntryChange(_senseId, _secondEntryId, 1)),
            CommitAt(3, new MoveVariantWithSenseChange(first)),
            CommitAt(6, new MoveSenseToEntryChange(_senseId, _firstEntryId, 1)));

        (await Db.Variants.AsNoTracking().SingleAsync(v => v.Id == first)).MainEntryId.Should().Be(_secondEntryId);
        (await Db.Variants.AsNoTracking().SingleAsync(v => v.Id == second)).MainEntryId.Should().Be(_firstEntryId);
        await AssertProjectedTablesMatchTheHistory();
    }

    [Fact]
    public async Task DeletingAndAddingTheSameLinkInOneSync_KeepsTheNewOne()
    {
        var (oldId, newId) = (Guid.NewGuid(), Guid.NewGuid());
        await Sync(CommitAt(1, new AddVariantChange(oldId, _thirdEntryId, _firstEntryId)));

        await Sync(
            CommitAt(2, new DeleteChange<Variant>(oldId)),
            CommitAt(3, new AddVariantChange(newId, _thirdEntryId, _firstEntryId)));

        (await Db.Variants.SingleAsync()).Id.Should().Be(newId);
        await AssertProjectedTablesMatchTheHistory();
    }

    [Fact]
    public async Task DeletingACommentThread_DeletesItsComments()
    {
        var thread = new CommentThread { Id = Guid.NewGuid(), SubjectId = _firstEntryId, SubjectType = SubjectType.Entry };
        await _fixture.DataModel.AddChanges(Guid.NewGuid(),
        [
            new CreateCommentThreadChange(thread),
            new CreateUserCommentChange(new UserComment { Id = Guid.NewGuid(), CommentThreadId = thread.Id, Text = "one" }),
            new CreateUserCommentChange(new UserComment { Id = Guid.NewGuid(), CommentThreadId = thread.Id, Text = "two" })
        ], new CommitMetadata());
        (await Db.UserComments.CountAsync()).Should().Be(2);

        await _fixture.Api.DeleteCommentThread(thread.Id);

        (await Db.UserComments.AnyAsync()).Should().BeFalse();
        await AssertProjectedTablesMatchTheHistory();
    }

    private async Task AssertSenseIsOn(Guid entryId)
    {
        (await Db.Senses.SingleAsync(s => s.Id == _senseId)).EntryId.Should().Be(entryId);
        (await Db.ExampleSentences.AnyAsync(e => e.Id == _exampleId)).Should().BeTrue();
    }

    private async Task AssertProjectedTablesMatchTheHistory()
    {
        var projected = await _fixture.Api.TakeProjectSnapshot();
        await _fixture.DataModel.RegenerateSnapshots();
        projected.Should().BeEquivalentTo(await _fixture.Api.TakeProjectSnapshot());
    }

    private Task Sync(params Commit[] commits) => ((ISyncable)_fixture.DataModel).AddRangeFromSync(commits);

    private Commit CommitAt(int hoursLater, IChange change) => SyncedCommit.Create(_created.AddHours(hoursLater), change);
}
