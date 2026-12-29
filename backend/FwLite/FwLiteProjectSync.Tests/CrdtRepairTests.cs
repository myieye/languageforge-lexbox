using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LexCore.Sync;
using LinqToDB;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;

namespace FwLiteProjectSync.Tests;

#pragma warning disable CS0618 // Type or member is obsolete
[Trait("Category", "Integration")]
public class CrdtRepairTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly SyncFixture _fixture = fixture;
    private CrdtMiniLcmApi CrdtApi => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwDataApi => _fixture.FwDataApi;
    private CrdtFwdataProjectSyncService SyncService => _fixture.SyncService;
    private ProjectSnapshotService SnapshotService => _fixture.Services.GetRequiredService<ProjectSnapshotService>();
    // the placeholder for data from before translations had ids, and the empty id older versions stored for new examples
    public static TheoryData<Guid> MissingTranslationIds => [Translation.MissingTranslationId, Guid.Empty];

    private static Entry TestEntry()
    {
        return new()
        {
            Senses =
        [
            new()
            {
                ExampleSentences =
                [
                    new()
                    {
                        Translations =
                        [
                            new()
                            {
                                Text = { { "en", new RichString("translation") } }
                            }
                        ]
                    }
                ]
            }
        ]
        };
    }

    public async Task InitializeAsync()
    {
        await SyncService.Import(CrdtApi, FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
    }

    public async Task DisposeAsync()
    {
        await foreach (var entry in FwDataApi.GetAllEntries())
        {
            await FwDataApi.DeleteEntry(entry.Id);
        }
        foreach (var entry in await CrdtApi.GetAllEntries().ToArrayAsync())
        {
            await CrdtApi.DeleteEntry(entry.Id);
        }
        _fixture.DeleteSyncSnapshot();
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_NoChanges_SyncMissingTranslationIds(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, snapshotEntry) = await CreateSyncedEntryMissingTranslationId(missingId);
        var fwTranslationId = fwEntry.SingleTranslation().Id;

        // act
        await CrdtRepairs.SyncMissingTranslationIds([snapshotEntry], FwDataApi, CrdtApi);

        // assert - the fwdata ID is now used everywhere
        var updatedFwEntry = await FwDataApi.GetEntry(crdtEntry.Id);
        var updatedCrdtEntry = await CrdtApi.GetEntry(crdtEntry.Id);
        updatedFwEntry.Should().NotBeNull();
        updatedFwEntry.SingleTranslation().Id.Should().Be(fwTranslationId);
        updatedCrdtEntry.Should().NotBeNull();
        updatedCrdtEntry.SingleTranslation().Id.Should().Be(fwTranslationId);
        // And the snapshot was updated to mirror the crdt change, so the sync makes sense
        snapshotEntry.SingleTranslation().Id.Should().Be(fwTranslationId);
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_NoChanges_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var fwTranslationId = fwEntry.SingleTranslation().Id;

        // act
        var projectSnapshot = await GetSnapshot();
        await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);
        await _fixture.RegenerateAndGetSnapshot();

        // assert - the fwdata ID is now used everywhere
        var updatedFwEntry = await FwDataApi.GetEntry(crdtEntry.Id);
        var updatedCrdtEntry = await CrdtApi.GetEntry(crdtEntry.Id);
        updatedFwEntry.Should().NotBeNull();
        updatedFwEntry.SingleTranslation().Id.Should().Be(fwTranslationId);
        updatedCrdtEntry.Should().NotBeNull();
        updatedCrdtEntry.SingleTranslation().Id.Should().Be(fwTranslationId);
        updatedCrdtEntry.Should().BeEquivalentTo(updatedFwEntry, SyncTests.SyncExclusions);
        // And the snapshot was updated to mirror the crdt change
        var updatedSnapshotEntry = (await GetSnapshotEntries()).Single();
        updatedSnapshotEntry.SingleTranslation().Id.Should().Be(fwTranslationId);
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_DryRunSync_LeavesRealCrdtUntouched(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var crdtTranslationIdBefore = crdtEntry.SingleTranslation().Id;
        var fwTranslationId = fwEntry.SingleTranslation().Id;
        crdtTranslationIdBefore.Should().NotBe(fwTranslationId, "the repair hasn't run yet");

        // act - a dry run repairs translation IDs on the throwaway copy, never the real project
        var projectSnapshot = await GetSnapshot();
        await SyncService.SyncDryRun(CrdtApi, FwDataApi, projectSnapshot);

        // assert - the real crdt translation ID is unchanged (a real sync would have written the fwdata ID)
        var crdtEntryAfter = await CrdtApi.GetEntry(crdtEntry.Id);
        crdtEntryAfter.Should().NotBeNull();
        crdtEntryAfter.SingleTranslation().Id.Should().Be(crdtTranslationIdBefore);
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_FwTranslationChanged_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var fwTranslationId = fwEntry.SingleTranslation().Id;

        // act
        var translationUpdate = new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("changed translation", "en"));
        await FwDataApi.UpdateTranslation(fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id,
            fwTranslationId, translationUpdate);
        var projectSnapshot = await GetSnapshot();
        await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);

        // assert
        var crdtEntryAfter = await CrdtApi.GetEntry(crdtEntry.Id);
        crdtEntryAfter.Should().NotBeNull();
        crdtEntryAfter.SingleTranslation().Text["en"].Should().BeEquivalentTo(new RichString("changed translation", "en"));
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_CrdtTranslationChanged_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var fwTranslationId = fwEntry.SingleTranslation().Id;

        // act
        var translationUpdate = new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("changed translation", "en"));
        await CrdtApi.UpdateTranslation(crdtEntry.Id, crdtEntry.Senses.Single().Id, crdtEntry.SingleExampleSentence().Id,
            crdtEntry.SingleTranslation().Id, translationUpdate);
        var projectSnapshot = await GetSnapshot();
        await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);
        await _fixture.RegenerateAndGetSnapshot();
        var secondSync = await SyncService.Sync(CrdtApi, FwDataApi, await GetSnapshot());

        // assert
        secondSync.Should().Be(new SyncResult(0, 0));
        (await CrdtApi.GetEntry(crdtEntry.Id))!.SingleTranslation().Id.Should().Be(fwTranslationId);
        var fwEntryAfter = await FwDataApi.GetEntry(fwEntry.Id);
        fwEntryAfter.Should().NotBeNull();
        fwEntryAfter.SingleTranslation().Text["en"].Should().BeEquivalentTo(new RichString("changed translation", "en"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnExampleThatIsGone_DoesntKeepOthersFromGettingTheirIds(bool isGoneInFwData)
    {
        var (gone, _, goneInSnapshot) = await CreateSyncedEntryMissingTranslationId(Guid.Empty);
        var (fwEntry, _, snapshotEntry) = await CreateSyncedEntryMissingTranslationId(Guid.Empty);
        await (isGoneInFwData ? FwDataApi : (IMiniLcmApi)CrdtApi).DeleteExampleSentence(gone.Id, gone.Senses[0].Id, gone.SingleExampleSentence().Id);

        await CrdtRepairs.SyncMissingTranslationIds([goneInSnapshot, snapshotEntry], FwDataApi, CrdtApi);

        var id = fwEntry.SingleTranslation().Id;
        snapshotEntry.SingleTranslation().Id.Should().Be(id);
        (await CrdtApi.GetEntry(fwEntry.Id))!.SingleTranslation().Id.Should().Be(id);
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEditedTheTranslation_AndFwDataDeletedIt_IsDeleted(Guid missingId)
    {
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        await CrdtApi.UpdateTranslation(crdtEntry.Id, crdtEntry.Senses[0].Id, crdtEntry.SingleExampleSentence().Id, crdtEntry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("edited", "en")));
        await FwDataApi.RemoveTranslation(fwEntry.Id, fwEntry.Senses[0].Id, fwEntry.SingleExampleSentence().Id, fwEntry.SingleTranslation().Id);

        var secondSync = await SyncTwice();

        await AssertTranslations(fwEntry.Id);
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task TwoEqualTranslationsWithoutAnId_GetOneEach()
    {
        var entry = TestEntry();
        entry.SingleExampleSentence().Translations =
        [
            new() { Text = { { "en", new RichString("same", "en") } } },
            new() { Text = { { "en", new RichString("same", "en") } } },
        ];
        entry = await FwDataApi.CreateEntry(entry);
        await CreateCrdtEntryWithTranslationId(entry, Guid.Empty);
        await _fixture.RegenerateAndGetSnapshot();

        var secondSync = await SyncTwice();

        await AssertTranslations(entry.Id, "same", "same");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    /// <summary>FieldWorks got the translation from the CRDT, with the id that stands for the missing one. So it isn't missing</summary>
    [Fact]
    public async Task FwDataHasTheDefaultId_AndAnotherTranslation_KeepsEachOnce()
    {
        var entry = TestEntry();
        entry.SingleTranslation().Id = Translation.MissingTranslationId;
        entry = await CrdtApi.CreateEntry(entry);
        await SyncService.Sync(CrdtApi, FwDataApi, await GetSnapshot());
        var snapshot = await CrdtApi.TakeProjectSnapshot();
        snapshot.Entries.Single().SingleTranslation().Id = Translation.MissingTranslationId;
        await ProjectSnapshotService.SaveProjectSnapshot(FwDataApi.Project, snapshot);
        var (senseId, exampleId) = (entry.Senses[0].Id, entry.SingleExampleSentence().Id);
        await CrdtApi.UpdateTranslation(entry.Id, senseId, exampleId, entry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("edited", "en")));
        await FwDataApi.AddTranslation(entry.Id, senseId, exampleId, new Translation { Text = { { "en", new RichString("added", "en") } } });

        var secondSync = await SyncTwice();

        await AssertTranslations(entry.Id, "edited", "added");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_MultipleFwTranslations_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var fwTranslationId = fwEntry.SingleTranslation().Id;
        await FwDataApi.AddTranslation(fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id, new Translation
        {
            Text = { { "en", new RichString("another translation") } }
        });
        fwEntry = await FwDataApi.GetEntry(fwEntry.Id);

        // act
        var projectSnapshot = await GetSnapshot();
        await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);
        await _fixture.RegenerateAndGetSnapshot();

        // assert - the fwdata ID is now used everywhere
        var updatedFwEntry = await FwDataApi.GetEntry(crdtEntry.Id);
        var updatedCrdtEntry = await CrdtApi.GetEntry(crdtEntry.Id);
        updatedFwEntry.Should().NotBeNull();
        updatedFwEntry.SingleExampleSentence().Translations.First().Id.Should().Be(fwTranslationId);
        updatedFwEntry!.SingleExampleSentence().Translations[1].Text["en"].Should().BeEquivalentTo(new RichString("another translation", "en"));
        updatedCrdtEntry.Should().NotBeNull();
        updatedCrdtEntry.SingleExampleSentence().Translations.First().Id.Should().Be(fwTranslationId);
        updatedCrdtEntry.Should().BeEquivalentTo(updatedFwEntry, SyncTests.SyncExclusions);
        updatedCrdtEntry.SingleExampleSentence().Translations.Count.Should().Be(2);
        var updatedSnapshotEntry = (await GetSnapshotEntries()).Single();
        updatedSnapshotEntry.Should().BeEquivalentTo(updatedCrdtEntry, SyncTests.SyncExclusions);
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_FwTranslationRemoved_SyncMissingTranslationIds(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, snapshotEntry) = await CreateSyncedEntryMissingTranslationId(missingId);
        var entryId = fwEntry.Id;
        var senseId = fwEntry.Senses.Single().Id;
        var exampleSentenceId = fwEntry.SingleExampleSentence().Id;

        var fwExample = fwEntry.SingleExampleSentence();
        var fwTranslationId = fwExample.SingleTranslation().Id;
        var crdtTranslationId = crdtEntry.SingleTranslation().Id;

        // act
        await FwDataApi.RemoveTranslation(entryId, senseId, exampleSentenceId, fwTranslationId);
        await CrdtRepairs.SyncMissingTranslationIds([snapshotEntry], FwDataApi, CrdtApi);

        // assert - the crdt ID was left untouched, which will result in its deletion
        var updatedCrdtEntry = await CrdtApi.GetEntry(crdtEntry.Id);
        updatedCrdtEntry.Should().NotBeNull();
        updatedCrdtEntry.SingleTranslation().Id.Should().Be(crdtTranslationId);
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_FwTranslationRemoved_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var entryId = fwEntry.Id;
        var senseId = fwEntry.Senses.Single().Id;
        var exampleSentenceId = fwEntry.SingleExampleSentence().Id;
        var fwTranslationId = fwEntry.SingleTranslation().Id;

        // act
        await FwDataApi.RemoveTranslation(entryId, senseId, exampleSentenceId, fwTranslationId);
        var projectSnapshot = await GetSnapshot();
        var result = await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);
        result.CrdtChanges.Should().Be(1, "the crdt translation was removed");

        // assert - the crdt translation was also removed
        var updatedCrdtEntry = await CrdtApi.GetEntry(crdtEntry.Id);
        updatedCrdtEntry!.SingleExampleSentence().Translations.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_FwExampleSentenceRemoved_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var entryId = fwEntry.Id;
        var senseId = fwEntry.Senses.Single().Id;
        var exampleSentenceId = fwEntry.SingleExampleSentence().Id;

        // act
        await FwDataApi.DeleteExampleSentence(entryId, senseId, exampleSentenceId);
        var projectSnapshot = await GetSnapshot();
        var result = await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);
        result.CrdtChanges.Should().Be(1, "the crdt example-sentence was removed");

        // assert - the crdt translation was also removed
        var updatedCrdtEntry = await CrdtApi.GetEntry(crdtEntry.Id);
        updatedCrdtEntry!.Senses.Single().ExampleSentences.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_FwExampleSentenceMoved_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var entryId = fwEntry.Id;
        var exampleSentenceId = fwEntry.SingleExampleSentence().Id;
        var fwTranslationId = fwEntry.SingleTranslation().Id;
        var targetSense = await FwDataApi.CreateSense(entryId, new() { Gloss = { { "en", "target" } } });

        // act
        await FwDataApi.MoveExampleSentence(entryId, targetSense.Id, exampleSentenceId, new BetweenPosition(null, null), MoveKind.Reparent);
        var projectSnapshot = await GetSnapshot();
        await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);

        // assert - the move synced and the translation now carries the fwdata ID on both sides
        var updatedFwEntry = await FwDataApi.GetEntry(entryId);
        var updatedCrdtEntry = await CrdtApi.GetEntry(entryId);
        updatedFwEntry.Should().NotBeNull();
        updatedCrdtEntry.Should().NotBeNull();
        updatedCrdtEntry.Should().BeEquivalentTo(updatedFwEntry, SyncTests.SyncExclusions);
        updatedCrdtEntry.Senses.Single(s => s.Id == targetSense.Id).ExampleSentences.Single().Translations.Single().Id.Should().Be(fwTranslationId);
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_CrdtTranslationRemoved_SyncMissingTranslationIds(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, snapshotEntry) = await CreateSyncedEntryMissingTranslationId(missingId);
        var entryId = fwEntry.Id;
        var senseId = fwEntry.Senses.Single().Id;
        var exampleSentenceId = fwEntry.SingleExampleSentence().Id;

        var fwExample = fwEntry.SingleExampleSentence();
        var fwTranslationId = fwExample.SingleTranslation().Id;

        // act
        await CrdtApi.RemoveTranslation(entryId, senseId, exampleSentenceId, crdtEntry.SingleTranslation().Id);
        await CrdtRepairs.SyncMissingTranslationIds([snapshotEntry], FwDataApi, CrdtApi);

        // assert - the fw translation ID was left untouched and will be deleted in the sync
        var updatedFwEntry = await FwDataApi.GetEntry(crdtEntry.Id);
        updatedFwEntry!.SingleTranslation().Id.Should().Be(fwTranslationId);
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_CrdtTranslationRemoved_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var entryId = fwEntry.Id;
        var senseId = fwEntry.Senses.Single().Id;
        var exampleSentenceId = fwEntry.SingleExampleSentence().Id;

        // act
        await CrdtApi.RemoveTranslation(entryId, senseId, exampleSentenceId, crdtEntry.SingleTranslation().Id);
        var projectSnapshot = await GetSnapshot();
        await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);

        // assert - the fw translation was also removed
        var updatedFwEntry = await FwDataApi.GetEntry(crdtEntry.Id);
        updatedFwEntry!.SingleExampleSentence().Translations.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtEntryMissingTranslationId_CrdtExampleSentenceRemoved_FullSync(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var entryId = fwEntry.Id;
        var senseId = fwEntry.Senses.Single().Id;
        var exampleSentenceId = fwEntry.SingleExampleSentence().Id;

        // act
        await CrdtApi.DeleteExampleSentence(entryId, senseId, exampleSentenceId);
        var projectSnapshot = await GetSnapshot();
        await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);

        // assert - the fw translation was also removed
        var updatedFwEntry = await FwDataApi.GetEntry(crdtEntry.Id);
        updatedFwEntry!.Senses.Single().ExampleSentences.Should().BeEmpty();
    }

    [Fact]
    public async Task CrdtEntryMissingTranslationId_NewCrdtEntry_SyncMissingTranslationIds()
    {
        // arrange
        var entry = TestEntry();
        entry.SingleTranslation().Id = Translation.MissingTranslationId;
        var crdtEntry = await CrdtApi.CreateEntry(entry);

        // act
        await CrdtRepairs.SyncMissingTranslationIds([], FwDataApi, CrdtApi);

        // assert - the default ID was left untouched and will be used in the new fwdata entry/translation
        var updatedCrdtEntry = await CrdtApi.GetEntry(crdtEntry.Id);
        updatedCrdtEntry.Should().NotBeNull();
        var exampleSentence = updatedCrdtEntry.SingleExampleSentence();
        updatedCrdtEntry.SingleTranslation().Id.Should().Be(exampleSentence.DefaultFirstTranslationId);
    }

    [Fact]
    public async Task CrdtEntryMissingTranslationId_NewCrdtEntry_FullSync()
    {
        // arrange
        var entry = TestEntry();
        entry.SingleTranslation().Id = Translation.MissingTranslationId;
        var crdtEntry = await CrdtApi.CreateEntry(entry);

        // act
        var projectSnapshot = await GetSnapshot();
        await SyncService.Sync(CrdtApi, FwDataApi, projectSnapshot);

        // assert - the default ID was used in the new fw translation
        var fwEntry = await FwDataApi.GetEntry(crdtEntry.Id);
        fwEntry.Should().NotBeNull();
        var exampleSentence = crdtEntry.SingleExampleSentence();
        fwEntry.SingleTranslation().Id.Should().Be(exampleSentence.DefaultFirstTranslationId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoEmptyTranslationIdsInOneExample_KeepsAnEditAndEndsQuiet(bool otherOrderInFwData)
    {
        // arrange
        var entry = TestEntry();
        entry.SingleExampleSentence().Translations =
        [
            new() { Text = { { "en", new RichString("first") } } },
            new() { Text = { { "en", new RichString("second") } } },
        ];
        var fwCopy = entry.Copy();
        fwCopy.Id = entry.Id = Guid.NewGuid();
        fwCopy.Senses[0].Id = entry.Senses[0].Id = Guid.NewGuid();
        fwCopy.SingleExampleSentence().Id = entry.SingleExampleSentence().Id = Guid.NewGuid();
        // FLEx keeps translations in no particular order
        if (otherOrderInFwData) fwCopy.SingleExampleSentence().Translations = [.. fwCopy.SingleExampleSentence().Translations.Reverse()];
        await FwDataApi.CreateEntry(fwCopy);
        await CreateCrdtEntryWithTranslationId(entry, Guid.Empty);
        await _fixture.RegenerateAndGetSnapshot();
        await CrdtApi.UpdateTranslation(entry.Id, entry.Senses[0].Id, entry.SingleExampleSentence().Id, Guid.Empty,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("edited", "en")));

        // act
        await SyncService.Sync(CrdtApi, FwDataApi, await GetSnapshot());
        await _fixture.RegenerateAndGetSnapshot();
        var secondSync = await SyncService.Sync(CrdtApi, FwDataApi, await GetSnapshot());

        // assert
        secondSync.Should().Be(new SyncResult(0, 0));
        foreach (var synced in new[] { await CrdtApi.GetEntry(entry.Id), await FwDataApi.GetEntry(entry.Id) })
        {
            var translations = synced!.SingleExampleSentence().Translations;
            translations.Select(t => t.Text["en"].GetPlainText()).Should().BeEquivalentTo("edited", "second");
            translations.Select(t => t.Id).Should().OnlyHaveUniqueItems().And.NotContain(Guid.Empty);
        }
    }

    public enum EditBeforeRepair { FwDataRemovesFirst, FwDataEditsFirst, CrdtEditsFirst, CrdtRemovesFirstAndFwDataEditsSecond, OldSyncStoppedHalfway }

    [Theory]
    [InlineData(EditBeforeRepair.FwDataRemovesFirst, "second", "second")]
    [InlineData(EditBeforeRepair.FwDataEditsFirst, "second", "edited", "second")]
    [InlineData(EditBeforeRepair.CrdtEditsFirst, "first", "edited", "first")]// equal texts
    [InlineData(EditBeforeRepair.CrdtRemovesFirstAndFwDataEditsSecond, "second", "edited")]
    // the older version added the FLEx translation and stopped before it removed the one with the empty id
    [InlineData(EditBeforeRepair.OldSyncStoppedHalfway, "second", "first", "first", "second")]
    public async Task EmptyTranslationIdBesideAValidOne_LosesNoTranslation(EditBeforeRepair edit, string secondText, params string[] expected)
    {
        // arrange
        var fwEntry = TestEntry();
        var first = new Translation { Id = Guid.NewGuid(), Text = { { "en", new RichString("first", "en") } } };
        var second = new Translation { Id = Guid.NewGuid(), Text = { { "en", new RichString(secondText, "en") } } };
        // FLEx keeps translations in no particular order
        fwEntry.SingleExampleSentence().Translations = [second, first];
        fwEntry = await FwDataApi.CreateEntry(fwEntry);
        var crdtEntry = fwEntry.Copy();
        crdtEntry.SingleExampleSentence().Translations = [first.Copy(), second.Copy()];
        await CreateCrdtEntryWithTranslationId(crdtEntry, Guid.Empty, second.Id);
        await _fixture.RegenerateAndGetSnapshot();

        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        var update = new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("edited", "en"));
        switch (edit)
        {
            case EditBeforeRepair.FwDataRemovesFirst:
                await FwDataApi.RemoveTranslation(entryId, senseId, exampleId, first.Id);
                break;
            case EditBeforeRepair.FwDataEditsFirst:
                await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, first.Id, update);
                break;
            case EditBeforeRepair.CrdtEditsFirst:
                await CrdtApi.UpdateTranslation(entryId, senseId, exampleId, Guid.Empty, update);
                break;
            case EditBeforeRepair.CrdtRemovesFirstAndFwDataEditsSecond:
                await CrdtApi.RemoveTranslation(entryId, senseId, exampleId, Guid.Empty);
                await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, second.Id, update);
                break;
            case EditBeforeRepair.OldSyncStoppedHalfway:
                await CrdtApi.AddTranslation(entryId, senseId, exampleId, first.Copy());
                break;
        }

        // act
        await SyncService.Sync(CrdtApi, FwDataApi, await GetSnapshot());
        await _fixture.RegenerateAndGetSnapshot();
        var secondSync = await SyncService.Sync(CrdtApi, FwDataApi, await GetSnapshot());

        // assert
        foreach (var synced in new[] { await CrdtApi.GetEntry(entryId), await FwDataApi.GetEntry(entryId) })
        {
            var translations = synced!.SingleExampleSentence().Translations;
            translations.Select(t => t.Text["en"].GetPlainText()).Should().BeEquivalentTo(expected);
            translations.Select(t => t.Id).Should().OnlyHaveUniqueItems().And.NotContain(Guid.Empty);
        }
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task BothSidesDeletedTheTranslation_AndFwDataAddedAnother_KeepsTheNewOne(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        await CrdtApi.RemoveTranslation(entryId, senseId, exampleId, crdtEntry.SingleTranslation().Id);
        await FwDataApi.RemoveTranslation(entryId, senseId, exampleId, fwEntry.SingleTranslation().Id);
        await FwDataApi.AddTranslation(entryId, senseId, exampleId, new Translation { Text = { { "en", new RichString("replacement", "en") } } });

        // act
        var secondSync = await SyncTwice();

        // assert
        await AssertTranslations(entryId, "replacement");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task CrdtDeletedTheTranslation_AndFwDataEditedIt_KeepsTheEdit(Guid missingId)
    {
        // an edit in fwdata can't be told from a replacement, so the repair must not delete it
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        await CrdtApi.RemoveTranslation(entryId, senseId, exampleId, crdtEntry.SingleTranslation().Id);
        await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, fwEntry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("edited", "en")));

        var secondSync = await SyncTwice();

        await AssertTranslations(entryId, "edited");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task EditToALaterTranslationWithoutAnId_IsKept()
    {
        // arrange
        var fwEntry = TestEntry();
        var first = new Translation { Id = Guid.NewGuid(), Text = { { "en", new RichString("first", "en") } } };
        var second = new Translation { Id = Guid.NewGuid(), Text = { { "en", new RichString("second", "en") } } };
        fwEntry.SingleExampleSentence().Translations = [first, second];
        fwEntry = await FwDataApi.CreateEntry(fwEntry);
        var crdtEntry = fwEntry.Copy();
        crdtEntry.SingleExampleSentence().Translations = [first.Copy(), second.Copy()];
        await CreateCrdtEntryWithTranslationId(crdtEntry, first.Id, Guid.Empty);
        await _fixture.RegenerateAndGetSnapshot();
        await CrdtApi.UpdateTranslation(fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id, Guid.Empty,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("edited", "en")));

        // act
        var secondSync = await SyncTwice();

        // assert
        await AssertTranslations(fwEntry.Id, "first", "edited");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task TwoEmptyTranslationIdsInOneExample_CanBeSavedAndSynced()
    {
        // arrange
        var entry = TestEntry();
        entry.SingleExampleSentence().Translations =
        [
            new() { Text = { { "en", new RichString("first", "en") } } },
            new() { Text = { { "en", new RichString("second", "en") } } },
        ];
        entry = await FwDataApi.CreateEntry(entry);
        var crdtEntry = await CreateCrdtEntryWithTranslationId(entry, Guid.Empty);
        await _fixture.RegenerateAndGetSnapshot();
        var after = crdtEntry.Copy();
        after.SingleExampleSentence().Translations[1].Text["en"] = new RichString("edited", "en");

        // act
        await CrdtApi.UpdateEntry(crdtEntry, after);
        var secondSync = await SyncTwice();

        // assert
        await AssertTranslations(entry.Id, "first", "edited");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FwDataEditsLookLikeAnotherTranslation_CrdtEditIsNotWrittenOntoIt(bool otherOrderInFwData)
    {
        // arrange
        var first = new Translation { Id = Guid.NewGuid(), Text = { { "en", new RichString("morning", "en") } } };
        var second = new Translation { Id = Guid.NewGuid(), Text = { { "en", new RichString("evening", "en") }, { "fr", new RichString("soir", "fr") } } };
        var fwEntry = TestEntry();
        fwEntry.SingleExampleSentence().Translations = otherOrderInFwData ? [second, first] : [first, second];
        fwEntry = await FwDataApi.CreateEntry(fwEntry);
        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        var crdtEntry = fwEntry.Copy();
        crdtEntry.SingleExampleSentence().Translations = [first.Copy(), second.Copy()];
        await CreateCrdtEntryWithTranslationId(crdtEntry, Guid.Empty);
        await _fixture.RegenerateAndGetSnapshot();
        await CrdtApi.UpdateTranslation(entryId, senseId, exampleId, Guid.Empty,
            new UpdateObjectInput<Translation>().Set(t => t.Text["es"], new RichString("manana", "es")));
        await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, first.Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("dawn", "en")));
        await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, second.Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("morning", "en")));

        // act
        var secondSync = await SyncTwice();

        // assert - it's unclear which one FW Lite edited, so that version is kept beside the ones from fwdata
        await AssertTranslations(entryId, "dawn", "morning", "morning");
        var translations = (await FwDataApi.GetEntry(entryId))!.SingleExampleSentence().Translations;
        string TextOf(Translation t) => string.Join(",", t.Text.OrderBy(v => v.Key.Code).Select(v => $"{v.Key}:{v.Value.GetPlainText()}"));
        translations.ToDictionary(t => t.Id, TextOf).Should().Contain(first.Id, "en:dawn").And.Contain(second.Id, "en:morning,fr:soir")
            .And.ContainValue("en:morning,es:manana");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task BothSidesEditedTheTranslation_KeepsBothVersions(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        await CrdtApi.UpdateTranslation(entryId, senseId, exampleId, crdtEntry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("crdt edit", "en")));
        await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, fwEntry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("fwdata edit", "en")));

        // act
        var secondSync = await SyncTwice();

        // assert
        await AssertTranslations(entryId, "crdt edit", "fwdata edit");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task BothSidesMadeTheSameEdit_KeepsOneTranslation(Guid missingId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        var update = new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("corrected", "en"));
        await CrdtApi.UpdateTranslation(entryId, senseId, exampleId, crdtEntry.SingleTranslation().Id, update);
        await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, fwEntry.SingleTranslation().Id, update);

        // act
        var secondSync = await SyncTwice();

        // assert
        await AssertTranslations(entryId, "corrected");
        (await CrdtApi.GetEntry(entryId))!.SingleTranslation().Id.Should().Be(fwEntry.SingleTranslation().Id);
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [MemberData(nameof(MissingTranslationIds))]
    public async Task FwDataEditsTheTranslationAndAddsOneLikeTheCrdtEdit_KeepsEachTextOnce(Guid missingId)
    {
        // This looks the same as both sides making the same edit and fwdata adding another translation,
        // so the crdt edit is matched to the one with the same text
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(missingId);
        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        await CrdtApi.UpdateTranslation(entryId, senseId, exampleId, crdtEntry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("crdt edit", "en")));
        await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, fwEntry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("fwdata edit", "en")));
        await FwDataApi.AddTranslation(entryId, senseId, exampleId, new Translation { Text = { { "en", new RichString("crdt edit", "en") } } });

        var secondSync = await SyncTwice();

        await AssertTranslations(entryId, "crdt edit", "fwdata edit");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task SyncStoppedAfterTheRepair_CanBeRepeated()
    {
        // arrange
        var fwEntry = TestEntry();
        Translation[] stored = [.. new[] { "first", "second", "third" }.Select(text => new Translation { Id = Guid.NewGuid(), Text = { { "en", new RichString(text, "en") } } })];
        fwEntry.SingleExampleSentence().Translations = [.. stored.Select(t => t.Copy())];
        fwEntry = await FwDataApi.CreateEntry(fwEntry);
        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        await CreateCrdtEntryWithTranslationId(fwEntry.Copy(), Guid.Empty);
        await _fixture.RegenerateAndGetSnapshot();
        await CrdtApi.UpdateTranslation(entryId, senseId, exampleId, Guid.Empty,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("crdt edit", "en")));
        var firstText = (await CrdtApi.GetEntry(entryId))!.SingleExampleSentence().Translations.Select(t => t.Text["en"].GetPlainText()).ToArray();
        var edited = fwEntry.SingleExampleSentence().Translations.Single(t => !firstText.Contains(t.Text["en"].GetPlainText()));
        await FwDataApi.UpdateTranslation(entryId, senseId, exampleId, edited.Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("fwdata edit", "en")));
        await using var dbContext = await _fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var commitsBefore = await EntityFrameworkQueryableExtensions.CountAsync(dbContext.Set<Commit>());

        // act - the saved snapshot stays the one from before the repair
        await CrdtRepairs.SyncMissingTranslationIds((await GetSnapshot()).Entries, FwDataApi, CrdtApi);
        var repairCommits = await EntityFrameworkQueryableExtensions.CountAsync(dbContext.Set<Commit>()) - commitsBefore;
        var secondSync = await SyncTwice();

        // assert
        repairCommits.Should().Be(1, "a repair that stops halfway must leave nothing behind");
        await AssertTranslations(entryId, [.. firstText, "fwdata edit"]);
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    public enum MovedIn { Crdt, FwData }

    [Theory]
    [InlineData(MovedIn.Crdt, false, true)]
    [InlineData(MovedIn.Crdt, false, false)]
    [InlineData(MovedIn.Crdt, true, true)]
    [InlineData(MovedIn.Crdt, true, false)]
    [InlineData(MovedIn.FwData, false, true)]
    [InlineData(MovedIn.FwData, false, false)]
    [InlineData(MovedIn.FwData, true, true)]
    [InlineData(MovedIn.FwData, true, false)]
    public async Task ExampleMovedAndTranslationEdited_SyncsBoth(MovedIn movedIn, bool moveWholeSense, bool isEmptyId)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(isEmptyId ? Guid.Empty : Translation.MissingTranslationId);
        var (entryId, senseId, exampleId) = (fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id);
        await CrdtApi.UpdateTranslation(entryId, senseId, exampleId, crdtEntry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("edited", "en")));
        IMiniLcmApi api = movedIn == MovedIn.Crdt ? CrdtApi : FwDataApi;
        var target = await api.CreateEntry(new Entry { LexemeForm = { { "en", "target" } }, Senses = [new Sense { Gloss = { { "en", "target" } } }] });
        var top = new BetweenPosition(null, null);
        if (moveWholeSense) await api.MoveSense(target.Id, senseId, top, MoveKind.Reparent);
        else await api.MoveExampleSentence(target.Id, target.Senses.Single().Id, exampleId, top, MoveKind.Reparent);

        // act
        var secondSync = await SyncTwice();

        // assert
        await AssertTranslations(target.Id, "edited");
        await AssertTranslations(entryId);
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData("new", "old")]
    [InlineData("old", "new")]
    public async Task AddingATranslationBesideOneWithoutAnId_KeepsBothWhenFwDataEditsTheOldOne(params string[] submitted)
    {
        // arrange
        var (fwEntry, crdtEntry, _) = await CreateSyncedEntryMissingTranslationId(Guid.Empty, "old");
        var after = crdtEntry.Copy();
        after.SingleExampleSentence().Translations = [.. submitted.Select(text => new Translation { Text = { { "en", new RichString(text, "en") } } })];
        await CrdtApi.UpdateEntry(crdtEntry, after);
        await FwDataApi.UpdateTranslation(fwEntry.Id, fwEntry.Senses.Single().Id, fwEntry.SingleExampleSentence().Id, fwEntry.SingleTranslation().Id,
            new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("corrected", "en")));

        // act
        var secondSync = await SyncTwice();

        // assert
        await AssertTranslations(fwEntry.Id, "corrected", "new");
        secondSync.Should().Be(new SyncResult(0, 0));
    }

    private async Task<SyncResult> SyncTwice()
    {
        await SyncService.Sync(CrdtApi, FwDataApi, await GetSnapshot());
        await _fixture.RegenerateAndGetSnapshot();
        var secondSync = await SyncService.Sync(CrdtApi, FwDataApi, await GetSnapshot());
        await _fixture.RegenerateAndGetSnapshot();
        return secondSync;
    }

    private async Task AssertTranslations(Guid entryId, params string[] expected)
    {
        foreach (var synced in new[] { await CrdtApi.GetEntry(entryId), await FwDataApi.GetEntry(entryId) })
        {
            var translations = synced!.Senses.SelectMany(s => s.ExampleSentences).SelectMany(e => e.Translations).ToArray();
            translations.Select(t => t.Text["en"].GetPlainText()).Should().BeEquivalentTo(expected);
            translations.Select(t => t.Id).Should().OnlyHaveUniqueItems().And.NotContain(Guid.Empty);
        }
    }

    /// <summary>Writes the example change directly, because creating an example through the API replaces empty ids.</summary>
    private async Task<Entry> CreateCrdtEntryWithTranslationId(Entry entry, Guid translationId, Guid? secondTranslationId = null)
    {
        var withoutExample = entry.Copy();
        withoutExample.Senses.Single().ExampleSentences = [];
        await CrdtApi.CreateEntry(withoutExample);
        var example = entry.SingleExampleSentence().Copy();
        var translations = example.Translations;
        example.Translations = [];
        foreach (var translation in translations) translation.Id = translationId;
        if (secondTranslationId is not null) translations[1].Id = secondTranslationId.Value;
        await _fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(),
            new CreateExampleSentenceChange(example, entry.Senses.Single().Id) { Translations = translations });
        return await CrdtApi.GetEntry(entry.Id) ?? throw new InvalidOperationException("Expected entry to exist");
    }

    private async Task<(Entry FwEntry, Entry CrdtEntry, Entry SnapshotEntry)> CreateSyncedEntryMissingTranslationId(Guid missingId, string text = "translation")
    {
        // arrange
        var entry = TestEntry();
        entry.SingleTranslation().Text["en"] = new RichString(text);
        var fwEntry = await FwDataApi.CreateEntry(entry);
        var crdtEntry = await CreateCrdtEntryWithTranslationId(fwEntry, missingId);
        var snapshot = await CrdtApi.TakeProjectSnapshot();
        var snapshotEntry = snapshot.Entries.Single(e => e.Id == crdtEntry.Id);
        snapshotEntry.SingleTranslation().Id = missingId;
        await ProjectSnapshotService.SaveProjectSnapshot(FwDataApi.Project, snapshot);

        // assert
        // the api maps the placeholder to its example sentence's default, but returns an empty id as it is
        var crdtExampleSentence = crdtEntry.SingleExampleSentence();
        crdtExampleSentence.SingleTranslation().Id.Should().Be(missingId == Guid.Empty ? Guid.Empty : crdtExampleSentence.DefaultFirstTranslationId);
        // fw entry has a real/valid ID
        var fwTranslation = fwEntry.SingleTranslation();
        fwTranslation.Id.Should().NotBe(crdtExampleSentence.DefaultFirstTranslationId);
        fwTranslation.Id.Should().NotBe(Translation.MissingTranslationId);
        fwTranslation.Id.Should().NotBe(Guid.Empty);

        // otherwise the entries are functionally identical
        crdtEntry.Should().BeEquivalentTo(fwEntry, options => SyncTests.SyncExclusions(options)
            .For(e => e.Senses).For(s => s.ExampleSentences).For(es => es.Translations).Exclude(t => t.Id));
        crdtEntry.Should().BeEquivalentTo(snapshotEntry, options => SyncTests.SyncExclusions(options)
            .For(e => e.Senses).For(s => s.ExampleSentences).For(es => es.Translations).Exclude(t => t.Id));
        return (fwEntry, crdtEntry, snapshotEntry);
    }

    private async Task<Entry[]> GetSnapshotEntries()
    {
        var snapshot = await SnapshotService.GetProjectSnapshot(FwDataApi.Project);
        return snapshot?.Entries ?? [];
    }

    private async Task<ProjectSnapshot> GetSnapshot()
    {
        return await SnapshotService.GetProjectSnapshot(FwDataApi.Project)
            ?? throw new InvalidOperationException("Expected snapshot to exist");
    }

}
#pragma warning restore CS0618 // Type or member is obsolete

static file class EntryHelpers
{
    public static ExampleSentence SingleExampleSentence(this Entry entry)
    {
        return entry.Senses.Single().ExampleSentences.Single();
    }

    public static Translation SingleTranslation(this Entry entry)
    {
        return entry.SingleExampleSentence().SingleTranslation();
    }

    public static Translation SingleTranslation(this ExampleSentence exampleSentence)
    {
        return exampleSentence.Translations.Single();
    }
}
