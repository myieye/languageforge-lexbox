using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Objects;

namespace LcmCrdt.Tests.MiniLcmTests;

public class ComplexFormComponentTests : ComplexFormComponentTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        return _fixture.Api;
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task Create_ChangingProperty_ProducesNewEntityId()
    {
        // When the sync diff detects a property change (e.g. ComponentEntryId), it does
        // remove + add. The "add" reuses the same input object with the old entity ID.
        // CreateComplexFormComponent always generates a new entity ID, so both components
        // get distinct Harmony entities and nothing is silently lost.
        var newComponentEntry = await Api.CreateEntry(new()
        {
            LexemeForm = { { "en", "New Component" } }
        });

        var input = ComplexFormComponent.FromEntries(
            (await Api.GetEntry(_complexFormEntryId))!,
            (await Api.GetEntry(_componentEntryId))!);
        var first = await Api.CreateComplexFormComponent(input);

        input.ComponentEntryId = newComponentEntry.Id;
        var second = await Api.CreateComplexFormComponent(input);

        second.Id.Should().NotBe(first.Id);
    }

    [Fact]
    public async Task Create_AlwaysAssignsNewEntityId()
    {
        // A "normal" create also replaces the provided ID — the caller's entity ID is
        // never used. This matches FwData behavior (which ignores the ID entirely) and
        // prevents Harmony duplicate-ID pitfalls during sync.
        var input = ComplexFormComponent.FromEntries(
            (await Api.GetEntry(_complexFormEntryId))!,
            (await Api.GetEntry(_componentEntryId))!);
        var providedId = input.Id;

        var created = await Api.CreateComplexFormComponent(input);

        created.MaybeId.Should().NotBeNull();
        created.Id.Should().NotBe(providedId);
    }

    [Fact]
    public async Task SubmittedComponentThatIsDropped_LeavesTheEntryUnchanged()
    {
        var root = await Api.CreateEntry(new() { LexemeForm = { { "en", "root" } }, MorphType = MorphTypeKind.Root });
        var parent = await Api.CreateEntry(new() { LexemeForm = { { "en", "parent" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(parent, root));
        var defaults = new MiniLcm.Wrappers.MiniLcmApiComplexFormDefaultsWrapper(BaseApi);

        // a loop, which the CRDT drops instead of throwing
        await defaults.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(root, parent));

        var entry = await Api.GetEntry(root.Id);
        entry!.Components.Should().BeEmpty();
        entry.ComplexFormTypes.Should().BeEmpty();
        entry.MorphType.Should().Be(MorphTypeKind.Root);
    }

    [Fact]
    public async Task TwoPeopleAddTheFirstComponentOffline_TheWordGetsOneType()
    {
        var typeId = MiniLcm.Wrappers.MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId;
        var type = await Api.CreateComplexFormType(new() { Id = typeId, Name = new() { { "en", "Unspecified Complex Form" } } });
        var root = await Api.CreateEntry(new() { LexemeForm = { { "en", "root" } }, MorphType = MorphTypeKind.Root });
        var mine = await Api.CreateEntry(new() { LexemeForm = { { "en", "mine" } } });
        var theirs = await Api.CreateEntry(new() { LexemeForm = { { "en", "theirs" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(root, mine));

        // what the other device recorded while it didn't know about mine
        await _fixture.DataModel.AddChanges(Guid.NewGuid(), [
            new AddEntryComponentChange(ComplexFormComponent.FromEntries(root, theirs)),
            new AddComplexFormTypeChange(root.Id, type),
            .. new UpdateObjectInput<Entry>().Set(e => e.MorphType, MorphTypeKind.Stem).Patch.ToChanges(root.Id),
        ]);

        var entry = await Api.GetEntry(root.Id);
        entry!.Components.Select(c => c.ComponentEntryId).Should().BeEquivalentTo([mine.Id, theirs.Id]);
        entry.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(typeId);
        entry.MorphType.Should().Be(MorphTypeKind.Stem);
    }

    /// <summary>A known limit: someone has to remove the unspecified type. In FLEx both would stay as well, each on a reference of its own.</summary>
    [Fact]
    public async Task OnePersonAddsTheFirstComponentAndAnotherATypeOffline_BothTypesStay()
    {
        var unspecified = await Api.CreateComplexFormType(new()
        {
            Id = MiniLcm.Wrappers.MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId, Name = new() { { "en", "Unspecified Complex Form" } }
        });
        var compound = await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "compound" } } });
        var word = await Api.CreateEntry(new() { LexemeForm = { { "en", "word" } } });
        var component = await Api.CreateEntry(new() { LexemeForm = { { "en", "component" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, component));

        await _fixture.DataModel.AddChange(Guid.NewGuid(), new AddComplexFormTypeChange(word.Id, compound));

        (await Api.GetEntry(word.Id))!.ComplexFormTypes.Select(t => t.Id).Should().BeEquivalentTo([unspecified.Id, compound.Id]);
    }
}
