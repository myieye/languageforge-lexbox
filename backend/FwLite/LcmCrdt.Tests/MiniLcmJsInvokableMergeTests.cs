using FwLiteShared;
using FwLiteShared.Events;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using LcmCrdt.Data;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using MiniLcm.Tests;

namespace LcmCrdt.Tests;

public class MiniLcmJsInvokableMergeTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly GlobalEventBus _globalBus = new(NullLogger<GlobalEventBus>.Instance);

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Editor);
    }

    public async Task DisposeAsync()
    {
        _globalBus.Dispose();
        await _fixture.DisposeAsync();
    }

    private MiniLcmJsInvokable Create(bool offerMerging = true, IMiniLcmApi? api = null, IProjectIdentifier? project = null) => new(
        api ?? _fixture.Api,
        Mock.Of<IBackgroundSyncService>(),
        project ?? _fixture.GetService<CurrentProjectService>().Project,
        NullLogger<MiniLcmJsInvokable>.Instance,
        new MiniLcmApiNotifyWrapperFactory(new ProjectEventBus(_globalBus, NullLogger<ProjectEventBus>.Instance)),
        TestMiniLcmWrappers.CreateUserFacingWrappers(),
        new ProjectSaveQueue(NullLogger<ProjectSaveQueue>.Instance),
        _fixture.GetService<CurrentAuthorService>(),
        Options.Create(new FwLiteConfig { OfferMergingInCrdtProjects = offerMerging }));

    private record FwDataProject(string Name, ProjectDataFormat DataFormat) : IProjectIdentifier;

    [Theory]
    [InlineData(true, UserProjectRole.Editor, true)]
    [InlineData(true, UserProjectRole.Observer, false)]
    [InlineData(false, UserProjectRole.Editor, false)]
    public async Task CrdtProjects_OfferMergingOnlyWhenSwitchedOnAndWritable(bool switchedOn, UserProjectRole role, bool offered)
    {
        await _fixture.GetService<CurrentProjectService>().UpdateUserRole(role);

        var features = Create(switchedOn).SupportedFeatures();

        features.MergeEntries.Should().Be(offered);
        features.UndoMergeEntries.Should().Be(offered);
    }

    [Fact]
    public void FieldWorksProjects_OfferMergingWithoutUndo()
    {
        var features = Create(offerMerging: false, Mock.Of<IMiniLcmApi>(), new FwDataProject("sena-3", ProjectDataFormat.FwData)).SupportedFeatures();

        features.MergeEntries.Should().BeTrue();
        features.UndoMergeEntries.Should().BeFalse();
    }

    [Fact]
    public void OnlyFieldWorksProjects_OfferAllomorphs()
    {
        Create().SupportedFeatures().Allomorphs.Should().BeFalse();
        Create(api: Mock.Of<IMiniLcmApi>(), project: new FwDataProject("sena-3", ProjectDataFormat.FwData)).SupportedFeatures().Allomorphs.Should().BeTrue();
    }

    /// <summary>Like every save, so that quitting or closing the project waits for it too</summary>
    [Fact]
    public async Task AnAllomorph_IsSavedAfterTheSavesBeforeIt()
    {
        var firstSave = new TaskCompletionSource();
        var api = new Mock<IMiniLcmApi>();
        api.Setup(a => a.DeleteEntry(It.IsAny<Guid>(), null)).Returns(firstSave.Task);
        var js = Create(api: api.Object, project: new FwDataProject("sena-3", ProjectDataFormat.FwData));
        var before = js.DeleteEntry(Guid.NewGuid());

        var allomorph = js.AddAllomorph(Guid.NewGuid(), Guid.NewGuid(), new() { ["en"] = "form" }, MorphTypeKind.Stem);
        var allSaved = js.WaitForSentSaves();

        await Task.Delay(200);
        allomorph.IsCompleted.Should().BeFalse();
        allSaved.IsCompleted.Should().BeFalse();
        firstSave.SetResult();
        await Task.WhenAll(before, allomorph, allSaved).WaitAsync(TimeSpan.FromSeconds(10));
        api.Verify(a => a.AddAllomorph(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<MultiString>(), MorphTypeKind.Stem), Times.Once);
    }

    [Fact]
    public async Task MergesWithoutTheSwitch_KnowsWhereTheEntryWent_AndUndoes()
    {
        var js = Create(offerMerging: false);
        var source = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" }, Senses = [new Sense { Gloss = { ["en"] = "fruit" } }] });
        var target = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" }, Senses = [new Sense { Gloss = { ["en"] = "Fruit" } }] });
        (await js.GetMergedInto(source.Id)).Should().BeNull();

        var merged = await js.MergeEntries(source, target, target, new() { [source.Senses[0].Id] = target.Senses[0].Id });

        merged.Senses.Should().ContainSingle();
        (await js.GetEntry(source.Id)).Should().BeNull();
        (await js.GetMergedInto(source.Id)).Should().Be(target.Id);
        // Where the user looks for the undo
        (await _fixture.GetService<HistoryService>().GetHistory(target.Id)).Select(h => h.ChangeName).Should().Contain("Merge entry");

        await js.UndoMergeEntries(source.Id);

        (await js.GetMergedInto(source.Id)).Should().BeNull();
        (await js.GetEntry(source.Id))!.Senses.Should().ContainSingle();
    }

    /// <summary>The page shows them, so what isn't in the result was left out on purpose</summary>
    [Fact]
    public async Task CustomTexts_AreTakenAsChosen()
    {
        var api = new Mock<IMiniLcmApi>();
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "apple" } };
        api.Setup(a => a.GetEntry(It.IsAny<Guid>())).ReturnsAsync((Guid id) => entry with { Id = id });
        api.Setup(a => a.MergeEntries(It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<IReadOnlyDictionary<Guid, Guid>>(), It.IsAny<bool>())).ReturnsAsync(entry);

        await Create(api: api.Object).MergeEntries(entry with { Id = Guid.NewGuid() }, entry, entry, []);

        api.Verify(a => a.MergeEntries(It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<IReadOnlyDictionary<Guid, Guid>>(), true));
    }

    /// <summary>FieldWorks can only have what left this device</summary>
    [Fact]
    public async Task KnowsWhetherTheMergeWasSynced()
    {
        var js = Create();
        var source = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        var target = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await UpdateSyncDate();
        (await js.IsMergeSynced(source.Id)).Should().BeFalse("it isn't merged");
        await js.MergeEntries(source, target, target, []);
        (await js.IsMergeSynced(source.Id)).Should().BeFalse();

        await UpdateSyncDate();

        (await js.IsMergeSynced(source.Id)).Should().BeTrue();
        await js.UndoMergeEntries(source.Id);
        await js.MergeEntries(source, target, target, []);
        (await js.IsMergeSynced(source.Id)).Should().BeFalse("this is another merge");

        async Task UpdateSyncDate()
        {
            var repository = _fixture.GetService<SyncRepository>();
            await repository.UpdateSyncDate(DateTimeOffset.UtcNow, (await repository.GetUnsyncedCommits()).Select(c => c.Id));
        }
    }

    /// <summary>So that the history offers to undo only the last one</summary>
    [Fact]
    public async Task KnowsWhichOfTwoMergesIsTheLastOne()
    {
        var js = Create();
        var source = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        var target = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        (await js.GetMergeCommit(source.Id)).Should().BeNull();

        await js.MergeEntries(source, target, target, []);
        var first = await js.GetMergeCommit(source.Id);
        await js.UndoMergeEntries(source.Id);
        (await js.GetMergeCommit(source.Id)).Should().BeNull();
        await js.MergeEntries(source, target, target, []);

        var merges = (await _fixture.GetService<HistoryService>().GetHistory(target.Id)).Where(h => h.ChangeName == "Merge entry").Select(h => h.CommitId).ToArray();
        merges.Should().HaveCount(2).And.Contain(first!.Value);
        (await js.GetMergeCommit(source.Id)).Should().Be(merges.Single(id => id != first));
    }

    [Fact]
    public async Task ADeletedEntry_WasNotMergedIntoAnything()
    {
        var entry = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "apple" } });
        await _fixture.Api.DeleteEntry(entry.Id);

        (await Create().GetMergedInto(entry.Id)).Should().BeNull();
    }
}
