using FluentAssertions.Execution;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

public abstract class ComplexFormComponentTestsBase : MiniLcmTestBase
{
    protected readonly Guid _complexFormEntryId = Guid.NewGuid();
    protected readonly Guid _componentEntryId = Guid.NewGuid();
    protected readonly Guid _componentSenseId1 = Guid.NewGuid();
    protected readonly Guid _componentSenseId2 = Guid.NewGuid();
    private Entry _complexFormEntry = null!;
    private Entry _componentEntry = null!;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _complexFormEntry = await Api.CreateEntry(new()
        {
            Id = _complexFormEntryId,
            LexemeForm = { { "en", "complex form" } }
        });
        _componentEntry = await Api.CreateEntry(new()
        {
            Id = _componentEntryId,
            LexemeForm = { { "en", "component" } },
            Senses =
            [
                new Sense
                {
                    Id = _componentSenseId1,
                    Gloss = { { "en", "component sense 1" } }
                },
                new Sense
                {
                    Id = _componentSenseId2,
                    Gloss = { { "en", "component sense 2" } }
                }
            ]
        });
    }

    [Fact]
    public async Task CreateComplexFormComponent_Works()
    {
        var component = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        component.ComplexFormEntryId.Should().Be(_complexFormEntryId);
        component.ComponentEntryId.Should().Be(_componentEntryId);
        component.ComponentSenseId.Should().BeNull();
        component.ComplexFormHeadword.Should().Be("complex form");
        component.ComponentHeadword.Should().Be("component");
    }

    private async Task<Entry> CreateOtherEntry() =>
        await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "other" } } });

    private ComplexFormComponent SenseLinkedToWrongEntry(Entry wrongEntry) => new()
    {
        Id = Guid.NewGuid(),
        ComplexFormEntryId = _complexFormEntryId,
        ComponentEntryId = wrongEntry.Id,
        ComponentSenseId = _componentSenseId1,
    };

    [Fact]
    public async Task CreateComplexFormComponent_SenseFromAnotherEntry_Throws()
    {
        var other = await CreateOtherEntry();

        var act = () => Api.CreateComplexFormComponent(SenseLinkedToWrongEntry(other));

        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetEntry(_complexFormEntryId))!.Components.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateEntry_AddingComponentWithSenseFromAnotherEntry_Throws()
    {
        var other = await CreateOtherEntry();
        var before = (await Api.GetEntry(_complexFormEntryId))!;
        var after = before.Copy();
        after.Components.Add(SenseLinkedToWrongEntry(other));

        var act = () => Api.UpdateEntry(before, after);

        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetEntry(_complexFormEntryId))!.Components.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateEntry_WithComponentSenseFromAnotherEntry_Throws()
    {
        var other = await CreateOtherEntry();
        var entryId = Guid.NewGuid();
        var component = SenseLinkedToWrongEntry(other);
        component.ComplexFormEntryId = entryId;

        var act = () => Api.CreateEntry(new()
        {
            Id = entryId,
            LexemeForm = { { "en", "new complex form" } },
            Components = [component]
        });

        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetEntry(entryId)).Should().BeNull();
    }

    [Fact]
    public async Task CreateEntry_WithoutComponents_IgnoresAComponentSenseFromAnotherEntry()
    {
        var other = await CreateOtherEntry();
        var entryId = Guid.NewGuid();
        var component = SenseLinkedToWrongEntry(other);
        component.ComplexFormEntryId = entryId;

        var created = await Api.CreateEntry(new()
        {
            Id = entryId,
            LexemeForm = { { "en", "new complex form" } },
            Components = [component]
        }, CreateEntryOptions.ForSync);

        created.Components.Should().BeEmpty();
    }

    [Fact]
    public async Task SubmitCreateComplexFormComponent_SenseFromAnotherEntry_LinksTheSensesEntry()
    {
        var other = await CreateOtherEntry();

        var link = SenseLinkedToWrongEntry(other);
        await Api.SubmitCreateComplexFormComponent(link);

        link.ComponentEntryId.Should().Be(other.Id, "a sync still needs the caller's object as it was");
        var component = (await Api.GetEntry(_complexFormEntryId))!.Components.Should().ContainSingle().Subject;
        component.ComponentEntryId.Should().Be(_componentEntryId);
        component.ComponentSenseId.Should().Be(_componentSenseId1);
        component.ComponentHeadword.Should().Be("component");
        (await Api.GetEntry(other.Id))!.ComplexForms.Should().BeEmpty();
    }

    // "aa" comes first in the alphabet, "es" in the list
    [Theory]
    [InlineData("en", "", "en", "-en")]
    [InlineData("es", "", "es", "-es")]
    [InlineData("aa es", "", "es", "-es")]
    [InlineData("en", "es", "en", "-en")]
    [InlineData("es", "en", "en", "en")]
    [InlineData("es", "aa", "es", "-es")]
    [InlineData("aa en-Zxxx-x-audio", "", "aa", "-aa")]
    public async Task ComplexFormComponentHeadwords_AreInTheFirstLanguageThatHasOne(string lexemeForms, string citationForms, string stem, string suffix)
    {
        foreach (var ws in new[] { "en-Zxxx-x-audio", "es", "aa" })
        {
            await Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = ws, Name = ws, Abbreviation = ws, Font = "Arial" });
        }
        MultiString Texts(string writingSystems)
        {
            var texts = new MultiString();
            // a recording that isn't there: FieldWorks projects leave it out
            foreach (var ws in writingSystems.Split(' ', StringSplitOptions.RemoveEmptyEntries)) texts[ws] = ws.EndsWith("audio") ? MediaUri.NotFound.ToString() : ws;
            return texts;
        }
        Entry NewWord(MorphTypeKind morphType) => new()
        {
            Id = Guid.NewGuid(), LexemeForm = Texts(lexemeForms), CitationForm = Texts(citationForms), MorphType = morphType,
        };
        var complexForm = await Api.CreateEntry(NewWord(MorphTypeKind.Stem));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, await Api.CreateEntry(NewWord(MorphTypeKind.Suffix))));

        var link = (await Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;

        link.ComplexFormHeadword.Should().Be(stem);
        link.ComponentHeadword.Should().Be(suffix);
    }

    [Theory]
    [InlineData('\t')]
    [InlineData('\u00A0')]
    [InlineData('\u200B')]
    [InlineData('\u200E')]
    [InlineData('\u200F')]
    [InlineData('\u3000')]
    [InlineData('\uFEFF')]
    public async Task ComplexFormComponentHeadwords_HaveNoInvisibleEnds(char invisible)
    {
        await Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "es", Name = "es", Abbreviation = "es", Font = "Arial" });
        var word = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", $"{invisible}a{invisible}b {invisible}" } } });
        var onlyInvisible = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", $"{invisible}" }, { "es", "es" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, onlyInvisible));

        var link = (await Api.GetEntry(word.Id))!.Components.Should().ContainSingle().Subject;

        link.ComplexFormHeadword.Should().Be($"a{invisible}b");
        link.ComponentHeadword.Should().Be("es");
    }

    [Fact]
    public async Task ComplexFormComponentHeadwords_FollowTextsAndTheOrderOfLanguages()
    {
        await Api.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = "es", Name = "es", Abbreviation = "es", Font = "Arial" });
        var word = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "es", "es" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, word));
        (await Name()).Should().Be("es");

        await SetText("en", "en");
        (await Name()).Should().Be("en");

        await SetText("en", " ");
        (await Name()).Should().Be("es");

        await SetText("en", "en");
        await Api.MoveWritingSystem("es", WritingSystemType.Vernacular, new(null, "en"));
        (await Name()).Should().Be("es");

        async Task<string?> Name() => (await Api.GetEntry(_complexFormEntryId))!.Components.Should().ContainSingle().Subject.ComponentHeadword;
        async Task SetText(WritingSystemId ws, string text)
        {
            var before = (await Api.GetEntry(word.Id))!;
            var after = before.Copy();
            after.LexemeForm[ws] = text;
            await Api.UpdateEntry(before, after);
        }
    }

    [Fact]
    public async Task ComplexFormComponentHeadwords_UpdateWhenReferencedEntriesChange()
    {
        // a suffix component so the headword carries a morph token ("-s"), not just the bare form
        var suffix = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "s" } },
            MorphType = MorphTypeKind.Suffix,
        });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, suffix));

        var component = (await Api.GetEntry(_complexFormEntryId))!.Components.Should().ContainSingle().Subject;
        component.ComponentHeadword.Should().Be("-s");
        component.ComplexFormHeadword.Should().Be("complex form");

        var beforeSuffix = suffix.Copy();
        suffix.LexemeForm["en"] = "es";
        await Api.UpdateEntry(beforeSuffix, suffix);

        var complexFormEntry = (await Api.GetEntry(_complexFormEntryId))!;
        var beforeComplexForm = complexFormEntry.Copy();
        complexFormEntry.LexemeForm["en"] = "renamed complex form";
        await Api.UpdateEntry(beforeComplexForm, complexFormEntry);

        // headwords are recomputed from the referenced entries on read (with morph tokens), not stored on the component
        var updated = (await Api.GetEntry(_complexFormEntryId))!.Components.Should().ContainSingle().Subject;
        updated.ComponentHeadword.Should().Be("-es");
        updated.ComplexFormHeadword.Should().Be("renamed complex form");
    }

    [Fact]
    public async Task RemoveComplexFormComponent_Works()
    {
        var component = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        component.ComplexFormEntryId.Should().Be(_complexFormEntryId);
        component.ComponentEntryId.Should().Be(_componentEntryId);
        await Api.DeleteComplexFormComponent(component);
        var entries = await Api.GetEntries().ToArrayAsync();
        var complexFormEntry = entries.Should().ContainSingle(e => e.Id == _complexFormEntryId).Subject;
        var componentEntry = entries.Should().ContainSingle(e => e.Id == _componentEntryId).Subject;
        complexFormEntry.Components.Should().BeEmpty();
        componentEntry.ComplexForms.Should().BeEmpty();
    }

    [Fact]
    public async Task ComplexForms_SortAlphabeticallyAcrossEntryAndSenseComponents()
    {
        var apple = await Api.CreateEntry(new() { LexemeForm = { { "en", "apple" } } });
        var zebra = await Api.CreateEntry(new() { LexemeForm = { { "en", "zebra" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(zebra, _componentEntry));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(apple, _componentEntry, _componentSenseId1));

        var entry = await Api.GetEntry(_componentEntryId);

        entry!.ComplexForms.Select(c => c.ComplexFormHeadword).Should().Equal("apple", "zebra");
    }

    [Fact]
    public async Task ComplexForms_OneComplexFormUsingSeveralParts_SortsEntryFirstThenSenseOrder()
    {
        // sense ids in the opposite order to the senses, so sorting by id would fail
        Guid[] senseIds = [Guid.NewGuid(), Guid.NewGuid()];
        Array.Sort(senseIds);
        var component = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "multi-part component" } },
            Senses =
            [
                new Sense { Id = senseIds[1], Gloss = { { "en", "first" } } },
                new Sense { Id = senseIds[0], Gloss = { { "en", "second" } } },
            ]
        });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, component, senseIds[0]));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, component, senseIds[1]));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, component));

        var entry = await Api.GetEntry(component.Id);

        entry!.ComplexForms.Select(c => c.ComponentSenseId).Should().Equal(null, senseIds[1], senseIds[0]);
    }

    [Fact]
    public async Task GetEntries_Works()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var entries = await Api.GetEntries().ToArrayAsync();
        var complexFormEntry = entries.Should().ContainSingle(e => e.Id == _complexFormEntryId).Subject;
        var componentEntry = entries.Should().ContainSingle(e => e.Id == _componentEntryId).Subject;
        complexFormEntry.Components.Should().ContainSingle(r => r.ComponentEntryId == _componentEntryId);
        componentEntry.ComplexForms.Should().ContainSingle(r => r.ComplexFormEntryId == _complexFormEntryId);
    }

    [Fact]
    public async Task CreateComplexFormComponent_UsingTheSameComponentWithNullSenseDoesNothing()
    {
        var component1 = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var component2 = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        component2.Should().BeEquivalentTo(component1);
    }

    [Fact]
    public async Task CreateComplexFormComponent_ReplayingReturnedObject_IsIdempotent()
    {
        // Sync can be interrupted and replayed, so the exact same object (including its
        // internal entity ID) may be passed to CreateComplexFormComponent again.
        var created = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var again = await Api.CreateComplexFormComponent(created);
        again.Should().BeEquivalentTo(created);
    }

    [Fact]
    public async Task CreateComplexFormComponent_BetweenWithNoAnchors_DoesNotReorderExisting()
    {
        // Sync can revisit the same CFC with (null, null) — once via SyncComplexForms,
        // again via SyncComplexFormComponents. The second call must not reorder.
        var first = await Api.CreateComplexFormComponent(
            ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var second = await Api.CreateComplexFormComponent(
            ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry),
            new BetweenPosition<ComplexFormComponent>(null, null));

        second.Order.Should().Be(first.Order);
        var entry = await Api.GetEntry(_complexFormEntryId);
        entry!.Components.Should().ContainSingle().Which.Order.Should().Be(first.Order);
    }

    [Fact]
    public async Task CreateComplexFormComponent_UsingTheSameComponentWithSenseDoesNothing()
    {
        var component1 = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        var component2 = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        component2.Should().BeEquivalentTo(component1);
    }

    [Fact]
    public async Task CreateComplexFormComponent_WorksWithSense()
    {
        var component = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        component.ComplexFormEntryId.Should().Be(_complexFormEntryId);
        component.ComponentEntryId.Should().Be(_componentEntryId);
        component.ComponentSenseId.Should().Be(_componentSenseId1);
        component.ComplexFormHeadword.Should().Be("complex form");
        component.ComponentHeadword.Should().Be("component");
    }

    [Fact]
    public async Task DeleteSense_RemovesOnlyTheComplexFormLinksToThatSense()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId2));

        await Api.DeleteSense(_componentEntryId, _componentSenseId1);

        var component = await Api.GetEntry(_componentEntryId);
        component.Should().NotBeNull();
        component.ComplexForms.Select(c => c.ComponentSenseId).Should().BeEquivalentTo(new Guid?[] {null, _componentSenseId2});
        var complexForm = await Api.GetEntry(_complexFormEntryId);
        complexForm.Should().NotBeNull();
        complexForm.Components.Select(c => c.ComponentSenseId).Should().BeEquivalentTo(new Guid?[] {null, _componentSenseId2});
    }

    [Fact]
    public async Task MoveSense_ToAnotherEntry_MovesTheComplexFormLinksToIt()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        var newEntry = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "new entry" } } });

        await Api.MoveSense(newEntry.Id, _componentSenseId1, new BetweenPosition(null, null), MoveKind.Reparent);

        var complexForm = await Api.GetEntry(_complexFormEntryId);
        var component = complexForm!.Components.Should().ContainSingle().Subject;
        component.ComponentEntryId.Should().Be(newEntry.Id);
        component.ComponentSenseId.Should().Be(_componentSenseId1);
        (await Api.GetEntry(_componentEntryId))!.ComplexForms.Should().BeEmpty();
        (await Api.GetEntry(newEntry.Id))!.ComplexForms.Should().ContainSingle().Which.ComponentSenseId.Should().Be(_componentSenseId1);
    }

    /// <summary>Neither api shows such a link, but both keep it</summary>
    [Fact]
    public async Task MoveSense_IntoTheComplexFormThatLinksIt_HidesTheLinkUntilTheSenseMovesOut()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));

        await Api.MoveSense(_complexFormEntryId, _componentSenseId1, new BetweenPosition(null, null), MoveKind.Reparent);

        var complexForm = (await Api.GetEntry(_complexFormEntryId))!;
        complexForm.Components.Should().BeEmpty();
        complexForm.ComplexForms.Should().BeEmpty();
        // a link to itself would be refused here
        var edited = complexForm with { CitationForm = new() { { "en", "edited" } } };
        (await Api.UpdateEntry(complexForm, edited)).CitationForm["en"].Should().Be("edited");

        await Api.MoveSense(_componentEntryId, _componentSenseId1, new BetweenPosition(null, null), MoveKind.Reparent);

        var component = (await Api.GetEntry(_complexFormEntryId))!.Components.Should().ContainSingle().Subject;
        (component.ComponentEntryId, component.ComponentSenseId).Should().Be((_componentEntryId, _componentSenseId1));
    }

    [Fact]
    public async Task UpdateEntry_ReorderedComplexFormsChangeNothing()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        var before = await Api.GetEntry(_componentEntryId);
        before.Should().NotBeNull();
        var after = before.Copy();
        after.ComplexForms = [.. after.ComplexForms.AsEnumerable().Reverse()];

        await Api.UpdateEntry(before, after);

        var updated = await Api.GetEntry(_componentEntryId);
        updated.Should().NotBeNull();
        updated.ComplexForms.Should().BeEquivalentTo(before.ComplexForms);
    }

    [Fact]
    public async Task CreateComplexFormComponent_CanCreateMultipleComponentSenses()
    {
        var component1 = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        component1.ComplexFormEntryId.Should().Be(_complexFormEntryId);
        component1.ComponentEntryId.Should().Be(_componentEntryId);
        component1.ComponentSenseId.Should().Be(_componentSenseId1);

        var component2 = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId2));
        component2.ComplexFormEntryId.Should().Be(_complexFormEntryId);
        component2.ComponentEntryId.Should().Be(_componentEntryId);
        component2.ComponentSenseId.Should().Be(_componentSenseId2);

        // ensure our sync code can handle them too
        _complexFormEntry = (await Api.GetEntry(_complexFormEntryId))!;
        await Api.UpdateEntry(_complexFormEntry, _complexFormEntry);
        _componentEntry = (await Api.GetEntry(_componentEntryId))!;
        await Api.UpdateEntry(_componentEntry, _componentEntry);
    }

    [Fact]
    public async Task CreateComplexFormComponent_ChangingPropertyAndCreatingAgain_CreatesBoth()
    {
        var newComponentEntry = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "new component" } }
        });

        var input = ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry);
        var first = await Api.CreateComplexFormComponent(input);
        first.ComponentEntryId.Should().Be(_componentEntryId);

        // Mutate a property on the same object and create again.
        // The sync diff does this when a property changes (remove + add).
        input.ComponentEntryId = newComponentEntry.Id;
        var second = await Api.CreateComplexFormComponent(input);
        second.ComponentEntryId.Should().Be(newComponentEntry.Id);

        var entry = await Api.GetEntry(_complexFormEntryId);
        entry!.Components.Should().HaveCount(2);
    }

    [Fact]
    public async Task CreateComplexFormComponent_WithBetweenComponentsLackingIds_PositionsCorrectly()
    {
        // Components from LibLCM don't carry CRDT entity IDs (MaybeId == null).
        // BetweenPosition anchors are resolved by property lookup, not by entity ID.
        var componentB = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "Component B" } }
        });
        var componentC = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "Component C" } }
        });

        await Api.CreateComplexFormComponent(
            ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        await Api.CreateComplexFormComponent(
            ComplexFormComponent.FromEntries(_complexFormEntry, componentB));

        // Anchors without entity IDs — as they'd arrive from LibLCM.
        var anchorBefore = new ComplexFormComponent
        {
            ComplexFormEntryId = _complexFormEntryId,
            ComponentEntryId = _componentEntryId,
        };
        var anchorAfter = new ComplexFormComponent
        {
            ComplexFormEntryId = _complexFormEntryId,
            ComponentEntryId = componentB.Id,
        };
        anchorBefore.MaybeId.Should().BeNull();

        await Api.CreateComplexFormComponent(
            ComplexFormComponent.FromEntries(_complexFormEntry, componentC),
            new BetweenPosition<ComplexFormComponent>(anchorBefore, anchorAfter));

        // Order is [MiniLcmInternal], so verify the observable sequence instead.
        var entry = await Api.GetEntry(_complexFormEntryId);
        var componentIds = entry!.Components.Select(c => c.ComponentEntryId).ToList();
        componentIds.Should().Equal(_componentEntryId, componentC.Id, componentB.Id);
    }

    [Fact]
    public async Task CreateComplexFormComponent_ThrowsWhenMakingASimpleReferenceCycle()
    {
        var act = async () => await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_componentEntry, _componentEntry));
        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
    }

    [Fact]
    public async Task CreateComplexFormComponent_ThrowsWhenUsingASenseOfItself()
    {
        var act = async () => await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_componentEntry, _componentEntry, _componentSenseId1));
        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
    }

    [Fact]
    public async Task CreateComplexFormComponent_CanUseAnEntryAndOneOfItsSenses()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));

        var complexForm = await Api.GetEntry(_complexFormEntryId);
        complexForm!.Components.Select(c => c.ComponentSenseId).Should().BeEquivalentTo([null, (Guid?)_componentSenseId1]);
    }

    [Fact]
    public async Task CreateComplexFormComponent_ThrowsWhenMakingA2LayerReferenceCycle()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var act = async () => await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_componentEntry, _complexFormEntry));
        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
    }

    [Fact]
    public async Task CreateComplexFormComponent_ThrowsWhenMakingA3LayerReferenceCycle()
    {
        var entry3 = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "entry3" } }
        });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, entry3));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry3, _componentEntry));
        var act = async () => await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_componentEntry, _complexFormEntry));
        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
    }

    [Fact]
    public async Task CreateComplexFormComponent_ThrowsWhenMakingACycleThroughASense()
    {
        var entry3 = await CreateOtherEntry();
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_componentEntry, entry3));

        // FieldWorks accepts this link, but not every order of adding the three
        var act = async () => await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry3, _complexFormEntry));

        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetEntry(entry3.Id))!.Components.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateEntry_ThrowsWhenANewLinkMakesACycle(bool addToComponents)
    {
        var entry3 = await CreateOtherEntry();
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, entry3));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry3, _componentEntry));
        var before = (await Api.GetEntry(addToComponents ? _componentEntryId : _complexFormEntryId))!;
        var after = before.Copy();
        var link = ComplexFormComponent.FromEntries(_componentEntry, _complexFormEntry);
        (addToComponents ? after.Components : after.ComplexForms).Add(link);

        var act = async () => await Api.UpdateEntry(before, after);

        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetEntry(_componentEntryId))!.Components.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateEntry_InALoopThroughASense_OnlyRefusesNewLinks()
    {
        var entry3 = await CreateOtherEntry();
        // the order FieldWorks accepts
        await Api.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId1));
        await Api.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(_componentEntry, entry3));
        await Api.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(entry3, _complexFormEntry));
        var before = (await Api.GetEntry(_complexFormEntryId))!;
        before.Components.Should().ContainSingle();
        before.ComplexForms.Should().ContainSingle();
        var edited = before.Copy();
        edited.LexemeForm["en"] = "edited";

        var saved = await Api.UpdateEntry(before, edited);

        saved.LexemeForm["en"].Should().Be("edited");
        var after = saved.Copy();
        after.Components.Add(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry, _componentSenseId2));
        await Api.Invoking(api => api.UpdateEntry(saved, after)).Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetEntry(_complexFormEntryId))!.Components.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateEntry_CanTurnALinkAround(bool fromComplexForm)
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var before = (await Api.GetEntry(fromComplexForm ? _complexFormEntryId : _componentEntryId))!;
        var after = before.Copy();
        var turned = ComplexFormComponent.FromEntries(_componentEntry, _complexFormEntry);
        after.Components = fromComplexForm ? [] : [turned];
        after.ComplexForms = fromComplexForm ? [turned] : [];

        await Api.UpdateEntry(before, after);

        (await Api.GetEntry(_complexFormEntryId))!.Components.Should().BeEmpty();
        (await Api.GetEntry(_componentEntryId))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(_complexFormEntryId);
    }

    [Fact]
    public async Task CreateEntry_ThrowsWhenItsLinksMakeACycleTogether()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var entryId = Guid.NewGuid();

        var act = async () => await Api.CreateEntry(new()
        {
            Id = entryId,
            LexemeForm = { { "en", "new" } },
            Components = [new ComplexFormComponent { ComponentEntryId = _complexFormEntryId, ComplexFormEntryId = entryId }],
            ComplexForms = [new ComplexFormComponent { ComponentEntryId = Guid.Empty, ComplexFormEntryId = _componentEntryId }]
        });

        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetEntry(entryId)).Should().BeNull();
    }

    [Fact]
    public async Task CreateComplexFormComponent_WorksWhenAComponentWasDeletedWhichWouldCauseACycle()
    {
        var entry3 = await Api.CreateEntry(new()
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", "entry3" } }
        });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, entry3));
        var complexFormComponent = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry3, _componentEntry));
        await Api.DeleteComplexFormComponent(complexFormComponent);
        var act = async () => await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_componentEntry, _complexFormEntry));
        await act.Should().NotThrowAsync("a component was deleted which was part of the cycle");
    }

    [Fact]
    public async Task CreateComplexFormType_Works()
    {
        var complexFormType = new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await Api.CreateComplexFormType(complexFormType);
        var types = await Api.GetComplexFormTypes().ToArrayAsync();
        types.Should().ContainSingle(t => t.Id == complexFormType.Id);
    }

    [Fact]
    public async Task UpdateComplexFormType_Works()
    {
        var complexFormType = new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await Api.CreateComplexFormType(complexFormType);
        var updatedComplexFormType = await Api.UpdateComplexFormType(complexFormType.Id, new UpdateObjectInput<ComplexFormType>().Set(c => c.Name["en"], "updated"));
        updatedComplexFormType.Name["en"].Should().Be("updated");
    }

    [Fact]
    public async Task UpdateComplexFormTypeSync_Works()
    {
        var complexFormType = new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await Api.CreateComplexFormType(complexFormType);
        var afterFormType = complexFormType with { Name = new() { { "en", "updated" } } };
        var actualFormType = await Api.UpdateComplexFormType(complexFormType, afterFormType);
        actualFormType.Should().BeEquivalentTo(afterFormType, options => options.Excluding(c => c.Id));
    }

    [Fact]
    public async Task AddComplexFormType_Works()
    {
        var complexFormType = new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await Api.CreateComplexFormType(complexFormType);
        await Api.AddComplexFormType(_complexFormEntryId, complexFormType.Id);
        var entry = await Api.GetEntry(_complexFormEntryId);
        entry.Should().NotBeNull();
        entry!.ComplexFormTypes.Should().ContainSingle(c => c.Id == complexFormType.Id);
    }

    [Fact]
    public async Task RemoveComplexFormType_Works()
    {
        await AddComplexFormType_Works();
        var entry = await Api.GetEntry(_complexFormEntryId);
        await Api.RemoveComplexFormType(_complexFormEntryId, entry!.ComplexFormTypes[0].Id);
        entry = await Api.GetEntry(_complexFormEntryId);
        entry.Should().NotBeNull();
        entry!.ComplexFormTypes.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveComplexFormType_WorksWhenTypeDoesNotExist()
    {
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        await Api.RemoveComplexFormType(_complexFormEntryId, Guid.NewGuid());
    }

    [Fact]
    public async Task RemoveComplexFormType_WorksWhenTypeIsNotOnEntry()
    {
        //FW projects react differently if an entry has complex forms or not
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var complexFormType = new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await Api.CreateComplexFormType(complexFormType);
        await Api.RemoveComplexFormType(_complexFormEntryId, Guid.NewGuid());
    }

    private static readonly Guid UnspecifiedComplexFormTypeId = new("fec038ed-6a8c-4fa5-bc96-a4f515a98c50");

    private async Task EnsureUnspecifiedComplexFormTypeExists()
    {
        if (await Api.GetComplexFormType(UnspecifiedComplexFormTypeId) is not null) return;
        await Api.CreateComplexFormType(new() { Id = UnspecifiedComplexFormTypeId, Name = new() { { "en", "Unspecified Complex Form" } } });
    }

    [Fact]
    public async Task FirstComponent_MakesTheEntryAnUnspecifiedComplexForm()
    {
        await EnsureUnspecifiedComplexFormTypeExists();

        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));

        var entry = await Api.GetEntry(_complexFormEntryId);
        entry!.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(UnspecifiedComplexFormTypeId);
    }

    [Fact]
    public async Task FirstComponent_KeepsTypesTheEntryAlreadyHas()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var compound = await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "compound" } } });
        await Api.AddComplexFormType(_complexFormEntryId, compound.Id);

        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));

        var entry = await Api.GetEntry(_complexFormEntryId);
        entry!.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(compound.Id);
    }

    [Fact]
    public async Task SecondComponent_LeavesAnOldComplexFormWithoutAType()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        await BaseApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        var secondComponent = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "second" } } });

        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, secondComponent));

        (await ComplexFormTypeIds()).Should().BeEmpty();
    }

    private async Task<Guid[]> ComplexFormTypeIds() =>
        [.. (await Api.GetEntry(_complexFormEntryId))!.ComplexFormTypes.Select(t => t.Id)];

    private async Task<ComplexFormType> CreateType(string name) =>
        await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", name } } });

    /// <summary>The way the editor saves</summary>
    private async Task SetTypesInTheEditor(params Guid[] typeIds)
    {
        var before = (await Api.GetEntry(_complexFormEntryId))!;
        var after = before.Copy();
        after.ComplexFormTypes = [.. (await Api.GetComplexFormTypes().ToArrayAsync()).Where(t => typeIds.Contains(t.Id))];
        var updated = await Api.UpdateEntry(before, after);
        updated.ComplexFormTypes.Select(t => t.Id).Should().BeEquivalentTo(await ComplexFormTypeIds());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemovingTheLastType_MakesAComplexFormUnspecified(bool inTheEditor)
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var compound = await CreateType("compound");
        await Api.AddComplexFormType(_complexFormEntryId, compound.Id);
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));

        if (inTheEditor) await SetTypesInTheEditor();
        else await Api.RemoveComplexFormType(_complexFormEntryId, compound.Id);

        (await ComplexFormTypeIds()).Should().Equal(UnspecifiedComplexFormTypeId);
    }

    [Fact]
    public async Task RemovingOneOfTwoTypes_AddsNone()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var compound = await CreateType("compound");
        var idiom = await CreateType("idiom");
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));
        await SetTypesInTheEditor(compound.Id, idiom.Id);

        await SetTypesInTheEditor(idiom.Id);

        (await ComplexFormTypeIds()).Should().Equal(idiom.Id);
    }

    [Fact]
    public async Task RemovingUnspecified_KeepsItWhileThereAreComponents()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));

        await SetTypesInTheEditor();
        (await ComplexFormTypeIds()).Should().Equal(UnspecifiedComplexFormTypeId);

        var component = (await Api.GetEntry(_complexFormEntryId))!.Components.Single();
        await Api.DeleteComplexFormComponent(component);
        await SetTypesInTheEditor();
        (await ComplexFormTypeIds()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReplacingAType_LeavesOnlyTheNewOne(bool inOneStep)
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var compound = await CreateType("compound");
        var idiom = await CreateType("idiom");
        await Api.AddComplexFormType(_complexFormEntryId, compound.Id);
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));

        if (!inOneStep) await SetTypesInTheEditor();
        await SetTypesInTheEditor(idiom.Id);

        (await ComplexFormTypeIds()).Should().Equal(idiom.Id);
    }

    [Fact]
    public async Task TheFirstRealType_ReplacesUnspecified()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var compound = await CreateType("compound");
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));

        await SetTypesInTheEditor(UnspecifiedComplexFormTypeId, compound.Id);
        (await ComplexFormTypeIds()).Should().Equal(compound.Id);

        await SetTypesInTheEditor(UnspecifiedComplexFormTypeId, compound.Id);
        (await ComplexFormTypeIds()).Should().BeEquivalentTo([UnspecifiedComplexFormTypeId, compound.Id]);
    }

    [Fact]
    public async Task RemoveComplexFormType_WithoutTheWrapper_AddsNone()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var compound = await CreateType("compound");
        await Api.AddComplexFormType(_complexFormEntryId, compound.Id);
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_complexFormEntry, _componentEntry));

        await BaseApi.RemoveComplexFormType(_complexFormEntryId, compound.Id);

        (await ComplexFormTypeIds()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(MorphTypeKind.Root, MorphTypeKind.Stem)]
    [InlineData(MorphTypeKind.BoundRoot, MorphTypeKind.BoundStem)]
    [InlineData(MorphTypeKind.Particle, MorphTypeKind.Particle)]
    public async Task FirstComponent_TurnsARootIntoAStem(MorphTypeKind morphType, MorphTypeKind expected)
    {
        var complexForm = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "root" } }, MorphType = morphType });

        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, _componentEntry));

        (await Api.GetEntry(complexForm.Id))!.MorphType.Should().Be(expected);
    }

    [Fact]
    public async Task CreatingAnEntryWithComponents_MakesItAnUnspecifiedComplexForm()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var complexForm = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "new complex form" } }, MorphType = MorphTypeKind.Root };
        complexForm.Components = [ComplexFormComponent.FromEntries(complexForm, _componentEntry)];

        await Api.CreateEntry(complexForm);

        var entry = await Api.GetEntry(complexForm.Id);
        using var _ = new AssertionScope();
        entry!.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(UnspecifiedComplexFormTypeId);
        entry.MorphType.Should().Be(MorphTypeKind.Stem);
    }

    [Fact]
    public async Task CreatingAComponentOfABareEntry_MakesThatEntryAnUnspecifiedComplexForm()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var component = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "new component" } } };
        component.ComplexForms = [ComplexFormComponent.FromEntries(_complexFormEntry, component)];

        await Api.CreateEntry(component);

        var entry = await Api.GetEntry(_complexFormEntryId);
        entry!.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(UnspecifiedComplexFormTypeId);
    }

    [Fact]
    public async Task FirstComponentAddedByUpdatingTheEntry_MakesItAnUnspecifiedComplexForm()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var complexForm = await Api.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "edited" } }, MorphType = MorphTypeKind.Root });
        var edited = complexForm.Copy();
        edited.Components = [ComplexFormComponent.FromEntries(edited, _componentEntry)];

        await Api.UpdateEntry(complexForm, edited);

        var entry = await Api.GetEntry(complexForm.Id);
        using var _ = new AssertionScope();
        entry!.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(UnspecifiedComplexFormTypeId);
        entry.MorphType.Should().Be(MorphTypeKind.Stem);
    }

    [Fact]
    public async Task FirstComponentOfARootThatAlreadyHasAType_TurnsItIntoAStem()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var compound = await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "compound" } } });
        var complexForm = await Api.CreateEntry(new() { LexemeForm = { { "en", "root" } }, MorphType = MorphTypeKind.Root, ComplexFormTypes = [compound] });
        var edited = complexForm.Copy();
        edited.Components = [ComplexFormComponent.FromEntries(edited, _componentEntry)];

        var updated = await Api.UpdateEntry(complexForm, edited);

        using var _ = new AssertionScope();
        updated.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(compound.Id);
        updated.MorphType.Should().Be(MorphTypeKind.Stem);
    }

    [Fact]
    public async Task FirstComponentAndATypeInOneEdit_KeepsThatType()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var compound = await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "compound" } } });
        var edited = _complexFormEntry.Copy();
        edited.ComplexFormTypes = [compound];
        edited.Components = [ComplexFormComponent.FromEntries(edited, _componentEntry)];

        var updated = await Api.UpdateEntry(_complexFormEntry, edited);

        updated.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(compound.Id);
    }

    [Fact]
    public async Task FirstComponentInAProjectWithoutTheUnspecifiedType_OnlyTurnsARootIntoAStem()
    {
        if (await Api.GetComplexFormType(UnspecifiedComplexFormTypeId) is not null) await Api.DeleteComplexFormType(UnspecifiedComplexFormTypeId);
        var complexForm = await Api.CreateEntry(new() { LexemeForm = { { "en", "root" } }, MorphType = MorphTypeKind.Root });

        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, _componentEntry));

        var entry = await Api.GetEntry(complexForm.Id);
        using var _ = new AssertionScope();
        entry!.Components.Should().ContainSingle();
        entry.ComplexFormTypes.Should().BeEmpty();
        entry.MorphType.Should().Be(MorphTypeKind.Stem);
    }

    [Fact]
    public async Task CreatingAnEntryWithoutItsComponents_KeepsItBare()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var complexForm = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "deferred" } }, MorphType = MorphTypeKind.Root };
        complexForm.Components = [ComplexFormComponent.FromEntries(complexForm, _componentEntry)];

        await Api.CreateEntry(complexForm, CreateEntryOptions.ForSync);

        var entry = await Api.GetEntry(complexForm.Id);
        using var _ = new AssertionScope();
        entry!.ComplexFormTypes.Should().BeEmpty();
        entry.MorphType.Should().Be(MorphTypeKind.Root);
    }

    [Fact]
    public async Task RestoringADeletedComplexForm_GivesItBackAsItWas()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var complexForm = await CreateOldComplexForm();

        await Api.DeleteEntry(complexForm.Id);
        // what the viewer's restore does
        await Api.CreateEntry(complexForm, CreateEntryOptions.AsIs with { AllowExistingIds = true });

        await ShouldStillBeAnOldComplexForm(complexForm.Id);
    }

    [Fact]
    public async Task RestoringTheOnlyComponent_LeavesTheComplexFormAsItWas()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var complexForm = await CreateOldComplexForm();
        var component = (await Api.GetEntry(_componentEntryId))!;

        await Api.DeleteEntry(component.Id);
        await Api.CreateEntry(component, CreateEntryOptions.AsIs with { AllowExistingIds = true });

        await ShouldStillBeAnOldComplexForm(complexForm.Id);
    }

    /// <summary>Its first component made it a stem with a type</summary>
    [Fact]
    public async Task ARootSavedAsItWas_IsNoComplexFormAnyMore()
    {
        await EnsureUnspecifiedComplexFormTypeExists();
        var root = await Api.CreateEntry(new() { LexemeForm = { { "en", "root" } }, MorphType = MorphTypeKind.Root });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(root, _componentEntry));
        var complexForm = (await Api.GetEntry(root.Id))!;
        (complexForm.MorphType, complexForm.ComplexFormTypes.Count).Should().Be((MorphTypeKind.Stem, 1));

        await Api.UpdateEntry(complexForm, root);

        (await Api.GetEntry(root.Id)).Should().BeEquivalentTo(root);
    }

    /// <summary>FieldWorks would delete what the editor didn't show</summary>
    [Fact]
    public async Task ARootSavedAsItWas_IsRefusedWhenItGotAnotherComponentMeanwhile()
    {
        var root = await Api.CreateEntry(new() { LexemeForm = { { "en", "root" } }, MorphType = MorphTypeKind.Root });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(root, _componentEntry));
        var complexForm = (await Api.GetEntry(root.Id))!;
        var other = await Api.CreateEntry(new() { LexemeForm = { { "en", "other" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(root, other));

        await Api.Invoking(api => api.UpdateEntry(complexForm, root)).Should().ThrowAsync<FluentValidation.ValidationException>();

        (await Api.GetEntry(root.Id))!.Components.Should().HaveCount(2);
    }

    /// <summary>a root with a component and without a type, as older apps and FieldWorks projects have them</summary>
    private async Task<Entry> CreateOldComplexForm()
    {
        var complexForm = await BaseApi.CreateEntry(new() { LexemeForm = { { "en", "old" } }, MorphType = MorphTypeKind.Root });
        await BaseApi.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, _componentEntry));
        await ShouldStillBeAnOldComplexForm(complexForm.Id);
        return (await Api.GetEntry(complexForm.Id))!;
    }

    private async Task ShouldStillBeAnOldComplexForm(Guid id)
    {
        var entry = await Api.GetEntry(id);
        using var _ = new AssertionScope();
        entry!.Components.Should().ContainSingle();
        entry.ComplexFormTypes.Should().BeEmpty();
        entry.MorphType.Should().Be(MorphTypeKind.Root);
    }
}
