using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Everything that entries refer to is synced in both directions, and every change is counted:
/// FwHeadless sends nothing to FieldWorks users when a sync has 0 FwData changes.
/// </summary>
public class ListItemSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    public enum Kind { PartOfSpeech, Publication, SemanticDomain, ComplexFormType }

    private readonly Guid _id = Guid.NewGuid();
    private ProjectSnapshot _snapshot = null!;

    public async Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        _snapshot = await fixture.RegenerateAndGetSnapshot();
    }

    public Task DisposeAsync()
    {
        fixture.DeleteSyncSnapshot();
        return Task.CompletedTask;
    }

    private (IMiniLcmApi Edited, IMiniLcmApi Other) Sides(EntrySyncTestsBase.ApiType editedApi) =>
        editedApi is EntrySyncTestsBase.ApiType.Crdt ? (fixture.CrdtApi, fixture.FwDataApi) : (fixture.FwDataApi, fixture.CrdtApi);

    private async Task SyncOneChange(EntrySyncTestsBase.ApiType editedApi)
    {
        var expected = editedApi is EntrySyncTestsBase.ApiType.Crdt ? new SyncResult(0, 1) : new SyncResult(1, 0);
        (await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, _snapshot)).Should().Be(expected);
        _snapshot = await fixture.RegenerateAndGetSnapshot();
    }

    public static TheoryData<Kind, EntrySyncTestsBase.ApiType> KindsAndSides()
    {
        var data = new TheoryData<Kind, EntrySyncTestsBase.ApiType>();
        foreach (var kind in Enum.GetValues<Kind>())
        {
            data.Add(kind, EntrySyncTestsBase.ApiType.Crdt);
            data.Add(kind, EntrySyncTestsBase.ApiType.FwData);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(KindsAndSides))]
    public async Task AnItemThatIsAddedRenamedAndDeleted_IsSyncedAndCounted(Kind kind, EntrySyncTestsBase.ApiType editedApi)
    {
        var (edited, other) = Sides(editedApi);

        await Create(edited, kind, "New");
        await SyncOneChange(editedApi);
        (await GetName(other, kind)).Should().Be("New");

        await Rename(edited, kind, "Renamed");
        await SyncOneChange(editedApi);
        (await GetName(other, kind)).Should().Be("Renamed");

        await Delete(edited, kind);
        await SyncOneChange(editedApi);
        (await GetName(other, kind)).Should().BeNull();
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData)]
    public async Task AnEditOfAMorphType_IsSyncedAndCounted(EntrySyncTestsBase.ApiType editedApi)
    {
        var (edited, other) = Sides(editedApi);
        var before = await edited.GetMorphTypes().SingleAsync(m => m.Kind == MorphTypeKind.Suffix);
        var after = before.Copy();
        after.Name["en"] = $"suffix {_id}";

        await edited.UpdateMorphType(before, after);
        await SyncOneChange(editedApi);

        (await other.GetMorphType(before.Id))!.Name["en"].Should().Be(after.Name["en"]);
    }

    [Theory]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt, WritingSystemType.Vernacular)]
    [InlineData(EntrySyncTestsBase.ApiType.Crdt, WritingSystemType.Analysis)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData, WritingSystemType.Vernacular)]
    [InlineData(EntrySyncTestsBase.ApiType.FwData, WritingSystemType.Analysis)]
    public async Task AnEditOfAWritingSystem_IsSyncedAndCounted(EntrySyncTestsBase.ApiType editedApi, WritingSystemType type)
    {
        // a code of its own, because FieldWorks has one definition for both lists
        var wsId = new WritingSystemId(type == WritingSystemType.Vernacular ? "fr" : "de");
        var (edited, other) = Sides(editedApi);
        if (await edited.GetWritingSystem(wsId, type) is null)
        {
            await edited.CreateWritingSystem(new WritingSystem
            {
                Id = Guid.NewGuid(), Type = type, WsId = wsId, Name = wsId.Code, Abbreviation = wsId.Code, Font = "Arial"
            });
            await SyncOneChange(editedApi);
        }
        var before = (await edited.GetWritingSystem(wsId, type))!;

        await edited.UpdateWritingSystem(before, before with { Abbreviation = editedApi.ToString() });
        await SyncOneChange(editedApi);

        (await other.GetWritingSystem(wsId, type))!.Abbreviation.Should().Be(editedApi.ToString());
    }

    private async Task Create(IMiniLcmApi api, Kind kind, string name)
    {
        MultiString names = new() { ["en"] = name };
        switch (kind)
        {
            case Kind.PartOfSpeech: await api.CreatePartOfSpeech(new() { Id = _id, Name = names }); break;
            case Kind.Publication: await api.CreatePublication(new() { Id = _id, Name = names }); break;
            case Kind.SemanticDomain:
                await api.CreateSemanticDomain(new() { Id = _id, Name = names, Code = "9.9.9", Abbreviation = new() { ["en"] = "9.9.9" } }); break;
            case Kind.ComplexFormType: await api.CreateComplexFormType(new() { Id = _id, Name = names }); break;
        }
    }

    private async Task Rename(IMiniLcmApi api, Kind kind, string name)
    {
        switch (kind)
        {
            case Kind.PartOfSpeech: await api.UpdatePartOfSpeech(_id, new UpdateObjectInput<PartOfSpeech>().Set(p => p.Name["en"], name)); break;
            case Kind.Publication: await api.UpdatePublication(_id, new UpdateObjectInput<Publication>().Set(p => p.Name["en"], name)); break;
            case Kind.SemanticDomain: await api.UpdateSemanticDomain(_id, new UpdateObjectInput<SemanticDomain>().Set(d => d.Name["en"], name)); break;
            case Kind.ComplexFormType: await api.UpdateComplexFormType(_id, new UpdateObjectInput<ComplexFormType>().Set(t => t.Name["en"], name)); break;
        }
    }

    private async Task Delete(IMiniLcmApi api, Kind kind)
    {
        switch (kind)
        {
            case Kind.PartOfSpeech: await api.DeletePartOfSpeech(_id); break;
            case Kind.Publication: await api.DeletePublication(_id); break;
            case Kind.SemanticDomain: await api.DeleteSemanticDomain(_id); break;
            case Kind.ComplexFormType: await api.DeleteComplexFormType(_id); break;
        }
    }

    private async Task<string?> GetName(IMiniLcmApi api, Kind kind) => kind switch
    {
        Kind.PartOfSpeech => (await api.GetPartOfSpeech(_id))?.Name["en"],
        Kind.Publication => (await api.GetPublication(_id))?.Name["en"],
        Kind.SemanticDomain => (await api.GetSemanticDomain(_id))?.Name["en"],
        Kind.ComplexFormType => (await api.GetComplexFormType(_id))?.Name["en"],
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}
