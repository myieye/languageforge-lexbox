using FluentAssertions.Execution;
using FwLiteShared.Events;
using FwLiteShared.Sync;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

public class EntryOwnershipTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _remote = MiniLcmApiFixture.Create();
    private readonly MiniLcmApiFixture _local = MiniLcmApiFixture.Create(seedWs: false, configureServices: services =>
    {
        services.AddSingleton<GlobalEventBus>();
        services.AddSingleton<ProjectEventBus>();
        services.AddScoped<SyncResultsProcessor>();
    });

    private readonly Guid _entry1 = Guid.NewGuid();
    private readonly Guid _entry2 = Guid.NewGuid();
    private readonly Guid _sense1 = Guid.NewGuid();
    private readonly Guid _sense2 = Guid.NewGuid();
    private readonly Guid _example1 = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _remote.InitializeAsync("remote");
        await _local.InitializeAsync("local");
    }

    public async Task DisposeAsync()
    {
        await _local.DisposeAsync();
        await _remote.DisposeAsync();
    }

    [Fact]
    public void EveryObjectType_HasAnAnswer()
    {
        var types = _local.DbContext.Model.GetEntityTypes().Where(t => t.ClrType.IsAssignableTo(typeof(IObjectWithId))).ToArray();
        types.Select(t => t.ClrType).Should().Contain([typeof(Entry), typeof(Sense), typeof(ComplexFormComponent), typeof(Plugin)]);

        using var _ = new AssertionScope();
        foreach (var type in types)
        {
            var getOwners = FluentActions.Invoking(() => OwnersOfEmpty(type.ClrType));
            getOwners.Should().NotThrow($"{nameof(EntryOwnership)} must say which entries a {type.ClrType.Name} belongs to, or that it isn't part of one");
        }
    }

    [Fact]
    public void ObjectsBelowAnObjectOfAnEntry_AreNotAnsweredWithNoEntry()
    {
        var types = _local.DbContext.Model.GetEntityTypes().Where(t => t.ClrType.IsAssignableTo(typeof(IObjectWithId))).ToArray();
        // a comment thread names its subject without a foreign key, and without a subject it has no owner
        var partOfEntry = types.Where(t => t.ClrType == typeof(CommentThread) || OwnersOfEmpty(t.ClrType).Length > 0).ToHashSet();

        using var _ = new AssertionScope();
        foreach (var type in types.Except(partOfEntry))
        {
            type.GetForeignKeys().Select(k => k.PrincipalEntityType).Should().NotContain(p => partOfEntry.Contains(p),
                $"{type.ClrType.Name} refers to an object of an entry, so {nameof(EntryOwnership)} can't say that it isn't part of one");
        }
    }

    [Fact]
    public void EveryCommentSubjectType_HasAnOwner()
    {
        foreach (var subjectType in Enum.GetValues<SubjectType>().Except([SubjectType.Unknown]))
        {
            var subjectId = Guid.NewGuid();
            EntryOwnership.GetOwners(new CommentThread { SubjectType = subjectType, SubjectId = subjectId })
                .Should().ContainSingle($"a {subjectType} is part of an entry")
                .Which.Should().Match<(Type Type, Guid Id)>(owner => owner.Type.Name == subjectType.ToString() && owner.Id == subjectId);
        }
    }

    private static (Type Type, Guid Id)[] OwnersOfEmpty(Type type) =>
        EntryOwnership.GetOwners((IObjectWithId)Activator.CreateInstance(type)!);

    [Fact]
    public async Task ASyncedChange_AnnouncesTheEntriesItsObjectBelongsTo()
    {
        await AddOnRemote(Entry(_entry1), Entry(_entry2), Sense(_sense1, _entry1), Sense(_sense2, _entry2), Example(_example1, _sense1));
        (await SyncAndGetAnnounced()).Should().BeEquivalentTo([_entry1, _entry2]);

        await AddOnRemote(new LcmCrdt.Changes.SetOrderChange<Sense>(_sense1, 5));
        (await SyncAndGetAnnounced()).Should().BeEquivalentTo([_entry1]);

        await AddOnRemote(new LcmCrdt.Changes.SetOrderChange<ExampleSentence>(_example1, 5));
        (await SyncAndGetAnnounced()).Should().BeEquivalentTo([_entry1]);

        var link = ComplexFormComponent.FromEntries(new Entry { Id = _entry1 }, new Entry { Id = _entry2 });
        await AddOnRemote(new AddEntryComponentChange(link));
        (await SyncAndGetAnnounced()).Should().BeEquivalentTo([_entry1, _entry2], "a link shows on both entries");

        await AddOnRemote(new DeleteChange<ComplexFormComponent>(link.Id));
        (await SyncAndGetAnnounced()).Should().BeEquivalentTo([_entry1, _entry2]);

        await AddOnRemote(new DeleteChange<Sense>(_sense1));
        (await SyncAndGetAnnounced()).Should().BeEquivalentTo([_entry1]);
    }

    [Fact]
    public async Task ASyncedMove_AnnouncesTheOldAndTheNewEntry()
    {
        await AddOnRemote(Entry(_entry1), Entry(_entry2), Sense(_sense1, _entry1), Sense(_sense2, _entry2), Example(_example1, _sense1));
        await SyncAndGetAnnounced();

        await AddOnRemote(new MoveExampleSentenceToSenseChange(_example1, _sense2, 1));
        (await SyncAndGetAnnounced()).Should().BeEquivalentTo([_entry1, _entry2]);

        await AddOnRemote(new MoveSenseToEntryChange(_sense1, _entry2, 1));
        (await SyncAndGetAnnounced()).Should().BeEquivalentTo([_entry1, _entry2]);
    }

    [Fact]
    public async Task ASyncedComment_DoesNotAnnounceItsEntry()
    {
        await AddOnRemote(Entry(_entry1), Sense(_sense1, _entry1));
        await SyncAndGetAnnounced();

        var thread = new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Sense, SubjectId = _sense1 };
        var comment = new UserComment { Id = Guid.NewGuid(), CommentThreadId = thread.Id, Text = "really?" };
        await AddOnRemote(new CreateCommentThreadChange(thread), new CreateUserCommentChange(comment));

        (await SyncAndGetAnnounced()).Should().BeEmpty("comments have their own notification");
        (await _local.DataModel.GetEntryIds(comment).ToArrayAsync()).Should().Equal(_entry1);
    }

    private static CreateEntryChange Entry(Guid id) => new(new Entry { Id = id, LexemeForm = { ["en"] = "word" } });
    private static CreateSenseChange Sense(Guid id, Guid entryId) => new(new Sense { Id = id, Order = 1 }, entryId);
    private static CreateExampleSentenceChange Example(Guid id, Guid senseId) => new(new ExampleSentence { Id = id, Order = 1 }, senseId);

    private async Task AddOnRemote(params IChange[] changes) =>
        await _remote.DataModel.AddChanges(Guid.NewGuid(), changes, new CommitMetadata());

    private async Task<Guid[]> SyncAndGetAnnounced()
    {
        var announced = new List<Guid>();
        using var _ = _local.GetService<ProjectEventBus>().OnEntriesChanged(_local.GetService<CurrentProjectService>().Project)
            .Subscribe(e => announced.AddRange(e.ChangedEntryIds));
        await _local.GetService<SyncResultsProcessor>().SendNotifications(await _local.DataModel.SyncWith(_remote.DataModel));
        return [.. announced];
    }
}
