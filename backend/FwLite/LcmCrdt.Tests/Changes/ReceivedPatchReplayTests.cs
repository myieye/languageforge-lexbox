using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Tests.Data;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// The value of a json patch is stored as it was received, so in camelCase if it came from the server.
/// Every replay reads it from the database.
/// </summary>
public class ReceivedPatchReplayTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly Guid _otherClient = Guid.NewGuid();
    private Entry _entry = null!;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _entry = await _fixture.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, Definition = { ["en"] = new RichString("before", "en") } }]
        });
    }

    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>Before the fix, the replay threw if the patch was authored with our model version, and dropped the edit if it was a newer one</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task AnOlderCommitArrivesAfterAFormattedText(int versionsAhead)
    {
        await ReceiveDefinition(versionsAhead);

        await Receive(minute: 1, versionsAhead: 0, new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], "late"));

        (await GetTexts()).Should().Be(("late", "formatted"));
    }

    /// <summary>
    /// What was dropped before the fix stays dropped after the update, until all snapshots are rebuilt. So the first model version after 2 is a major one.
    /// </summary>
    [Fact]
    public async Task AnEditThatVersion2Dropped_ComesBackWithTheUpdate()
    {
        await ReceiveDefinition(versionsAhead: 0);
        // The state that the old code left: the change is there, and the snapshots don't have it
        await _fixture.DbContext.Database.ExecuteSqlRawAsync("UPDATE Snapshots SET Entity = replace(Entity, 'formatted', 'before')");
        await _fixture.DbContext.Database.ExecuteSqlRawAsync("UPDATE Sense SET Definition = replace(Definition, 'formatted', 'before')");
        (await GetTexts()).Should().Be(("gloss", "before"));

        (await _fixture.DataModel.ReconcileModelVersions()).FullRegeneration.Should().BeFalse();
        (await GetTexts()).Should().Be(("gloss", "before"));

        await ModelVersionUpgradeTests.StoreModelVersion(_fixture.DataModel, 2);
        (await _fixture.DataModel.ReconcileModelVersions()).FullRegeneration.Should().BeTrue();
        (await GetTexts()).Should().Be(("gloss", "formatted"));
    }

    private Task ReceiveDefinition(int versionsAhead) => Receive(minute: 2, versionsAhead,
        new JsonPatchDocument<Sense>().Replace(s => s.Definition["en"], new RichString([new RichSpan { Text = "formatted", Ws = "en", Bold = RichTextToggle.On }])));

    private async Task Receive(int minute, int versionsAhead, JsonPatchDocument<Sense> patch)
    {
        var options = TestJsonOptions.Sync();
        var senseId = _entry.Senses[0].Id;
        var id = Guid.NewGuid();
        var json = JsonSerializer.Serialize(new[]
        {
            new
            {
                Id = id,
                ClientId = _otherClient,
                HybridDateTime = new { DateTime = DateTimeOffset.UtcNow.AddHours(1).AddMinutes(minute), Counter = 0 },
                Metadata = new { },
                ChangeEntities = new[]
                {
                    new
                    {
                        Index = 0,
                        CommitId = id,
                        EntityId = senseId,
                        AuthoredModelVersion = _fixture.HarmonyConfig.CurrentModelVersion + versionsAhead,
                        Change = (IChange)new JsonPatchChange<Sense>(senseId, patch)
                    }
                }
            }
        }, options);
        await ((ISyncable)_fixture.DataModel).AddRangeFromSync(JsonSerializer.Deserialize<Commit[]>(json, options)!);
    }

    private async Task<(string Gloss, string Definition)> GetTexts()
    {
        var sense = (await _fixture.Api.GetEntry(_entry.Id))!.Senses.Single();
        return (sense.Gloss["en"], sense.Definition["en"].GetPlainText());
    }
}
