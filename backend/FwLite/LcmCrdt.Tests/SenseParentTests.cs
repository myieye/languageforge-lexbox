using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using LcmCrdt.Changes;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests;

public class SenseParentTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _parent = Guid.NewGuid();
    private readonly Guid _subsense = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.Api.CreateEntry(new Entry
        {
            Id = _entryId,
            LexemeForm = { { "en", "run" } },
            Senses = [new Sense { Id = _parent, Gloss = { { "en", "parent" } } }, new Sense { Id = _subsense, Gloss = { { "en", "subsense" } } }]
        });
        await _fixture.Api.CopySenseParents(new Dictionary<Guid, Guid> { [_subsense] = _parent });
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task CopySenseParents_WritesOnlyWhatIsDifferent()
    {
        (await _fixture.Api.CopySenseParents(new Dictionary<Guid, Guid> { [_subsense] = _parent })).Should().BeEmpty();
        // FieldWorks can have senses that aren't here
        (await _fixture.Api.CopySenseParents(new Dictionary<Guid, Guid> { [_subsense] = _parent, [Guid.NewGuid()] = _parent })).Should().BeEmpty();

        (await _fixture.Api.CopySenseParents(new Dictionary<Guid, Guid>())).Should().ContainSingle().Which.EntityId.Should().Be(_subsense);

        (await _fixture.Api.GetSense(_entryId, _subsense))!.ParentSenseId.Should().BeNull();
    }

    [Theory]
    [InlineData("delete the parent", "1")]
    [InlineData("move the parent to another entry", "1")]
    [InlineData("move the parent below", "1 2")]
    [InlineData("make a loop", "1 1.1")]
    public async Task NoSenseIsLost_WhenTheStoredParentNoLongerFits(string edit, string expectedNumbers)
    {
        switch (edit)
        {
            case "delete the parent":
                await _fixture.Api.DeleteSense(_entryId, _parent);
                break;
            case "move the parent to another entry":
                var other = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { { "en", "other" } } });
                await _fixture.Api.MoveSense(other.Id, _parent, new BetweenPosition(null, null), MoveKind.Reparent);
                break;
            case "move the parent below":
                await _fixture.Api.MoveSense(_entryId, _parent, new BetweenPosition(_subsense, null));
                break;
            case "make a loop":
                await _fixture.Api.CopySenseParents(new Dictionary<Guid, Guid> { [_subsense] = _parent, [_parent] = _subsense });
                break;
        }

        var senses = (await _fixture.Api.GetEntry(_entryId))!.Senses;
        senses.Should().Contain(s => s.Id == _subsense);
        string.Join(" ", SenseNumbers.Of(senses).Values).Should().Be(expectedNumbers);
        await _fixture.DataModel.RegenerateSnapshots();
        (await _fixture.Api.GetEntry(_entryId))!.Senses.Should().BeEquivalentTo(senses, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task EditingASubsense_KeepsItsParent()
    {
        await _fixture.Api.UpdateSense(_entryId, _subsense, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));

        var sense = (await _fixture.Api.GetSense(_entryId, _subsense))!;
        sense.Gloss["en"].Should().Be("edited");
        sense.ParentSenseId.Should().Be(_parent);
    }

    /// <summary>These are stored for ever, in every project. Never change them</summary>
    [Theory]
    [InlineData("""{"$type":"SetParentChange:Sense","ParentId":"11111111-1111-1111-1111-111111111111","EntityId":"22222222-2222-2222-2222-222222222222"}""")]
    [InlineData("""{"$type":"SetParentChange:Sense","ParentId":null,"EntityId":"22222222-2222-2222-2222-222222222222"}""")]
    public void TheStoredFormat(string json)
    {
        var parentId = JsonNode.Parse(json)!["ParentId"]?.GetValue<Guid>();
        var change = new SetSenseParentChange(new("22222222-2222-2222-2222-222222222222"), parentId);
        JsonSerializer.Serialize<IChange>(change, TestJsonOptions.Harmony()).Should().Be(json);
        JsonSerializer.Deserialize<IChange>(json, TestJsonOptions.Harmony()).Should().BeEquivalentTo(change);
        foreach (var options in new[] { TestJsonOptions.Harmony(), TestJsonOptions.Sync() })
        {
            var fromLaterApp = JsonSerializer.SerializeToNode<IChange>(change, options)!.AsObject();
            fromLaterApp["addedByALaterApp"] = 1;
            var read = fromLaterApp.Deserialize<IChange>(options);
            read.Should().BeEquivalentTo(change);
            JsonNode.DeepEquals(JsonSerializer.SerializeToNode(read, options), fromLaterApp).Should().BeTrue("the member isn't ours to drop");
        }
    }

    /// <summary>Unlike an edit of several members, this one has nothing to say without its parent, so a missing one is a top level sense like null</summary>
    [Fact]
    public async Task AChangeWithoutAParent_MakesATopLevelSense()
    {
        var change = JsonSerializer.Deserialize<IChange>($$"""{"$type":"SetParentChange:Sense","EntityId":"{{_subsense}}"}""", TestJsonOptions.Harmony())!;
        await _fixture.DataModel.AddChange(Guid.NewGuid(), change);
        (await _fixture.Api.GetSense(_entryId, _subsense))!.ParentSenseId.Should().BeNull();
        await _fixture.DataModel.RegenerateSnapshots();
        (await _fixture.Api.GetSense(_entryId, _subsense))!.ParentSenseId.Should().BeNull();
    }

    [Fact]
    public async Task ParentThatArrivesAfterADelete_IsHarmless()
    {
        await _fixture.Api.DeleteSense(_entryId, _parent);
        await _fixture.Api.DeleteSense(_entryId, _subsense);

        await _fixture.DataModel.AddChange(Guid.NewGuid(), new SetSenseParentChange(_subsense, _parent));

        (await _fixture.Api.GetEntry(_entryId))!.Senses.Should().BeEmpty();
    }

    /// <summary>An older app stores the parents of FieldWorks as they came, and can't apply them</summary>
    [Theory, InlineData(2), InlineData(LcmCrdtKernel.SubsensesModelVersion - 1)]
    public async Task ParentsStoredByAnOlderApp_AreThereAfterTheUpgrade(int version)
    {
        await _fixture.Api.UpdateSense(_entryId, _subsense, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        var expected = (await _fixture.Api.GetEntry(_entryId))!.Senses;

        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE Sense SET ParentSenseId = NULL");
        await _fixture.DbContext.Database.ExecuteSqlAsync($"UPDATE Snapshots SET Entity = json_remove(Entity, '$.Obj.ParentSenseId') WHERE TypeName = 'Sense'");
        (await OlderApp.StoreChanges(_fixture, version)).Should().BeEquivalentTo(SetSenseParentChange.TypeName);
        await OlderApp.StoreModelVersion(_fixture.DataModel, version);
        (await _fixture.Api.GetSense(_entryId, _subsense))!.ParentSenseId.Should().BeNull();

        (await _fixture.DataModel.ReconcileModelVersions()).StoredVersion.Should().Be(version);

        var senses = (await _fixture.Api.GetEntry(_entryId))!.Senses;
        senses.Should().BeEquivalentTo(expected, options => options.WithStrictOrdering());
        senses.Select(s => (s.ParentSenseId, s.Gloss["en"])).Should().Equal((null, "parent"), (_parent, "edited"));
    }
}
