using FwLiteShared.Events;
using FwLiteShared.LocalSync;
using LcmCrdt.Data;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Core;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

public class LocalSyncHostTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.Parse("5a7c2e91-3d4b-4f60-8a1e-9c2b7d6f0e13");
    private readonly MiniLcmApiFixture _host = CreateFixture(ProjectId);
    private readonly MiniLcmApiFixture _joiner = CreateFixture(ProjectId, seedWs: false);

    public async Task InitializeAsync()
    {
        await _host.InitializeAsync();
        await _joiner.InitializeAsync();
        await MakeEditor(_host, "host-user");
        await MakeEditor(_joiner, "joiner-user");
        // the joiner starts as a copy of the host's project
        await _joiner.DataModel.SyncWith(HostWire());
    }

    public async Task DisposeAsync()
    {
        await _joiner.DisposeAsync();
        await _host.DisposeAsync();
    }

    private LocalSyncHost Host => _host.GetService<LocalSyncHost>();
    private HostOverTheWire HostWire() => new(Host, ProjectId, JsonOptions(_host));

    [Fact]
    public async Task AJoinerSyncingThroughTheHost_ExchangesEntriesBothWays()
    {
        var onHost = await _host.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        var onJoiner = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });

        await _joiner.DataModel.SyncWith(HostWire());

        (await _joiner.Api.GetEntry(onHost.Id)).Should().NotBeNull();
        (await _host.Api.GetEntry(onJoiner.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task CommitsFromAJoiner_DoNotLookUploadedToLexboxOnTheHost()
    {
        await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });
        // the joiner synced with Lexbox before joining, so its commits carry a Lexbox sync date
        await MarkAllCommitsSynced(_joiner);

        await _joiner.DataModel.SyncWith(HostWire());

        (await _host.GetService<SyncRepository>().GetLatestSyncedCommitDate()).Should().BeNull("the host has never synced with Lexbox");
    }

    [Fact]
    public async Task RequestsForAnotherProject_AreRejected()
    {
        var otherProject = Guid.Parse("b2e4f6a8-1c3d-4e5f-9a7b-0c1d2e3f4a5b");

        var act = () => Host.GetSyncState(otherProject);

        await act.Should().ThrowAsync<LocalSyncProjectNotFoundException>();
    }

    [Fact]
    public async Task EntriesArrivingAtTheHost_AreAnnouncedOnTheHost()
    {
        var hostProject = _host.GetService<CurrentProjectService>().Project;
        var announced = new List<Guid>();
        using var subscription = _host.GetService<ProjectEventBus>().OnEntriesChanged(hostProject)
            .Subscribe(e => announced.AddRange(e.ChangedEntryIds));
        var onJoiner = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "banana" } });

        await _joiner.DataModel.SyncWith(HostWire());

        announced.Should().Contain(onJoiner.Id);
    }

    /// <summary>No other event tells an open reversal index, or the menu when the first entries come</summary>
    [Fact]
    public async Task ReversalEntriesArrivingAtTheHost_AreAnnouncedOnTheHost()
    {
        var hostProject = _host.GetService<CurrentProjectService>().Project;
        var announced = 0;
        using var subscription = _host.GetService<ProjectEventBus>().OnEntriesChanged(hostProject).Subscribe(_ => announced++);
        var id = Guid.NewGuid();
        await _joiner.Api.CreateReversalEntries([new() { Id = id, WritingSystem = "en", Form = { { "en", "fruit" } } }]);

        await _joiner.DataModel.SyncWith(HostWire());
        announced.Should().Be(1);

        await _joiner.Api.DeleteReversalEntries([id]);
        await _joiner.DataModel.SyncWith(HostWire());
        announced.Should().Be(2);
    }

    [Fact]
    public async Task AVariantOfASenseAddedOnTheJoiner_AnnouncesBothEntriesOnTheHost()
    {
        var main = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "main" }, Senses = [new Sense { Id = Guid.NewGuid() }] });
        var variant = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "variant" } });
        await _joiner.DataModel.SyncWith(HostWire());
        await _joiner.Api.CreateVariant(Variant.FromEntries(variant, main, main.Senses[0].Id));

        var announced = new List<Guid>();
        using var subscription = _host.GetService<ProjectEventBus>().OnEntriesChanged(_host.GetService<CurrentProjectService>().Project)
            .Subscribe(e => announced.AddRange(e.ChangedEntryIds));
        await _joiner.DataModel.SyncWith(HostWire());

        announced.Should().Contain([main.Id, variant.Id]);
    }

    [Fact]
    public async Task ASenseMovedOnTheJoiner_AnnouncesItsComplexFormsAndVariantsOnTheHost()
    {
        var from = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "from" }, Senses = [new Sense { Id = Guid.NewGuid() }] });
        var to = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "to" } });
        var variant = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "variant" } });
        var complexForm = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex form" } });
        await _joiner.Api.CreateVariant(Variant.FromEntries(variant, from, from.Senses[0].Id));
        await _joiner.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, from, from.Senses[0].Id));
        await _joiner.DataModel.SyncWith(HostWire());
        await _joiner.Api.MoveSense(to.Id, from.Senses[0].Id, new MiniLcm.SyncHelpers.BetweenPosition(null, null), MoveKind.Reparent);

        var announced = new List<Guid>();
        using var subscription = _host.GetService<ProjectEventBus>().OnEntriesChanged(_host.GetService<CurrentProjectService>().Project)
            .Subscribe(e => announced.AddRange(e.ChangedEntryIds));
        await _joiner.DataModel.SyncWith(HostWire());

        announced.Should().Contain([from.Id, to.Id, variant.Id, complexForm.Id]);
    }

    [Fact]
    public async Task ASenseMovedOnTheJoiner_AnnouncesBothEntriesOnTheHost()
    {
        var senseId = Guid.NewGuid();
        var from = await _joiner.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "from" },
            Senses = [new Sense { Id = senseId, Gloss = { ["en"] = "moved" } }]
        });
        var to = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "to" } });
        await _joiner.DataModel.SyncWith(HostWire());
        await _joiner.Api.MoveSense(to.Id, senseId, new MiniLcm.SyncHelpers.BetweenPosition(null, null), MoveKind.Reparent);

        var hostProject = _host.GetService<CurrentProjectService>().Project;
        var announced = new List<Guid>();
        using var subscription = _host.GetService<ProjectEventBus>().OnEntriesChanged(hostProject)
            .Subscribe(e => announced.AddRange(e.ChangedEntryIds));
        await _joiner.DataModel.SyncWith(HostWire());

        announced.Should().Contain([from.Id, to.Id]);
    }

    [Fact]
    public async Task AnExampleMovedOnTheJoiner_AnnouncesBothEntriesOnTheHost()
    {
        var exampleId = Guid.NewGuid();
        var fromSenseId = Guid.NewGuid();
        var toSenseId = Guid.NewGuid();
        var from = await _joiner.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "from" },
            Senses = [new Sense { Id = fromSenseId, ExampleSentences = [new ExampleSentence { Id = exampleId }] }]
        });
        var to = await _joiner.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "to" },
            Senses = [new Sense { Id = toSenseId }]
        });
        await _joiner.DataModel.SyncWith(HostWire());
        await _joiner.Api.MoveExampleSentence(to.Id, toSenseId, exampleId, new MiniLcm.SyncHelpers.BetweenPosition(null, null), MoveKind.Reparent);

        var hostProject = _host.GetService<CurrentProjectService>().Project;
        var announced = new List<Guid>();
        using var subscription = _host.GetService<ProjectEventBus>().OnEntriesChanged(hostProject)
            .Subscribe(e => announced.AddRange(e.ChangedEntryIds));
        await _joiner.DataModel.SyncWith(HostWire());

        announced.Should().Contain([from.Id, to.Id]);
    }

    [Fact]
    public async Task ResentCommits_DoNotMarkTheHostsReadCommentsUnreadAgain()
    {
        var entry = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { { "en", "commented" } } });
        await _joiner.Api.CreateCommentThread(
            new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Entry, SubjectId = entry.Id },
            new UserComment { Id = Guid.NewGuid(), Text = "from the joiner" });
        await _joiner.DataModel.SyncWith(HostWire());
        (await _host.Api.GetUnreadComments().ToArrayAsync()).Should().ContainSingle("the comment came from someone else");
        await _host.Api.MarkAllCommentsRead();

        // e.g. a retry after a timeout: the joiner sends commits the host already applied
        var everything = await _joiner.DataModel.GetChanges(new SyncState(new Dictionary<Guid, long>()));
        await Host.AddRange(ProjectId, JsonRoundTrip(everything.MissingFromClient, JsonOptions(_host)));

        (await _host.Api.GetUnreadComments().ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task WhenTheHostStopsRightAfterStoring_TheJoinersCommentsAreStillUnread()
    {
        var entry = await _joiner.Api.CreateEntry(new Entry { LexemeForm = { { "en", "commented" } } });
        await _joiner.Api.CreateCommentThread(
            new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Entry, SubjectId = entry.Id },
            new UserComment { Id = Guid.NewGuid(), Text = "from the joiner" });
        // Nothing is written about comments once they are stored, as if the app was gone by then
        await _host.DbContext.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER Stopped BEFORE INSERT ON UnreadComments WHEN EXISTS (SELECT 1 FROM UserComment WHERE Id = NEW.CommentId)
            BEGIN SELECT RAISE(ABORT, 'The app was stopped'); END
            """);

        await Record.ExceptionAsync(() => _joiner.DataModel.SyncWith(HostWire()));
        await _host.DbContext.Database.ExecuteSqlRawAsync("DROP TRIGGER Stopped");
        await _joiner.DataModel.SyncWith(HostWire());

        (await _host.Api.GetUnreadComments().ToArrayAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task AWordRestoredOnTheHost_GetsBackWhatAJoinerAddedMeanwhile()
    {
        var word = await _host.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await _joiner.DataModel.SyncWith(HostWire());
        await _host.Api.DeleteEntry(word.Id);
        await _joiner.Api.CreateSense(word.Id, new Sense { Gloss = { ["en"] = "fruit" } });
        await _host.GetService<EntryRestoreService>().RestoreEntry(word.Id);

        await _joiner.DataModel.SyncWith(HostWire());

        (await _host.Api.GetEntry(word.Id))!.Senses.Should().ContainSingle();
        await _joiner.DataModel.SyncWith(HostWire());
        (await _joiner.Api.GetEntry(word.Id))!.Senses.Should().ContainSingle();
    }
}
