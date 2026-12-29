using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Tests.Utils;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Exceptions;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Tests;

/// <summary>
/// A newer app creates a sense in a way that this version can't read, and links it as a component. The change that creates
/// the link can be read, so the link is there without its sense.
/// </summary>
public class LinkToUnreadableSenseTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly Guid _senseId = Guid.NewGuid();
    private Entry _complexForm = null!;
    private Entry _component = null!;
    private Commit _createsSense = null!;
    private Commit _createsLink = null!;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _complexForm = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "complex form" } });
        _component = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "component" } });
        var now = await ((ICrdtDbContext)_fixture.DbContext).Commits.MaxAsync(c => c.HybridDateTime.DateTime);
        _createsSense = Unreadable(SyncedCommit.Create(now.AddHours(1),
            new CreateSenseChange(new Sense { Id = _senseId, Gloss = { ["en"] = "gloss" } }, _component.Id)));
        _createsLink = SyncedCommit.Create(now.AddHours(2),
            new AddEntryComponentChange(Guid.NewGuid(), 1, _complexForm.Id, _component.Id, _senseId));
    }

    public async Task DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    private JsonSerializerOptions Options => _fixture.HarmonyConfig.JsonSerializerOptions;

    private Commit Unreadable(Commit commit)
    {
        var json = JsonSerializer.Serialize(commit, Options).Replace($"\"{nameof(CreateSenseChange)}\"", "\"ChangeFromTheFuture\"");
        var result = JsonSerializer.Deserialize<Commit>(json, Options)!;
        result.ChangeEntities.Single().Change.Should().BeOfType<OpaqueChange>();
        return result;
    }

    private Task Sync(params Commit[] commits) => ((ISyncable)_fixture.DataModel).AddRangeFromSync(commits);

    /// <summary>The next version can read the change, and builds everything again</summary>
    private async Task Update()
    {
        (await _fixture.DbContext.Database.ExecuteSqlAsync(
            $"UPDATE ChangeEntities SET \"Change\" = replace(\"Change\", 'ChangeFromTheFuture', 'CreateSenseChange') WHERE CommitId = {_createsSense.Id}")).Should().Be(1);
        await _fixture.DataModel.RegenerateSnapshots();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncsAndHasTheLinkAndItsSenseAfterTheUpdate(bool oneSync)
    {
        if (oneSync)
        {
            await Sync(_createsSense, _createsLink);
        }
        else
        {
            await Sync(_createsSense);
            await Sync(_createsLink);
        }

        var component = await _fixture.Api.GetEntry(_component.Id);
        component!.Senses.Should().BeEmpty();
        component.ComplexForms.Should().ContainSingle().Which.ComponentSenseId.Should().Be(_senseId);
        (await _fixture.Api.GetAllEntries().ToArrayAsync()).Should().HaveCount(2);

        await Update();

        component = await _fixture.Api.GetEntry(_component.Id);
        component!.Senses.Should().ContainSingle().Which.Id.Should().Be(_senseId);
        component.ComplexForms.Should().ContainSingle().Which.ComponentSenseId.Should().Be(_senseId);
        (await _fixture.Api.GetEntry(_complexForm.Id))!.Components.Should().ContainSingle().Which.ComponentSenseId.Should().Be(_senseId);
    }

    /// <summary>A variant link still has a foreign key for its sense, but it is stored as deleted until the sense is there</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AVariantLinkSyncsToo_AndIsThereAfterTheUpdate(bool oneSync)
    {
        var createsVariant = SyncedCommit.Create(_createsLink.HybridDateTime.DateTime,
            new AddVariantChange(Guid.NewGuid(), _complexForm.Id, _component.Id, _senseId));
        if (oneSync)
        {
            await Sync(_createsSense, createsVariant);
        }
        else
        {
            await Sync(_createsSense);
            await Sync(createsVariant);
        }

        (await _fixture.Api.GetEntry(_complexForm.Id))!.VariantOf.Should().BeEmpty();

        await Update();

        (await _fixture.Api.GetEntry(_complexForm.Id))!.VariantOf.Should().ContainSingle().Which.MainSenseId.Should().Be(_senseId);
        (await _fixture.Api.GetEntry(_component.Id))!.Variants.Should().ContainSingle();
    }

    [Fact]
    public async Task ASenseThatIsDeletedUnreadTakesTheLinkAlongAfterTheUpdate()
    {
        var deletesSense = SyncedCommit.Create(_createsLink.HybridDateTime.DateTime.AddHours(1), new DeleteChange<Sense>(_senseId));
        deletesSense.ChangeEntities.Single().AuthoredModelVersion = _fixture.HarmonyConfig.CurrentModelVersion + 1;
        await Sync(_createsSense, _createsLink, deletesSense);
        await Update();

        (await _fixture.Api.GetEntry(_component.Id))!.Senses.Should().BeEmpty();
        (await _fixture.Api.GetEntry(_complexForm.Id))!.Components.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingEitherEntryDeletesTheLink(bool deleteComponent)
    {
        await Sync(_createsSense, _createsLink);

        await _fixture.Api.DeleteEntry(deleteComponent ? _component.Id : _complexForm.Id);

        (await _fixture.DbContext.ComplexFormComponents.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task TheLinkCanBeDeletedAndMoved()
    {
        await Sync(_createsSense, _createsLink);
        var other = await _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "other" } });
        var otherLink = await _fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexForm, other));
        var link = (await _fixture.Api.GetEntry(_component.Id))!.ComplexForms.Single();

        await _fixture.Api.MoveComplexFormComponent(link, new(otherLink, null));
        (await _fixture.Api.GetEntry(_complexForm.Id))!.Components.Select(c => c.ComponentEntryId).Should().Equal(other.Id, _component.Id);

        await _fixture.Api.DeleteComplexFormComponent(link);
        (await _fixture.Api.GetEntry(_complexForm.Id))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(other.Id);
    }

    /// <summary>FieldWorks can't take such a link, so one that will never get its sense would stop every sync with it</summary>
    [Fact]
    public async Task TheAppCantLinkASenseThatNeverExisted()
    {
        var link = ComplexFormComponent.FromEntries(_complexForm, _component, _senseId);
        var create = () => _fixture.Api.CreateComplexFormComponent(link);
        await create.Should().ThrowAsync<NotFoundException>();
        var createEntry = () => _fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "new" }, Components = [link with { ComplexFormEntryId = Guid.Empty }] });
        await createEntry.Should().ThrowAsync<NotFoundException>();
        (await _fixture.DbContext.ComplexFormComponents.AnyAsync()).Should().BeFalse();
    }

    /// <summary>
    /// A sync with FieldWorks does this when FW Lite has deleted the word meanwhile, and FieldWorks has a new sense in it with a link.
    /// Refusing the link would stop every sync.
    /// </summary>
    [Fact]
    public async Task ANewSenseInADeletedEntryCanStillBeLinked()
    {
        await _fixture.Api.DeleteEntry(_component.Id);
        await _fixture.Api.SubmitCreateSense(_component.Id, new Sense { Id = _senseId, Gloss = { ["en"] = "gloss" } });

        await _fixture.Api.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexForm, _component, _senseId));

        (await _fixture.Api.GetEntry(_complexForm.Id))!.Components.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEntryCanBeCreatedWithALinkToItsOwnNewSense()
    {
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "new" }, Senses = [new Sense { Id = _senseId, Gloss = { ["en"] = "gloss" } }] };
        entry.ComplexForms.Add(ComplexFormComponent.FromEntries(_complexForm, entry, _senseId));

        await _fixture.Api.CreateEntry(entry);

        (await _fixture.Api.GetEntry(_complexForm.Id))!.Components.Should().ContainSingle().Which.ComponentSenseId.Should().Be(_senseId);
    }
}
