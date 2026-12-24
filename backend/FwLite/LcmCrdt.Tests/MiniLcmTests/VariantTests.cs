using LcmCrdt.Changes.Entries;

namespace LcmCrdt.Tests.MiniLcmTests;

public class VariantTests : VariantTestsBase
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
    public async Task CreateVariant_AgainAfterDelete_IsTheSameLinkWithoutItsOldTypes()
    {
        var link = Variant.FromEntries(_variantEntry, _mainEntry);
        var type = await Api.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } });
        var first = await Api.CreateVariant(link with { Types = [type.ToRef()], HideMinorEntry = true });
        await Api.DeleteVariant(first);

        var second = await Api.CreateVariant(link);

        second.Id.Should().Be(first.Id);
        second.HideMinorEntry.Should().BeFalse();
        second.Types.Should().BeEmpty();
    }

    [Fact]
    public async Task SubmitCreateVariant_SenseThatMoved_UsesItsEntry()
    {
        var other = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "other" } } });

        await Api.SubmitCreateVariant(Variant.FromEntries(_variantEntry, other, _mainSenseId1));
        await Api.SubmitCreateVariant(Variant.FromEntries(_variantEntry, other, _mainSenseId1));

        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Which.MainEntryId.Should().Be(_mainEntryId);
    }

    /// <summary>The row would break the foreign key and with it the whole sync</summary>
    [Fact]
    public async Task AddVariantChange_ToAnUnknownSense_IsDropped()
    {
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new AddVariantChange(_variantEntryId, _mainEntryId, Guid.NewGuid()));

        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BulkCreateEntries_AddsEachLinkOnce(bool variantFirst)
    {
        var type = await Api.CreateVariantType(new VariantType { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } });
        var main = new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "bulk main" } },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "bulk" } } }]
        };
        var variant = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "bulk variant" } } };
        var link = new Variant { VariantEntryId = variant.Id, MainEntryId = main.Id, MainSenseId = main.Senses[0].Id, Types = [type.ToRef()] };
        variant.VariantOf = [link];
        main.Variants = [link.Copy()];

        await Api.BulkCreateEntries((variantFirst ? new[] { variant, main } : [main, variant]).ToAsyncEnumerable());

        (await Api.GetEntry(variant.Id))!.VariantOf.Should().ContainSingle().Which.Types.Should().ContainSingle();
        (await Api.GetEntry(main.Id))!.Variants.Should().ContainSingle().Which.Key().Should().Be(link.Key());
    }
}
