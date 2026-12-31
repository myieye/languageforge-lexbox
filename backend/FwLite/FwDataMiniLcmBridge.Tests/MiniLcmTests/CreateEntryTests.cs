using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class CreateEntryTests(ProjectLoaderFixture fixture) : CreateEntryTestsBase
{
    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("create-entry-test", "en", "en"));
    }

    [Fact]
    public async Task CreateEntry_SetsMorphType()
    {
        var entry = await Api.CreateEntry(new Entry() { LexemeForm = { ["en"] = "test" } });
        var fwDataApi = (FwDataMiniLcmApi)BaseApi;
        var lexEntry = fwDataApi.EntriesRepository.GetObject(entry.Id);
        lexEntry.Should().NotBeNull();
        lexEntry.LexemeFormOA.MorphTypeRA.Should().NotBeNull();
        lexEntry.LexemeFormOA.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
        lexEntry.LexemeFormOA.MorphTypeRA.Name.UiString.Should().Be("stem");

        lexEntry.PrimaryMorphType.Should().NotBeNull();
        lexEntry.PrimaryMorphType.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
        lexEntry.PrimaryMorphType.Name.UiString.Should().Be("stem");
    }

    private static readonly CreateEntryOptions Restore = new(LeaveOutExistingParts: true);

    private static Sense SenseWithParts(string gloss) => new()
    {
        Id = Guid.NewGuid(),
        Gloss = { ["en"] = gloss },
        ExampleSentences = [NewExample(), NewExample()],
        Pictures = [new() { Id = Guid.NewGuid(), MediaUri = MediaUri.NotFound }, new() { Id = Guid.NewGuid(), MediaUri = MediaUri.NotFound }]
    };

    private static ExampleSentence NewExample() =>
        new() { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("example", "en") }, Translations = [new() { Id = Guid.NewGuid(), Text = { ["en"] = new RichString("translation", "en") } }] };

    [Fact]
    public async Task AddingADeletedEntryAgain_PutsSubsensesUnderTheirParents()
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [.. "1 1.1 1.1.1 1.2 2 2.1".Split(' ').Select(SenseWithParts)] });
        var fwDataApi = (FwDataMiniLcmApi)BaseApi;
        fwDataApi.Cache.DoUsingNewOrCurrentUOW("Nest", "Undo", () =>
        {
            var senses = entry.Senses.Select(s => fwDataApi.SenseRepository.GetObject(s.Id)).ToArray();
            senses[0].SensesOS.Add(senses[1]);
            senses[1].SensesOS.Add(senses[2]);
            senses[0].SensesOS.Add(senses[3]);
            senses[4].SensesOS.Add(senses[5]);
        });
        var known = (await Api.GetEntry(entry.Id))!;
        await Api.DeleteEntry(entry.Id);

        await Api.CreateEntry(known, Restore);

        (await Api.GetEntry(entry.Id))!.Senses.Select(s => (s.Id, s.ParentSenseId)).Should().Equal(known.Senses.Select(s => (s.Id, s.ParentSenseId)));
        known.Senses.Count(s => s.ParentSenseId is not null).Should().Be(4);
    }

    [Fact]
    public async Task AddingADeletedEntryAgain_LeavesPartsWhereTheyWereMoved()
    {
        var target = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" }, Senses = [SenseWithParts("target sense")] });
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [SenseWithParts("moves"), SenseWithParts("stays")] });
        var compound = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "compound" } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(compound, entry));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(compound, entry, entry.Senses[0].Id));
        var known = (await Api.GetEntry(entry.Id))!;
        var (moves, stays, targetSense) = (known.Senses[0], known.Senses[1], target.Senses[0]);
        await Api.MoveSense(target.Id, moves.Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.MoveExampleSentence(target.Id, targetSense.Id, stays.ExampleSentences[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.MovePicture(target.Id, targetSense.Id, stays.Pictures[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.DeleteEntry(entry.Id);
        var targetBefore = await Api.GetEntry(target.Id);
        // what the link says once the sense has moved
        var senseLink = (await Api.GetEntry(compound.Id))!.Components.Should().ContainSingle().Subject;

        var restored = await Api.CreateEntry(known, Restore);

        var sense = restored.Senses.Should().ContainSingle().Subject;
        sense.Id.Should().Be(stays.Id);
        sense.ExampleSentences.Should().ContainSingle().Which.Id.Should().Be(stays.ExampleSentences[1].Id);
        sense.Pictures.Should().ContainSingle().Which.Id.Should().Be(stays.Pictures[1].Id);
        (await Api.GetEntry(target.Id)).Should().BeEquivalentTo(targetBefore);
        (await Api.GetEntry(compound.Id))!.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId))
            .Should().BeEquivalentTo([(target.Id, senseLink.ComponentSenseId), (entry.Id, null)]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddingADeletedEntryAgain_LeavesOutARemovedLinkToASenseThatWasMoved(bool variant)
    {
        var target = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "target" } });
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [SenseWithParts("moves")] });
        var linked = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "linked" } });
        var senseId = entry.Senses[0].Id;
        if (variant) await Api.CreateVariant(Variant.FromEntries(linked, entry, senseId));
        else await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(linked, entry, senseId));
        var known = (await Api.GetEntry(entry.Id))!;
        known.Variants.Concat<object>(known.ComplexForms).Should().ContainSingle();
        await Api.MoveSense(target.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        var moved = (await Api.GetEntry(target.Id))!;
        if (variant) await Api.DeleteVariant(moved.Variants.Single());
        else await Api.DeleteComplexFormComponent(moved.ComplexForms.Single());
        await Api.DeleteEntry(entry.Id);

        await Api.CreateEntry(known, Restore);

        var linkedNow = (await Api.GetEntry(linked.Id))!;
        linkedNow.VariantOf.Should().BeEmpty();
        linkedNow.Components.Should().BeEmpty();
    }

    /// <summary>Two windows can do it at the same time</summary>
    [Fact]
    public async Task AddingADeletedEntryAgainTwice_ChangesNothingTheSecondTime()
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [SenseWithParts("sense")] });
        var known = (await Api.GetEntry(entry.Id))!;
        await Api.DeleteEntry(entry.Id);
        await Api.CreateEntry(known.Copy(), Restore);
        await Api.CreateSense(entry.Id, SenseWithParts("added since"));
        var before = (await Api.GetEntry(entry.Id))!;

        var again = await Api.CreateEntry(known, Restore);

        again.Should().BeEquivalentTo(before);
        before.Senses.Should().HaveCount(2);
    }

    [Fact]
    public async Task RestoringAnOldComplexForm_AddsNoType()
    {
        var component = await BaseApi.CreateEntry(new() { LexemeForm = { ["en"] = "component" } });
        var word = await BaseApi.CreateEntry(new() { LexemeForm = { ["en"] = "word" }, MorphType = MorphTypeKind.Root });
        await BaseApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, component));
        var before = (await Api.GetEntry(word.Id))!;

        await Api.DeleteEntry(word.Id);
        await Api.CreateEntry(before, Restore);

        (await Api.GetEntry(word.Id)).Should().BeEquivalentTo(before);
        before.ComplexFormTypes.Should().BeEmpty();
        before.MorphType.Should().Be(MorphTypeKind.Root);
    }
}
