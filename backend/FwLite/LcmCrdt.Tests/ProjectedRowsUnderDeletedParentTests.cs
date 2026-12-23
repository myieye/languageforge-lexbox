using LcmCrdt.Changes;
using LcmCrdt.Tests.Utils;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using SIL.Harmony.Db;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests;

/// <summary>
/// Harmony writes a batch of projected rows as deletes first, then upserts. A sense that moves off an entry deleted in
/// the same batch still points at that entry when its row goes, so a cascading foreign key would take the sense's
/// example sentences too, and no upsert brings those back.
/// </summary>
public class ProjectedRowsUnderDeletedParentTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly Guid _oldEntryId = Guid.NewGuid();
    private readonly Guid _newEntryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private readonly Guid _exampleId = Guid.NewGuid();
    private DateTimeOffset _created;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.Api.CreateEntry(new Entry
        {
            Id = _oldEntryId,
            LexemeForm = { { "en", "old entry" } },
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
        await _fixture.Api.CreateEntry(new Entry { Id = _newEntryId, LexemeForm = { { "en", "new entry" } } });
        _created = await ((ICrdtDbContext)_fixture.DbContext).Commits.MaxAsync(c => c.HybridDateTime.DateTime);
    }

    public async Task DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task SenseMovedOffAnEntryDeletedInTheSameSync_KeepsItsExampleSentence()
    {
        await Sync(
            SyncedCommit.Create(_created.AddHours(1), new MoveSenseToEntryChange(_senseId, _newEntryId, 1)),
            SyncedCommit.Create(_created.AddHours(2), new DeleteChange<Entry>(_oldEntryId)));

        await AssertSenseMovedWithItsExampleSentence();
    }

    [Fact]
    public async Task SenseMovedOffAnEntryDeletedByLateCommits_KeepsItsExampleSentence()
    {
        await Sync(SyncedCommit.Create(_created.AddHours(3), new JsonPatchChange<Sense>(_senseId,
            new JsonPatchDocument<Sense>().Replace(s => s.Gloss, new MultiString { { "en", "edited later" } }))));

        await Sync(
            SyncedCommit.Create(_created.AddHours(1), new MoveSenseToEntryChange(_senseId, _newEntryId, 1)),
            SyncedCommit.Create(_created.AddHours(2), new DeleteChange<Entry>(_oldEntryId)));

        await AssertSenseMovedWithItsExampleSentence();
    }

    private async Task AssertSenseMovedWithItsExampleSentence()
    {
        (await _fixture.Api.GetEntry(_oldEntryId)).Should().BeNull();
        var newEntry = await _fixture.Api.GetEntry(_newEntryId);
        newEntry!.Senses.Should().ContainSingle(s => s.Id == _senseId)
            .Which.ExampleSentences.Should().ContainSingle(e => e.Id == _exampleId);

        var projected = await _fixture.Api.TakeProjectSnapshot();
        await _fixture.DataModel.RegenerateSnapshots();
        projected.Should().BeEquivalentTo(await _fixture.Api.TakeProjectSnapshot());
    }

    private Task Sync(params Commit[] commits) => ((ISyncable)_fixture.DataModel).AddRangeFromSync(commits);
}
