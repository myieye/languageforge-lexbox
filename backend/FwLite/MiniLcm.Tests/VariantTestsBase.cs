using FluentValidation;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

public abstract class VariantTestsBase : MiniLcmTestBase
{
    protected readonly Guid _mainEntryId = Guid.NewGuid();
    protected readonly Guid _variantEntryId = Guid.NewGuid();
    protected readonly Guid _mainSenseId1 = Guid.NewGuid();
    protected readonly Guid _mainSenseId2 = Guid.NewGuid();
    protected Entry _mainEntry = null!;
    protected Entry _variantEntry = null!;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _mainEntry = await Api.CreateEntry(new()
        {
            Id = _mainEntryId,
            LexemeForm = { { "en", "main entry" } },
            Senses =
            [
                new Sense
                {
                    Id = _mainSenseId1,
                    Gloss = { { "en", "main sense 1" } }
                },
                new Sense
                {
                    Id = _mainSenseId2,
                    Gloss = { { "en", "main sense 2" } }
                }
            ]
        });
        // deliberately sense-less: FLEx's "Insert Variant" creates variant entries without senses
        _variantEntry = await Api.CreateEntry(new()
        {
            Id = _variantEntryId,
            LexemeForm = { { "en", "variant form" } }
        });
    }

    private async Task<VariantType> CreateVariantType(string name = "test type")
    {
        return await Api.CreateVariantType(new VariantType { Id = Guid.NewGuid(), Name = new() { { "en", name } } });
    }

    [Fact]
    public async Task CreateVariant_Works()
    {
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        variant.VariantEntryId.Should().Be(_variantEntryId);
        variant.MainEntryId.Should().Be(_mainEntryId);
        variant.MainSenseId.Should().BeNull();
        variant.VariantHeadword.Should().Be("variant form");
        variant.MainHeadword.Should().Be("main entry");
        variant.Types.Should().ContainSingle(t => t.Id == UnspecifiedVariantTypeId);
        variant.HideMinorEntry.Should().BeFalse();
        variant.Comment.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateVariant_WithSense_Works()
    {
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId1));
        variant.MainSenseId.Should().Be(_mainSenseId1);

        // a sense-targeted link still surfaces under the owning entry's Variants
        var mainEntry = await Api.GetEntry(_mainEntryId);
        mainEntry!.Variants.Should().ContainSingle(v => v.VariantEntryId == _variantEntryId && v.MainSenseId == _mainSenseId1);
    }

    [Fact]
    public async Task CreateVariant_WithTypesCommentAndHideMinorEntry_RoundTrips()
    {
        var type = await CreateVariantType();
        var input = Variant.FromEntries(_variantEntry, _mainEntry) with
        {
            Types = [type.ToRef()],
            HideMinorEntry = true,
            Comment = new() { { "en", new RichString("originally meant something else") } },
        };
        await Api.CreateVariant(input);

        var variantEntry = await Api.GetEntry(_variantEntryId);
        var link = variantEntry!.VariantOf.Should().ContainSingle().Subject;
        link.Types.Should().ContainSingle(t => t.Id == type.Id);
        link.HideMinorEntry.Should().BeTrue();
        link.Comment["en"].GetPlainText().Should().Be("originally meant something else");

        var mainEntry = await Api.GetEntry(_mainEntryId);
        var backLink = mainEntry!.Variants.Should().ContainSingle().Subject;
        backLink.Types.Should().ContainSingle(t => t.Id == type.Id);
        backLink.HideMinorEntry.Should().BeTrue();
        backLink.Comment["en"].GetPlainText().Should().Be("originally meant something else");
    }

    [Fact]
    public async Task VariantHeadwords_AreInTheFirstLanguageThatHasOne()
    {
        await Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "es", Name = "es", Abbreviation = "es", Font = "Arial" });
        var main = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { ["es"] = "only es" } });
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, main));
        await Api.CreateVariant(Variant.FromEntries(main, _mainEntry));

        var links = (await Api.GetEntry(main.Id))!;

        links.Variants.Should().ContainSingle().Which.MainHeadword.Should().Be("only es");
        links.VariantOf.Should().ContainSingle().Which.VariantHeadword.Should().Be("only es");
    }

    [Fact]
    public async Task VariantHeadwords_UpdateWhenReferencedEntriesChange()
    {
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));

        var beforeVariant = _variantEntry.Copy();
        _variantEntry.LexemeForm["en"] = "renamed variant";
        await Api.UpdateEntry(beforeVariant, _variantEntry);

        var mainEntry = (await Api.GetEntry(_mainEntryId))!;
        var beforeMain = mainEntry.Copy();
        mainEntry.LexemeForm["en"] = "renamed main";
        await Api.UpdateEntry(beforeMain, mainEntry);

        var link = (await Api.GetEntry(_mainEntryId))!.Variants.Should().ContainSingle().Subject;
        link.VariantHeadword.Should().Be("renamed variant");
        link.MainHeadword.Should().Be("renamed main");
    }

    [Fact]
    public async Task DeleteVariant_Works()
    {
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.DeleteVariant(variant);
        var entries = await Api.GetEntries().ToArrayAsync();
        var variantEntry = entries.Should().ContainSingle(e => e.Id == _variantEntryId).Subject;
        var mainEntry = entries.Should().ContainSingle(e => e.Id == _mainEntryId).Subject;
        variantEntry.VariantOf.Should().BeEmpty();
        mainEntry.Variants.Should().BeEmpty();
    }

    [Fact]
    public async Task GetEntries_Works()
    {
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        var entries = await Api.GetEntries().ToArrayAsync();
        var variantEntry = entries.Should().ContainSingle(e => e.Id == _variantEntryId).Subject;
        var mainEntry = entries.Should().ContainSingle(e => e.Id == _mainEntryId).Subject;
        variantEntry.VariantOf.Should().ContainSingle(v => v.MainEntryId == _mainEntryId);
        mainEntry.Variants.Should().ContainSingle(v => v.VariantEntryId == _variantEntryId);
    }

    [Fact]
    public async Task VariantEntryWithoutSenses_RoundTrips()
    {
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        var variantEntry = await Api.GetEntry(_variantEntryId);
        variantEntry.Should().NotBeNull();
        variantEntry!.Senses.Should().BeEmpty();
        variantEntry.VariantOf.Should().ContainSingle();
    }

    [Fact]
    public async Task CreateVariant_UsingTheSameLinkDoesNothing()
    {
        var variant1 = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        var variant2 = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        variant2.Should().BeEquivalentTo(variant1);
        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle();
    }

    [Fact]
    public async Task CreateVariant_UsingTheSameLinkWithSenseDoesNothing()
    {
        var variant1 = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId1));
        var variant2 = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId1));
        variant2.Should().BeEquivalentTo(variant1);
        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle();
    }

    [Fact]
    public async Task CreateVariant_RepeatingReturnedObject_IsIdempotent()
    {
        // Sync can be interrupted and replayed, so the exact same object (including its
        // internal entity ID) may be passed to CreateVariant again.
        var created = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        var again = await Api.CreateVariant(created);
        again.Should().BeEquivalentTo(created);
    }

    [Fact]
    public async Task CreateVariant_CanTargetMultipleSensesOfSameEntry()
    {
        var variant1 = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId1));
        variant1.MainSenseId.Should().Be(_mainSenseId1);
        var variant2 = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId2));
        variant2.MainSenseId.Should().Be(_mainSenseId2);

        // ensure our sync code can handle them too
        _variantEntry = (await Api.GetEntry(_variantEntryId))!;
        await Api.UpdateEntry(_variantEntry, _variantEntry);
        _mainEntry = (await Api.GetEntry(_mainEntryId))!;
        await Api.UpdateEntry(_mainEntry, _mainEntry);
    }

    [Fact]
    public async Task CreateVariant_ChangingPropertyAndCreatingAgain_CreatesBoth()
    {
        var newMainEntry = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "new main" } }
        });

        var input = Variant.FromEntries(_variantEntry, _mainEntry);
        var first = await Api.CreateVariant(input);
        first.MainEntryId.Should().Be(_mainEntryId);

        // Mutate a property on the same object and create again.
        // The sync diff does this when a property changes (remove + add).
        input.MainEntryId = newMainEntry.Id;
        var second = await Api.CreateVariant(input);
        second.MainEntryId.Should().Be(newMainEntry.Id);

        var entry = await Api.GetEntry(_variantEntryId);
        entry!.VariantOf.Should().HaveCount(2);
    }

    [Fact]
    public async Task CreateVariant_ThrowsOnSelfReference()
    {
        var act = async () => await Api.CreateVariant(Variant.FromEntries(_mainEntry, _mainEntry));
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task CreateVariant_ThrowsWhenSenseBelongsToADifferentEntry()
    {
        var otherEntry = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "other entry" } }
        });
        //_mainSenseId1 belongs to _mainEntry, not otherEntry
        var act = async () => await Api.CreateVariant(Variant.FromEntries(_variantEntry, otherEntry, _mainSenseId1));
        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task CreateVariant_AllowsChains()
    {
        // FLEx allows variant chains (a variant of a variant); we must too
        var entry3 = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "entry3" } }
        });
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.CreateVariant(Variant.FromEntries(entry3, _variantEntry));
        var middle = await Api.GetEntry(_variantEntryId);
        middle!.VariantOf.Should().ContainSingle(v => v.MainEntryId == _mainEntryId);
        middle.Variants.Should().ContainSingle(v => v.VariantEntryId == entry3.Id);
    }

    /// <summary>Users can't make any loop, also not one FieldWorks would take because it goes through a sense</summary>
    [Theory]
    [InlineData(2, false, false)]
    [InlineData(2, true, false)]
    [InlineData(2, false, true)]
    [InlineData(3, false, false)]
    [InlineData(3, true, false)]
    [InlineData(3, false, true)]
    public async Task ALinkThatClosesALoop_IsRefused(int length, bool throughSense, bool throughComponent)
    {
        var third = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "third" } } });
        var closing = length == 2 ? _mainEntry : third;
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, throughSense ? _mainSenseId1 : null));
        if (length == 3 && throughComponent) await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_mainEntry, third));
        else if (length == 3) await Api.CreateVariant(Variant.FromEntries(_mainEntry, third));

        await FluentActions.Awaiting(() => Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(closing, _variantEntry)))
            .Should().ThrowAsync<ValidationException>();
        await FluentActions.Awaiting(() => Api.CreateVariant(Variant.FromEntries(closing, _variantEntry)))
            .Should().ThrowAsync<ValidationException>();

        (await Api.GetEntry(_variantEntryId))!.Variants.Should().BeEmpty();
        (await Api.GetEntry(_variantEntryId))!.ComplexForms.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateEntry_InALoopThroughASense_OnlyRefusesNewLinks()
    {
        var third = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "third" } } });
        // the order FieldWorks accepts
        await Api.SubmitCreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId1));
        await Api.SubmitCreateVariant(Variant.FromEntries(_mainEntry, third));
        await Api.SubmitCreateVariant(Variant.FromEntries(third, _variantEntry));
        var before = (await Api.GetEntry(_variantEntryId))!;
        var edited = before.Copy();
        edited.LexemeForm["en"] = "edited";
        edited.VariantOf.Single().HideMinorEntry = true;

        var saved = await Api.UpdateEntry(before, edited);

        saved.LexemeForm["en"].Should().Be("edited");
        saved.VariantOf.Should().ContainSingle().Which.HideMinorEntry.Should().BeTrue();
        var after = saved.Copy();
        after.VariantOf.Add(Variant.FromEntries(saved, _mainEntry, _mainSenseId2));
        await Api.Invoking(api => api.UpdateEntry(saved, after)).Should().ThrowAsync<ValidationException>();
        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateEntry_SyncsVariantsFromBothSides(bool fromVariant)
    {
        var type = await CreateVariantType();
        var before = (await Api.GetEntry(fromVariant ? _variantEntryId : _mainEntryId))!;
        var after = before.Copy();
        (fromVariant ? after.VariantOf : after.Variants).Add(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId1));

        var added = await Api.UpdateEntry(before, after);
        var edited = added.Copy();
        var link = (fromVariant ? edited.VariantOf : edited.Variants).Should().ContainSingle().Subject;
        link.Types.Add(type.ToRef());
        edited = await Api.UpdateEntry(added, edited);

        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Which.Types.Should().ContainSingle(t => t.Id == type.Id);
        var without = edited.Copy();
        (without.VariantOf, without.Variants) = ([], []);
        await Api.UpdateEntry(edited, without);
        (await Api.GetEntry(_mainEntryId))!.Variants.Should().BeEmpty();
    }

    /// <summary>The entry's own id may be left out of its links. That must not look like another link</summary>
    [Fact]
    public async Task UpdateEntry_WithoutTheOwnIdInItsLinks_KeepsThem()
    {
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_variantEntry, _mainEntry, _mainSenseId1));
        foreach (var id in new[] { _variantEntryId, _mainEntryId })
        {
            var before = (await Api.GetEntry(id))!;
            var after = before.Copy();
            foreach (var link in after.VariantOf) link.VariantEntryId = Guid.Empty;
            foreach (var link in after.Variants) link.MainEntryId = Guid.Empty;
            foreach (var link in after.Components) link.ComplexFormEntryId = Guid.Empty;
            foreach (var link in after.ComplexForms) link.ComponentEntryId = Guid.Empty;

            await Api.UpdateEntry(before, after);

            var updated = (await Api.GetEntry(_variantEntryId))!;
            updated.VariantOf.Should().ContainSingle().Which.MainEntryId.Should().Be(_mainEntryId);
            updated.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(_mainEntryId);
        }
    }

    [Fact]
    public async Task CreateEntry_WithVariants_CreatesTheLinks()
    {
        var type = await CreateVariantType();
        var id = Guid.NewGuid();
        var senseId = Guid.NewGuid();
        var created = await Api.CreateEntry(new()
        {
            Id = id,
            LexemeForm = { { "en", "new" } },
            Senses = [new Sense { Id = senseId, Gloss = { { "en", "new" } } }],
            VariantOf = [new Variant { VariantEntryId = Guid.Empty, MainEntryId = _mainEntryId, MainSenseId = _mainSenseId2, Types = [type.ToRef()] }],
            Variants = [new Variant { VariantEntryId = _variantEntryId, MainEntryId = id, MainSenseId = senseId, HideMinorEntry = true }]
        });

        created.VariantOf.Should().ContainSingle().Which.Types.Should().ContainSingle(t => t.Id == type.Id);
        created.Variants.Should().ContainSingle().Which.HideMinorEntry.Should().BeTrue();
        (await Api.GetEntry(_mainEntryId))!.Variants.Should().ContainSingle().Which.Key().Should().Be((id, _mainEntryId, _mainSenseId2));
        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Which.Key().Should().Be((_variantEntryId, id, senseId));
    }

    [Fact]
    public async Task CreateEntry_WithoutLinks_LeavesVariantsOut()
    {
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "new" } } };
        entry.VariantOf = [Variant.FromEntries(entry, _mainEntry)];
        (await Api.CreateEntry(entry, CreateEntryOptions.ForSync)).VariantOf.Should().BeEmpty();
    }

    [Fact]
    public async Task Links_AreSortedByKey()
    {
        var other = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "other" } } });
        foreach (var (main, sense) in new[] { (_mainEntry, (Guid?)_mainSenseId2), (other, null), (_mainEntry, _mainSenseId1), (_mainEntry, null) })
            await Api.CreateVariant(Variant.FromEntries(_variantEntry, main, sense));

        var links = (await Api.GetEntry(_variantEntryId))!.VariantOf;
        links.Should().HaveCount(4).And.BeInAscendingOrder(Variant.VariantOfOrder);
        (await Api.GetEntry(_mainEntryId))!.Variants.Should().HaveCount(3).And.BeInAscendingOrder(Variant.VariantsOrder);
        (await Api.GetEntries().SingleAsync(e => e.Id == _variantEntryId)).VariantOf.Should().BeEquivalentTo(links, o => o.WithStrictOrdering());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletingAnEntryOrSense_DeletesOnlyItsLinks(bool deleteSense)
    {
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId1));
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId2));

        if (deleteSense) await Api.DeleteSense(_mainEntryId, _mainSenseId1);
        else await Api.DeleteEntry(_mainEntryId);

        (await Api.GetEntry(_variantEntryId))!.VariantOf.Select(v => v.MainSenseId)
            .Should().BeEquivalentTo(deleteSense ? [null, _mainSenseId2] : Array.Empty<Guid?>());
    }

    [Fact]
    public async Task ChangingALinkThatWasDeleted_DoesNothing()
    {
        var type = await CreateVariantType();
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [type.ToRef()] });
        await Api.DeleteVariant(variant);

        await Api.DeleteVariant(variant);
        await Api.SubmitUpdateVariant(variant, new UpdateObjectInput<Variant>().Set(v => v.HideMinorEntry, true));
        await Api.AddVariantType(variant, type.Id);
        await Api.RemoveVariantType(variant, type.Id);

        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateVariantType_WithAnIdThatExists_ReturnsTheExistingOne()
    {
        var type = await CreateVariantType("first");
        var again = await Api.CreateVariantType(type with { Name = new() { { "en", "second" } } });
        again.Name["en"].Should().Be("first");
        (await Api.GetVariantTypes().CountAsync(t => t.Id == type.Id)).Should().Be(1);
    }

    [Fact]
    public async Task DeleteVariantType_TakesItOffLinks()
    {
        var (deleted, kept) = (await CreateVariantType("deleted"), await CreateVariantType("kept"));
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [deleted.ToRef(), kept.ToRef()] });

        await Api.DeleteVariantType(deleted.Id);

        (await Api.GetVariantType(deleted.Id)).Should().BeNull();
        (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Which.Types.Select(t => t.Id).Should().Equal(kept.Id);
    }

    [Fact]
    public async Task CreateVariant_WorksWhenALinkWasDeletedWhichWouldCauseACycle()
    {
        var created = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.DeleteVariant(created);
        var act = async () => await Api.CreateVariant(Variant.FromEntries(_mainEntry, _variantEntry));
        await act.Should().NotThrowAsync("a link was deleted which was part of the cycle");
    }

    [Fact]
    public async Task UpdateVariant_SyncsTypesAndScalars()
    {
        var typeA = await CreateVariantType("type a");
        var typeB = await CreateVariantType("type b");
        var created = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [typeA.ToRef()] });

        var after = created.Copy();
        after.Types = [typeB.ToRef()];
        after.HideMinorEntry = true;
        after.Comment = new() { { "en", new RichString("now hidden") } };
        await Api.UpdateVariant(created, after);

        var link = (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Subject;
        link.Types.Should().ContainSingle(t => t.Id == typeB.Id);
        link.HideMinorEntry.Should().BeTrue();
        link.Comment["en"].GetPlainText().Should().Be("now hidden");
    }

    [Fact]
    public async Task AddVariantType_Works()
    {
        var type = await CreateVariantType();
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.AddVariantType(variant, type.Id);
        var link = (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Subject;
        link.Types.Should().ContainSingle(t => t.Id == type.Id);
    }

    [Fact]
    public async Task AddVariantType_IsIdempotent()
    {
        var type = await CreateVariantType();
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.AddVariantType(variant, type.Id);
        await Api.AddVariantType(variant, type.Id);
        var link = (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Subject;
        link.Types.Should().ContainSingle(t => t.Id == type.Id);
    }

    [Fact]
    public async Task AddVariantType_ToleratesAConcurrentlyDeletedType()
    {
        var type = await CreateVariantType();
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.DeleteVariantType(type.Id);

        await Api.AddVariantType(variant, type.Id);

        var link = (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Subject;
        link.Types.Should().NotContain(t => t.Id == type.Id);
    }

    [Fact]
    public async Task SubmitCreateVariant_DropsAConcurrentlyDeletedType()
    {
        var type = await CreateVariantType();
        await Api.DeleteVariantType(type.Id);

        await Api.SubmitCreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [type.ToRef()] });

        var link = (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Subject;
        link.Types.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveVariantType_Works()
    {
        var (type, otherType) = (await CreateVariantType(), await CreateVariantType("other type"));
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [type.ToRef(), otherType.ToRef()] });
        await Api.RemoveVariantType(variant, type.Id);
        var link = (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Subject;
        link.Types.Should().ContainSingle(t => t.Id == otherType.Id);
    }

    private static readonly Guid UnspecifiedVariantTypeId = new("3942addb-99fd-43e9-ab7d-99025ceb0d4e");

    private async Task<Guid[]> VariantTypeIds() =>
        [.. (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Subject.Types.Select(t => t.Id)];

    /// <summary>The way the editor saves</summary>
    private async Task EditInTheEditor(Func<Variant, Variant> edit, bool fromVariant = true)
    {
        var before = (await Api.GetEntry(fromVariant ? _variantEntryId : _mainEntryId))!;
        var after = before.Copy();
        after.VariantOf = [.. after.VariantOf.Select(edit)];
        after.Variants = [.. after.Variants.Select(edit)];
        await Api.UpdateEntry(before, after);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewLinkWithoutAType_IsUnspecified(bool fromVariant)
    {
        var before = fromVariant ? _variantEntry : _mainEntry;
        var after = before.Copy();
        (fromVariant ? after.VariantOf : after.Variants).Add(Variant.FromEntries(_variantEntry, _mainEntry));

        await Api.UpdateEntry(before, after);

        (await VariantTypeIds()).Should().Equal(UnspecifiedVariantTypeId);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ANewEntryWithALinkWithoutAType_IsUnspecified(bool isVariant, bool byAPerson)
    {
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "new" } } };
        if (isVariant) entry.VariantOf = [Variant.FromEntries(entry, _mainEntry)];
        else entry.Variants = [Variant.FromEntries(_variantEntry, entry)];

        // restoring an entry gives it back as it was
        await Api.CreateEntry(entry, byAPerson ? CreateEntryOptions.WithMainPublication : CreateEntryOptions.AsIs);

        var created = (await Api.GetEntry(entry.Id))!;
        created.VariantOf.Concat(created.Variants).Should().ContainSingle().Which.Types.Select(t => t.Id)
            .Should().Equal(byAPerson ? [UnspecifiedVariantTypeId] : Array.Empty<Guid>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemovingTheLastType_MakesAVariantUnspecified(bool fromVariant)
    {
        var type = await CreateVariantType();
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry, _mainSenseId1) with { Types = [type.ToRef()] });

        await EditInTheEditor(v => v with { Types = [] }, fromVariant);
        (await VariantTypeIds()).Should().Equal(UnspecifiedVariantTypeId);

        await EditInTheEditor(v => v with { Types = [] }, fromVariant);
        (await VariantTypeIds()).Should().Equal(UnspecifiedVariantTypeId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReplacingAType_LeavesOnlyTheNewOne(bool inOneStep)
    {
        var (typeA, typeB) = (await CreateVariantType("a"), await CreateVariantType("b"));
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [typeA.ToRef()] });

        if (!inOneStep) await EditInTheEditor(v => v with { Types = [] });
        await EditInTheEditor(v => v with { Types = [typeB.ToRef()] });

        (await VariantTypeIds()).Should().Equal(typeB.Id);
    }

    [Fact]
    public async Task TheFirstRealType_ReplacesUnspecified()
    {
        var type = await CreateVariantType();
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));

        await EditInTheEditor(v => v with { Types = [.. v.Types, type.ToRef()] });
        (await VariantTypeIds()).Should().Equal(type.Id);

        await EditInTheEditor(v => v with { Types = [.. v.Types, new VariantTypeRef { Id = UnspecifiedVariantTypeId }] });
        (await VariantTypeIds()).Should().BeEquivalentTo([type.Id, UnspecifiedVariantTypeId]);
    }

    [Fact]
    public async Task AddingALinkThatSomebodyElseAdded_KeepsItsType()
    {
        var type = await CreateVariantType();
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [type.ToRef()] });

        await Api.SubmitCreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));

        (await VariantTypeIds()).Should().Equal(type.Id);
    }

    [Fact]
    public async Task AnOldVariantWithoutAType_StaysAsItIs()
    {
        await BaseApi.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));

        await EditInTheEditor(v => v with { Comment = new() { { "en", new RichString("a comment") } } });

        (await VariantTypeIds()).Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveVariantType_WorksWhenTypeIsNotOnLink()
    {
        var variant = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));
        await Api.RemoveVariantType(variant, Guid.NewGuid());
    }

    [Fact]
    public async Task CreateVariant_PreservesTypesOrder()
    {
        var typeA = await CreateVariantType("type a");
        var typeB = await CreateVariantType("type b");
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [typeB.ToRef(), typeA.ToRef()] });

        var link = (await Api.GetEntry(_variantEntryId))!.VariantOf.Should().ContainSingle().Subject;
        link.Types.Select(t => t.Id).Should().Equal(typeB.Id, typeA.Id);
    }

    /// <summary>The types are a set. FieldWorks keeps an order, so it must not be touched</summary>
    [Fact]
    public async Task UpdateVariant_AddsAndRemovesTypesWithoutReordering()
    {
        var (a, b, c, d) = (await CreateVariantType("a"), await CreateVariantType("b"), await CreateVariantType("c"), await CreateVariantType("d"));
        var created = await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry) with { Types = [a.ToRef(), b.ToRef(), c.ToRef()] });

        var reordered = await Api.UpdateVariant(created, created with { Types = [c.ToRef(), b.ToRef(), a.ToRef()] });
        reordered.Types.Select(t => t.Id).Should().Equal(a.Id, b.Id, c.Id);

        var changed = await Api.UpdateVariant(reordered, reordered with { Types = [d.ToRef(), c.ToRef(), a.ToRef()] });
        changed.Types.Select(t => t.Id).Should().Equal(a.Id, c.Id, d.Id);
    }

    [Fact]
    public async Task CreateVariantType_Works()
    {
        var variantType = new VariantType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await Api.CreateVariantType(variantType);
        var types = await Api.GetVariantTypes().ToArrayAsync();
        types.Should().ContainSingle(t => t.Id == variantType.Id);
    }

    [Fact]
    public async Task UpdateVariantType_Works()
    {
        var variantType = new VariantType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await Api.CreateVariantType(variantType);
        var updatedVariantType = await Api.UpdateVariantType(variantType.Id, new UpdateObjectInput<VariantType>().Set(c => c.Name["en"], "updated"));
        updatedVariantType.Name["en"].Should().Be("updated");
    }

    [Fact]
    public async Task UpdateVariantTypeSync_Works()
    {
        var variantType = new VariantType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await Api.CreateVariantType(variantType);
        var afterVariantType = variantType with { Name = new() { { "en", "updated" } } };
        var actualVariantType = await Api.UpdateVariantType(variantType, afterVariantType);
        actualVariantType.Should().BeEquivalentTo(afterVariantType, options => options.Excluding(c => c.Id));
    }

    [Fact]
    public async Task EntryCanBeBothVariantAndComponent()
    {
        var complexFormEntry = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "complex form" } }
        });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexFormEntry, _variantEntry));
        await Api.CreateVariant(Variant.FromEntries(_variantEntry, _mainEntry));

        var entry = await Api.GetEntry(_variantEntryId);
        entry!.ComplexForms.Should().ContainSingle(c => c.ComplexFormEntryId == complexFormEntry.Id);
        entry.VariantOf.Should().ContainSingle(v => v.MainEntryId == _mainEntryId);
    }
}
