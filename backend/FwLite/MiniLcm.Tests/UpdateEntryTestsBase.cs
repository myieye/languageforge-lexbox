using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using System.Globalization;
using FluentValidation;

namespace MiniLcm.Tests;

public abstract class UpdateEntryTestsBase : MiniLcmTestBase
{
    protected readonly Guid Entry1Id = new Guid("a3f5aa5a-578f-4181-8f38-eaaf27f01f1c");
    protected readonly Guid Entry2Id = new Guid("2de6c334-58fa-4844-b0fd-0bc2ce4ef835");

    protected virtual bool ApiUsesImplicitOrdering => false;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await Api.CreateEntry(new Entry
        {
            Id = Entry1Id,
            LexemeForm = { { "en", "Kevin" } },
            Note = { { "en", new RichString("this is a test note from Kevin") } },
            CitationForm = { { "en", "Kevin" } },
            LiteralMeaning = { { "en", new RichString("Kevin") } },
            Senses =
            [
                new Sense
                {
                    Gloss = { { "en", "Kevin" } },
                    Definition = { { "en", new RichString("Kevin") } },
                    ExampleSentences =
                    [
                        new ExampleSentence { Sentence = { { "en", new RichString("Kevin is a good guy") } } }
                    ]
                }
            ]
        });
        await Api.CreateEntry(new()
        {
            Id = Entry2Id,
            LexemeForm = { { "en", "apple" } },
            Senses =
            [
                new Sense
                {
                    Gloss = { { "en", "fruit" } },
                    Definition = { { "en", new RichString("a round fruit, red or yellow") } },
                }
            ],
        });
    }

    [Fact]
    public async Task UpdateEntry_Works()
    {
        var entry = await Api.GetEntry(Entry1Id);
        ArgumentNullException.ThrowIfNull(entry);
        var before = entry.Copy();
        entry.LexemeForm["en"] = "updated";
        var updatedEntry = await Api.UpdateEntry(before, entry);
        updatedEntry.LexemeForm["en"].Should().Be("updated");
        updatedEntry.Should().BeEquivalentTo(entry, options => options);
    }

    [Fact]
    public async Task UpdateEntry_SupportsRemovingAMultiStringWs()
    {
        var entry = await Api.GetEntry(Entry1Id);
        ArgumentNullException.ThrowIfNull(entry);
        var before = entry.Copy();
        entry.CitationForm.Remove("en");
        var updatedEntry = await Api.UpdateEntry(before, entry);
        updatedEntry.CitationForm.Values.Should().NotContainKey("en");
    }

    [Fact]
    public async Task UpdateEntry_SupportsRemovingARichMultiStringWs()
    {
        var entry = await Api.GetEntry(Entry1Id);
        ArgumentNullException.ThrowIfNull(entry);
        var before = entry.Copy();
        entry.Note.Remove("en");
        var updatedEntry = await Api.UpdateEntry(before, entry);
        updatedEntry.Note.Should().NotContainKey("en");
    }

    [Fact]
    public async Task UpdateEntry_SupportsRemovingValues_WhenWsEndsInDigit()
    {
        const string ws = "es-419";
        foreach (var type in new[] { WritingSystemType.Vernacular, WritingSystemType.Analysis })
        {
            await Api.CreateWritingSystem(new WritingSystem { Id = Guid.NewGuid(), Type = type, WsId = ws, Name = ws, Abbreviation = ws, Font = "Arial" });
        }
        var before = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "apple" }, { ws, "manzana" } },
            Note = Rich(),
            Senses =
            [
                new Sense
                {
                    Gloss = { { "en", "apple" }, { ws, "manzana" } },
                    Definition = Rich(),
                    ExampleSentences =
                    [
                        new ExampleSentence
                        {
                            Sentence = Rich(),
                            Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich() }]
                        }
                    ]
                }
            ]
        });
        before.LexemeForm[ws].Should().Be("manzana");

        var after = before.Copy();
        var example = after.Senses[0].ExampleSentences[0];
        after.LexemeForm.Remove(ws);
        after.Note.Remove(ws);
        after.Senses[0].Gloss.Remove(ws);
        after.Senses[0].Definition.Remove(ws);
        example.Sentence.Remove(ws);
        example.Translations[0].Text.Remove(ws);
        var updatedEntry = await Api.UpdateEntry(before, after);

        var updatedExample = updatedEntry.Senses[0].ExampleSentences[0];
        updatedEntry.LexemeForm.Values.Keys.Should().Equal("en");
        updatedEntry.Note.Keys.Should().Equal("en");
        updatedEntry.Senses[0].Gloss.Values.Keys.Should().Equal("en");
        updatedEntry.Senses[0].Definition.Keys.Should().Equal("en");
        updatedExample.Sentence.Keys.Should().Equal("en");
        updatedExample.Translations[0].Text.Keys.Should().Equal("en");

        static RichMultiString Rich() => new() { { "en", new RichString("apple", "en") }, { ws, new RichString("manzana", ws) } };
    }

    [Fact]
    public async Task UpdateEntry_RoundTripsEmptyStrings()
    {
        // Empty MultiString values are rejected by validation, so this exercises the raw storage layer:
        // empty values can still reach storage (e.g. via sync) and must round-trip.
        var entry = await BaseApi.GetEntry(Entry1Id);
        ArgumentNullException.ThrowIfNull(entry);
        var before = entry.Copy();
        entry.CitationForm["en"] = string.Empty;
        var updatedEntry = await BaseApi.UpdateEntry(before, entry);
        updatedEntry.CitationForm["en"].Should().Be(string.Empty);
    }

    [Fact]
    public async Task UpdateEntry_SupportsSenseChanges()
    {
        var entry = await Api.GetEntry(Entry1Id);
        ArgumentNullException.ThrowIfNull(entry);
        var before = entry.Copy();
        entry.Senses[0].Gloss["en"] = "updated";
        var updatedEntry = await Api.UpdateEntry(before, entry);
        updatedEntry.Senses[0].Gloss["en"].Should().Be("updated");
        updatedEntry.Should().BeEquivalentTo(entry, options => options);
    }

    [Fact]
    public async Task UpdateEntry_SupportsRemovingSenseChanges()
    {
        var entry = await Api.GetEntry(Entry1Id);
        ArgumentNullException.ThrowIfNull(entry);
        var before = entry.Copy();
        var senseCount = entry.Senses.Count;
        entry.Senses.RemoveAt(0);
        var updatedEntry = await Api.UpdateEntry(before, entry);
        updatedEntry.Senses.Should().HaveCount(senseCount - 1);
        updatedEntry.Should().BeEquivalentTo(entry, options => options);
    }

    [Fact]
    public async Task UpdateEntry_CanUseSameVersionMultipleTimes()
    {
        var original = await Api.GetEntry(Entry1Id);
        await Task.Delay(1000);
        ArgumentNullException.ThrowIfNull(original);
        var update1 = original.Copy();
        var update2 = original.Copy();

        update1.LexemeForm["en"] = "updated";
        var updatedEntry = await Api.UpdateEntry(original, update1);
        updatedEntry.LexemeForm["en"].Should().Be("updated");
        updatedEntry.Should().BeEquivalentTo(update1);


        update2.LexemeForm["es"] = "updated again";
        var updatedEntry2 = await Api.UpdateEntry(original, update2);
        updatedEntry2.LexemeForm["en"].Should().Be("updated");
        updatedEntry2.LexemeForm["es"].Should().Be("updated again");
        updatedEntry2.Should().BeEquivalentTo(update2,
            options => options.Excluding(e => e.LexemeForm));
    }

    [Theory]
    [InlineData("a,b", "a,b,c,d", "1,2,3,4")] // append
    [InlineData("a,b", "c,a,b", "0,1,2")] // single prepend
    [InlineData("a,b", "d,c,a,b", "0,0.5,1,2")] // multi prepend
    [InlineData("a,b,c,d", "d,a,b,c", "0,1,2,3")] // move to back
    [InlineData("a,b,c,d", "b,c,d,a", "2,3,4,5")] // move to front
    [InlineData("a,b,c,d,e", "a,b,e,c,d", "1,2,2.5,3,4")] // move to middle
    [InlineData("a,b,c", "c,b,a", "3,4,5")] // reverse
    [InlineData("a,b,c,d", "d,b,c,a", "0,2,3,4")] // swap (a still has 1 when d moves)
    public async Task UpdateEntry_CanReorderSenses(string before, string after, string expectedOrderValues)
    {
        // arrange
        var entryId = Guid.NewGuid();
        var senseIds = before.Split(',').Concat(after.Split(',')).Distinct()
            .ToDictionary(@char => @char, _ => Guid.NewGuid());
        var beforeSenses = before.Split(',').Select(@char => new Sense() { Id = senseIds[@char], EntryId = entryId, Gloss = { { "en", @char } } }).ToList();
        var afterSenses = after.Split(',').Select(@char => new Sense() { Id = senseIds[@char], EntryId = entryId, Gloss = { { "en", @char } } }).ToList();

        var beforeEntry = await Api.CreateEntry(new()
        {
            Id = entryId,
            LexemeForm = { { "en", "order" } },
            Senses = beforeSenses,
        });

        var afterEntry = beforeEntry!.Copy();
        afterEntry.Senses = afterSenses;

        // sanity checks
        beforeEntry.Senses.Should().BeEquivalentTo(beforeSenses, options => options
            .WithStrictOrdering()
            .Excluding(s => s.Order));
        if (!ApiUsesImplicitOrdering)
        {
            beforeEntry.Senses.Select(s => s.Order).Should()
                .BeEquivalentTo(Enumerable.Range(1, beforeSenses.Count), options => options.WithStrictOrdering());
        }

        // act
        await Api.UpdateEntry(beforeEntry, afterEntry);
        var actual = await Api.GetEntry(afterEntry.Id);

        // assert
        actual.Should().NotBeNull();
        actual.Senses.Should().BeEquivalentTo(afterEntry.Senses,
            options => options.WithStrictOrdering().Excluding(s => s.Order));

        if (!ApiUsesImplicitOrdering)
        {
            var actualOrderValues = string.Join(',', actual.Senses.Select(s => s.Order.ToString(CultureInfo.GetCultureInfo("en-US"))));
            actualOrderValues.Should().Be(expectedOrderValues);
        }
    }

    [Theory]
    [InlineData("a,b", "a,b,c,d", "1,2,3,4")] // append
    [InlineData("a,b", "c,a,b", "0,1,2")] // single prepend
    [InlineData("a,b", "d,c,a,b", "0,0.5,1,2")] // multi prepend
    [InlineData("a,b,c,d", "d,a,b,c", "0,1,2,3")] // move to back
    [InlineData("a,b,c,d", "b,c,d,a", "2,3,4,5")] // move to front
    [InlineData("a,b,c,d,e", "a,b,e,c,d", "1,2,2.5,3,4")] // move to middle
    [InlineData("a,b,c", "c,b,a", "3,4,5")] // reverse
    [InlineData("a,b,c,d", "d,b,c,a", "0,2,3,4")] // swap (a still has 1 when d moves)
    public async Task UpdateEntry_CanReorderExampleSentence(string before, string after, string expectedOrderValues)
    {
        // arrange
        var entryId = Guid.NewGuid();
        var senseId = Guid.NewGuid();
        var exampleIds = before.Split(',').Concat(after.Split(',')).Distinct()
            .ToDictionary(@char => @char, _ => Guid.NewGuid());
        var beforeExamples = before.Split(',').Select(@char => new ExampleSentence() { Id = exampleIds[@char], SenseId = senseId, Sentence = { { "en", new RichString(@char, "en") } } }).ToList();
        var afterExamples = after.Split(',').Select(@char => new ExampleSentence() { Id = exampleIds[@char], SenseId = senseId, Sentence = { { "en", new RichString(@char, "en") } } }).ToList();

        var beforeEntry = await Api.CreateEntry(new()
        {
            Id = entryId,
            LexemeForm = { { "en", "order" } },
            Senses = [
                new Sense
                {
                    Id = senseId,
                    EntryId = entryId,
                    ExampleSentences = beforeExamples,
                }
            ]
        });
        var beforeSense = beforeEntry!.Senses[0];

        var afterEntry = beforeEntry!.Copy();
        var afterSense = afterEntry.Senses[0];
        afterSense.ExampleSentences = afterExamples;

        // sanity checks
        beforeSense.ExampleSentences.Should().BeEquivalentTo(beforeExamples, options => options
            .WithStrictOrdering()
            .Excluding(s => s.Order));
        if (!ApiUsesImplicitOrdering)
        {
            beforeSense.ExampleSentences.Select(s => s.Order).Should()
                .BeEquivalentTo(Enumerable.Range(1, beforeExamples.Count), options => options.WithStrictOrdering());
        }

        // act
        await Api.UpdateEntry(beforeEntry, afterEntry);
        var actualEntry = await Api.GetEntry(afterEntry.Id);
        var actual = actualEntry!.Senses[0];

        // assert
        actual.Should().NotBeNull();
        actual.ExampleSentences.Should().BeEquivalentTo(afterSense.ExampleSentences,
            options => options.WithStrictOrdering().Excluding(s => s.Order));

        if (!ApiUsesImplicitOrdering)
        {
            var actualOrderValues = string.Join(',', actual.ExampleSentences.Select(s => s.Order.ToString(CultureInfo.GetCultureInfo("en-US"))));
            actualOrderValues.Should().Be(expectedOrderValues);
        }
    }

    [Theory]
    [InlineData("a,b", "a,b,c,d", "1,2,3,4")] // append
    [InlineData("a,b", "c,a,b", "0,1,2")] // single prepend
    [InlineData("a,b", "d,c,a,b", "0,0.5,1,2")] // multi prepend
    [InlineData("a,b,c,d", "d,a,b,c", "0,1,2,3")] // move to back
    [InlineData("a,b,c,d", "b,c,d,a", "2,3,4,5")] // move to front
    [InlineData("a,b,c,d,e", "a,b,e,c,d", "1,2,2.5,3,4")] // move to middle
    [InlineData("a,b,c", "c,b,a", "3,4,5")] // reverse
    [InlineData("a,b,c,d", "d,b,c,a", "0,2,3,4")] // swap (a still has 1 when d moves)
    public async Task UpdateEntry_CanReorderComponents(string before, string after, string expectedOrderValues)
    {
        // arrange
        var entryId = Guid.NewGuid();
        var componentHeadwordsToIds = before.Split(',').Concat(after.Split(',')).Distinct()
            .ToDictionary(i => i, _ => Guid.NewGuid());
        var componentHeadwordsToEntryIds = componentHeadwordsToIds.Keys.ToAsyncEnumerable().Select(async (string @char, CancellationToken _) =>
        {
            var componentEntry = await Api.CreateEntry(new()
            {
                Id = Guid.NewGuid(),
                LexemeForm = { { "en", @char } },
            });
            return (Headword: @char, ComponentEntryId: componentEntry!.Id);
        }).ToBlockingEnumerable().ToDictionary(t => t.Headword, t => t.ComponentEntryId);
        var beforeComponents = before.Split(',').Select(@char => new ComplexFormComponent()
        {
            Id = componentHeadwordsToIds[@char],
            ComplexFormEntryId = entryId,
            ComplexFormHeadword = "complex-form",
            ComponentHeadword = @char,
            ComponentEntryId = componentHeadwordsToEntryIds[@char],
        }).ToList();
        var afterComponents = after.Split(',').Select(@char => new ComplexFormComponent()
        {
            Id = componentHeadwordsToIds[@char],
            ComplexFormEntryId = entryId,
            ComplexFormHeadword = "complex-form",
            ComponentHeadword = @char,
            ComponentEntryId = componentHeadwordsToEntryIds[@char],
        }).ToList();

        var beforeEntry = await Api.CreateEntry(new()
        {
            Id = entryId,
            LexemeForm = { { "en", "complex-form" } },
            Components = beforeComponents,
        });

        var afterEntry = beforeEntry!.Copy();
        afterEntry.Components = afterComponents;

        // sanity checks
        beforeEntry.Components.Should().BeEquivalentTo(beforeComponents, options => options
            .WithStrictOrdering()
            .Excluding(c => c.Id)
            .Excluding(c => c.Order));
        if (!ApiUsesImplicitOrdering)
        {
            beforeEntry.Components.Select(s => s.Order).Should()
                .BeEquivalentTo(Enumerable.Range(1, beforeComponents.Count), options => options.WithStrictOrdering());
        }

        // act
        await Api.UpdateEntry(beforeEntry, afterEntry);
        var actual = await Api.GetEntry(afterEntry.Id);

        // assert
        actual.Should().NotBeNull();
        actual.Components.Should().BeEquivalentTo(afterEntry.Components, options => options
            .WithStrictOrdering()
            .Excluding(s => s.Order)
            .Excluding(c => c.Id));

        if (!ApiUsesImplicitOrdering)
        {
            var actualOrderValues = string.Join(',', actual.Components.Select(s => s.Order.ToString(CultureInfo.GetCultureInfo("en-US"))));
            actualOrderValues.Should().Be(expectedOrderValues);
        }
    }

    /// <summary>An editor compares a text with what it was when the typing started, and that can have changed since.</summary>
    [Theory]
    [InlineData("shown", "theirs", "typed")]
    [InlineData("shown", null, "typed")]
    [InlineData(null, "theirs", "typed")]
    [InlineData("shown", "theirs", null)]
    [InlineData("shown", null, null)]
    public async Task UpdateEntry_ATextThatChangedMeanwhile(string? shown, string? now, string? typed)
    {
        Entry WithTexts(Entry entry, string? text)
        {
            var copy = entry.Copy();
            copy.CitationForm.Remove("en");
            copy.Note.Remove("en");
            copy.Senses[0].Gloss.Remove("en");
            if (text is null) return copy;
            copy.CitationForm["en"] = text;
            copy.Note["en"] = new RichString(text, "en");
            copy.Senses[0].Gloss["en"] = text;
            return copy;
        }
        var entry = await Api.GetEntry(Entry1Id);
        ArgumentNullException.ThrowIfNull(entry);
        await Api.UpdateEntry(entry, WithTexts(entry, now));

        var updated = await Api.UpdateEntry(WithTexts(entry, shown), WithTexts(entry, typed));

        updated.CitationForm["en"].Should().Be(typed ?? "");
        updated.Senses[0].Gloss["en"].Should().Be(typed ?? "");
        (updated.Note.TryGetValue("en", out var note) ? note.GetPlainText() : null).Should().Be(typed);
    }

    /// <summary>
    /// Restore recreates a deleted entry with its old ids, and so does sync when Chorus brings one back in a merge.
    /// </summary>
    [Fact]
    public async Task RecreateDeletedEntry()
    {
        var initial = await Api.GetEntry(Entry1Id);
        initial.Should().NotBeNull();

        await Api.DeleteEntry(Entry1Id);
        var deleted = await Api.GetEntry(Entry1Id);
        deleted.Should().BeNull();

        var recreated = await Api.CreateEntry(initial, new CreateEntryOptions(AllowExistingIds: true));
        recreated.Should().NotBeNull();
        recreated.Should().BeEquivalentTo(initial);
    }

    public static TheoryData<MorphTypeKind, MorphTypeKind> AllowedMorphTypeChanges => new()
    {
        { MorphTypeKind.Stem, MorphTypeKind.Phrase },
        { MorphTypeKind.Phrase, MorphTypeKind.Root },
        { MorphTypeKind.Root, MorphTypeKind.BoundStem },
        { MorphTypeKind.Particle, MorphTypeKind.Enclitic },
        { MorphTypeKind.Prefix, MorphTypeKind.Suffix },
        { MorphTypeKind.Infix, MorphTypeKind.SuffixingInterfix },
        { MorphTypeKind.Simulfix, MorphTypeKind.Suprafix },
    };

    public static TheoryData<MorphTypeKind, MorphTypeKind> BlockedMorphTypeChanges => new()
    {
        { MorphTypeKind.Stem, MorphTypeKind.Suffix },
        { MorphTypeKind.Prefix, MorphTypeKind.Proclitic },
        { MorphTypeKind.Suffix, MorphTypeKind.Circumfix },
        { MorphTypeKind.Circumfix, MorphTypeKind.Suffix },
        { MorphTypeKind.Stem, MorphTypeKind.Unknown },
    };

    [Theory]
    [MemberData(nameof(AllowedMorphTypeChanges))]
    public async Task UpdateEntry_ChangesMorphTypeWithinFamily(MorphTypeKind from, MorphTypeKind to)
    {
        var before = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "word" } }, MorphType = from });
        before.MorphType.Should().Be(from);
        var after = before.Copy();
        after.MorphType = to;

        var updated = await Api.UpdateEntry(before, after);

        updated.MorphType.Should().Be(to);
        (await Api.GetEntry(before.Id))!.Should().BeEquivalentTo(after);
    }

    [Theory]
    [MemberData(nameof(BlockedMorphTypeChanges))]
    public async Task UpdateEntry_RejectsOtherMorphTypeChanges(MorphTypeKind from, MorphTypeKind to)
    {
        var before = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "word" } }, MorphType = from });
        var after = before.Copy();
        after.MorphType = to;
        after.LexemeForm["en"] = "changed too";

        await FluentActions.Awaiting(() => Api.UpdateEntry(before, after)).Should().ThrowAsync<ValidationException>();
        await FluentActions.Awaiting(() => Api.UpdateEntry(before.Id, new UpdateObjectInput<Entry>().Set(e => e.MorphType, to)))
            .Should().ThrowAsync<ValidationException>();
        await FluentActions.Awaiting(() => Api.SubmitUpdateEntry(before.Id, new UpdateObjectInput<Entry>().Set(e => e.MorphType, to)))
            .Should().ThrowAsync<ValidationException>();

        (await Api.GetEntry(before.Id))!.Should().BeEquivalentTo(before, "nothing may be written");
    }

    [Fact]
    public async Task UpdateEntry_ComparesMorphTypeWithTheCurrentEntry()
    {
        var suffix = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "word" } }, MorphType = MorphTypeKind.Suffix });
        var outOfDate = suffix.Copy();
        outOfDate.MorphType = MorphTypeKind.Stem;

        // Asks for a change that looks fine, but isn't
        var toRoot = outOfDate.Copy();
        toRoot.MorphType = MorphTypeKind.Root;
        await FluentActions.Awaiting(() => Api.UpdateEntry(outOfDate, toRoot)).Should().ThrowAsync<ValidationException>();

        // Doesn't ask for a change
        var otherField = outOfDate.Copy();
        otherField.LexemeForm["en"] = "changed";
        await Api.UpdateEntry(outOfDate, otherField);
        // Asks for what it already is
        await Api.UpdateEntry(outOfDate, suffix with { LexemeForm = new MultiString { { "en", "changed" } } });

        var actual = await Api.GetEntry(suffix.Id);
        actual!.MorphType.Should().Be(MorphTypeKind.Suffix);
        actual.LexemeForm["en"].Should().Be("changed");
    }

    [Theory]
    [InlineData(MorphTypeKind.Root)]
    [InlineData(MorphTypeKind.BoundRoot)]
    public async Task UpdateEntry_RejectsRootWithComponents(MorphTypeKind root)
    {
        var entry = (await Api.GetEntry(Entry1Id))!;
        var component = (await Api.GetEntry(Entry2Id))!;
        var withComponent = entry.Copy();
        withComponent.Components = [ComplexFormComponent.FromEntries(entry, component)];

        var addedTogether = withComponent.Copy();
        addedTogether.MorphType = root;
        await FluentActions.Awaiting(() => Api.UpdateEntry(entry, addedTogether)).Should().ThrowAsync<ValidationException>();
        (await Api.GetEntry(Entry1Id))!.Components.Should().BeEmpty();

        var complexForm = await Api.UpdateEntry(entry, withComponent);
        var toRoot = complexForm.Copy();
        toRoot.MorphType = root;
        await FluentActions.Awaiting(() => Api.UpdateEntry(complexForm, toRoot)).Should().ThrowAsync<ValidationException>();

        var toPhrase = complexForm.Copy();
        toPhrase.MorphType = MorphTypeKind.Phrase;
        (await Api.UpdateEntry(complexForm, toPhrase)).Components.Should().ContainSingle();

        // A component may become a root
        var rootComponent = component.Copy();
        rootComponent.MorphType = root;
        (await Api.UpdateEntry(component, rootComponent)).MorphType.Should().Be(root);
    }

    [Fact]
    public async Task UpdateEntry_MorphTypeChangeUpdatesHeadwordsInLinks()
    {
        var suffix = await Api.CreateEntry(new Entry { LexemeForm = { { "en", "ing" } }, MorphType = MorphTypeKind.Suffix });
        var complexForm = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "going" } } };
        complexForm.Components = [ComplexFormComponent.FromEntries(complexForm, suffix)];
        complexForm = await Api.CreateEntry(complexForm);
        complexForm.Components.Single().ComponentHeadword.Should().Be("-ing");

        var prefix = suffix.Copy();
        prefix.MorphType = MorphTypeKind.Prefix;
        await Api.UpdateEntry(suffix, prefix);

        (await Api.GetEntry(complexForm.Id))!.Components.Single().ComponentHeadword.Should().Be("ing-");
        (await Api.SearchEntries("ing-").ToArrayAsync()).Select(e => e.Id).Should().Contain(suffix.Id);
        (await Api.SearchEntries("-ing").ToArrayAsync()).Select(e => e.Id).Should().NotContain(suffix.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateEntry_OnlyIfUnchanged_SavesNothingOverANewerText(bool wasCleared)
    {
        var before = (await Api.GetEntry(Entry1Id))!;
        var elsewhere = before.Copy();
        if (wasCleared) elsewhere.Senses[0].Gloss.Values.Remove("en");
        else elsewhere.Senses[0].Gloss["en"] = "theirs";
        await Api.UpdateEntry(before, elsewhere);

        var own = before.Copy();
        own.Senses[0].Gloss["en"] = "mine";
        own.CitationForm["en"] = "mine";
        await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();

        var stored = (await Api.GetEntry(Entry1Id))!;
        stored.Senses[0].Gloss["en"].Should().Be(wasCleared ? "" : "theirs");
        stored.CitationForm["en"].Should().Be("Kevin");
    }

    [Fact]
    public async Task UpdateEntry_OnlyIfUnchanged_SavesNothingInWhatMovedOutOfADeletedEntry()
    {
        var before = (await Api.GetEntry(Entry1Id))!;
        var senseId = before.Senses[0].Id;
        await Api.MoveSense(Entry2Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.DeleteEntry(Entry1Id);

        var own = before.Copy();
        own.Senses[0].Gloss["en"] = "mine";
        await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<Exception>();
        (await Api.GetEntry(Entry2Id))!.Senses.Single(s => s.Id == senseId).Gloss["en"].Should().Be("Kevin");
    }

    [Fact]
    public async Task UpdateEntry_OnlyIfUnchanged_SavesNothingOverANewerTextOfASenseThatMovedToAnotherEntry()
    {
        var before = (await Api.GetEntry(Entry1Id))!;
        var senseId = before.Senses[0].Id;
        await Api.MoveSense(Entry2Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        var elsewhere = (await Api.GetEntry(Entry2Id))!;
        var edited = elsewhere.Copy();
        edited.Senses.Single(s => s.Id == senseId).Gloss["en"] = "theirs";
        await Api.UpdateEntry(elsewhere, edited);

        var own = before.Copy();
        own.Senses[0].Gloss["en"] = "mine";
        own.CitationForm["en"] = "mine";
        await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();

        (await Api.GetEntry(Entry2Id))!.Senses.Single(s => s.Id == senseId).Gloss["en"].Should().Be("theirs");
        (await Api.GetEntry(Entry1Id))!.CitationForm["en"].Should().Be("Kevin");
    }

    [Fact]
    public async Task UpdateEntry_OnlyIfUnchanged_SavesNothingOverANewerPartOfSpeechOfASenseThatMovedToAnotherEntry()
    {
        var noun = await Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "Noun" } } });
        var verb = await Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "Verb" } } });
        var before = (await Api.GetEntry(Entry1Id))!;
        var senseId = before.Senses[0].Id;
        await Api.MoveSense(Entry2Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.SetSensePartOfSpeech(senseId, verb.Id);

        var own = before.Copy();
        own.Senses[0].PartOfSpeechId = noun.Id;
        own.CitationForm["en"] = "mine";
        await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();
        (await Api.GetEntry(Entry2Id))!.Senses.Single(s => s.Id == senseId).PartOfSpeechId.Should().Be(verb.Id);
        (await Api.GetEntry(Entry1Id))!.CitationForm["en"].Should().Be("Kevin");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateEntry_OnlyIfUnchanged_SavesNothingOverANewerExampleThatMovedToAnotherEntry(bool isRemoved)
    {
        var before = (await Api.GetEntry(Entry1Id))!;
        var exampleId = before.Senses[0].ExampleSentences[0].Id;
        var elsewhere = (await Api.GetEntry(Entry2Id))!;
        await Api.MoveExampleSentence(Entry2Id, elsewhere.Senses[0].Id, exampleId, new BetweenPosition(null, null), MoveKind.Reparent);
        elsewhere = (await Api.GetEntry(Entry2Id))!;
        var edited = elsewhere.Copy();
        edited.Senses[0].ExampleSentences.Single(e => e.Id == exampleId).Sentence["en"] = new RichString("theirs", "en");
        await Api.UpdateEntry(elsewhere, edited);

        var own = before.Copy();
        if (isRemoved) own.Senses[0].ExampleSentences.Clear();
        else own.Senses[0].ExampleSentences[0].Sentence["en"] = new RichString("mine", "en");
        own.CitationForm["en"] = "mine";
        await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();
        (await Api.GetEntry(Entry2Id))!.Senses[0].ExampleSentences.Single(e => e.Id == exampleId).Sentence["en"].GetPlainText().Should().Be("theirs");
        (await Api.GetEntry(Entry1Id))!.CitationForm["en"].Should().Be("Kevin");

        // What moved doesn't get in the way of the rest
        own = before.Copy();
        own.CitationForm["en"] = "mine";
        (await Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).CitationForm["en"].Should().Be("mine");
    }

    [Fact]
    public async Task UpdateEntry_OnlyIfUnchanged_SavesBesideOtherChanges()
    {
        var before = (await Api.GetEntry(Entry1Id))!;
        var elsewhere = before.Copy();
        elsewhere.CitationForm["en"] = "theirs";
        elsewhere.Senses[0].Definition["en"] = new RichString("the same");
        await Api.UpdateEntry(before, elsewhere);

        var own = before.Copy();
        own.Senses[0].Gloss["en"] = "mine";
        own.Senses[0].Definition["en"] = new RichString("the same");
        var saved = await Api.UpdateEntry(before, own, api: null, onlyIfStill: before);

        saved.Senses[0].Gloss["en"].Should().Be("mine");
        saved.CitationForm["en"].Should().Be("theirs");
    }

    [Fact]
    public async Task UpdateEntry_OnlyIfUnchanged_FormattingDoesNotReplaceANewerText()
    {
        var original = (await Api.GetEntry(Entry1Id))!;
        var withText = original.Copy();
        withText.Senses[0].Definition["en"] = new RichString("text", "en");
        var before = await Api.UpdateEntry(original, withText);
        var elsewhere = before.Copy();
        elsewhere.Senses[0].Definition["en"] = new RichString("theirs", "en");
        await Api.UpdateEntry(before, elsewhere);

        var own = before.Copy();
        own.Senses[0].Definition["en"] = new RichString([new RichSpan { Text = "text", Ws = "en", Bold = RichTextToggle.On }]);
        await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();
        (await Api.GetEntry(Entry1Id))!.Senses[0].Definition["en"].GetPlainText().Should().Be("theirs");
    }

    [Fact]
    public async Task UpdateEntry_OnlyIfUnchanged_KeepsAMeaningThatGotAnExample()
    {
        var before = (await Api.GetEntry(Entry1Id))!;
        var elsewhere = before.Copy();
        var sense = elsewhere.Senses[0];
        sense.ExampleSentences.Add(new() { Id = Guid.NewGuid(), SenseId = sense.Id, Sentence = { { "en", new RichString("theirs", "en") } } });
        await Api.UpdateEntry(before, elsewhere);

        var own = before.Copy();
        own.Senses.RemoveAt(0);
        await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();
        (await Api.GetEntry(Entry1Id))!.Senses[0].ExampleSentences.Should().HaveCount(before.Senses[0].ExampleSentences.Count + 1);
    }

    [Fact]
    public async Task UpdateEntry_OnlyIfStill_ReplacesWhatWasSeenAndNothingNewer()
    {
        var before = (await Api.GetEntry(Entry1Id))!;
        var theirs = before.Copy();
        theirs.Senses[0].Gloss["en"] = "theirs";
        theirs.CitationForm["en"] = "theirs too";
        await Api.UpdateEntry(before, theirs);

        var own = before.Copy();
        own.Senses[0].Gloss["en"] = "mine";
        var refusal = await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();
        var seen = refusal.Which.Current;
        seen.Senses[0].Gloss["en"].Should().Be("theirs");

        var newer = seen.Copy();
        newer.Senses[0].Gloss["en"] = "newer";
        await Api.UpdateEntry(seen, newer);
        refusal = await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: seen)).Should().ThrowAsync<ChangedMeanwhileException>();
        refusal.Which.Current.Senses[0].Gloss["en"].Should().Be("newer");

        var saved = await Api.UpdateEntry(before, own, api: null, onlyIfStill: refusal.Which.Current);
        saved.Senses[0].Gloss["en"].Should().Be("mine");
        saved.CitationForm["en"].Should().Be("theirs too");
    }

    /// <summary>Links that go are the first step of a save</summary>
    [Fact]
    public async Task UpdateEntry_ThatFailsAfterALinkWasTakenOff_KeepsTheLink()
    {
        var complexForm = await Api.CreateEntry(new() { LexemeForm = { ["en"] = "complex form" } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, (await Api.GetEntry(Entry1Id))!));
        var before = (await Api.GetEntry(complexForm.Id))!;
        var after = before.Copy();
        after.Components.Clear();
        after.LexemeForm["en"] = "changed";
        after.ComplexFormTypes.Add(new() { Id = Guid.NewGuid(), Name = new() { ["en"] = "not there" } });

        await FluentActions.Awaiting(() => Api.UpdateEntry(before, after)).Should().ThrowAsync<Exception>();

        (await Api.GetEntry(complexForm.Id)).Should().BeEquivalentTo(before);
    }

    /// <summary>FieldWorks loses a text of only a space when the project is opened again</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task APatchWithATextWithoutText_TakesItAway(string nothing)
    {
        var entry = await Api.CreateEntry(new() { LexemeForm = { ["en"] = "word" }, CitationForm = { ["en"] = "cited" } });

        for (var i = 0; i < 2; i++) // The second time there is nothing to take away
        {
            await Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], nothing).Set(e => e.LiteralMeaning["en"], new RichString("", "en")));

            var updated = (await Api.GetEntry(entry.Id))!;
            updated.CitationForm.Values.Should().BeEmpty();
            updated.LiteralMeaning.Should().BeEmpty();
        }
    }

    /// <summary>Editing what moved to another entry is saved there, or refused as a whole, as any edit of it</summary>
    protected virtual bool EditsWhatMoved => true;

    [Fact]
    public async Task UpdateEntry_OnlyIfStill_ReplacesWhatWasSeenInASenseThatMovedToAnotherEntry()
    {
        var before = (await Api.GetEntry(Entry1Id))!;
        var senseId = before.Senses[0].Id;
        await Api.MoveSense(Entry2Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        var elsewhere = (await Api.GetEntry(Entry2Id))!;
        var edited = elsewhere.Copy();
        edited.Senses.Single(s => s.Id == senseId).Gloss["en"] = "theirs";
        await Api.UpdateEntry(elsewhere, edited);

        var own = before.Copy();
        own.Senses[0].Gloss["en"] = "mine";
        var refusal = await FluentActions.Awaiting(() => Api.UpdateEntry(before, own, api: null, onlyIfStill: before)).Should().ThrowAsync<ChangedMeanwhileException>();
        var save = () => Api.UpdateEntry(before, own, api: null, onlyIfStill: refusal.Which.Current);
        if (EditsWhatMoved) await save();
        else await save.Should().ThrowAsync<SyncObjectException>();
        (await Api.GetEntry(Entry2Id))!.Senses.Single(s => s.Id == senseId).Gloss["en"].Should().Be(EditsWhatMoved ? "mine" : "theirs");
    }

    [Fact]
    public async Task DeleteEntry_OnlyIfStill_KeepsAnEntryThatGotMore()
    {
        var seen = (await Api.GetEntry(Entry1Id))!;
        var more = seen.Copy();
        more.Senses[0].Gloss["en"] = "theirs";
        await Api.UpdateEntry(seen, more);

        await FluentActions.Awaiting(() => Api.DeleteEntry(Entry1Id, seen)).Should().ThrowAsync<ChangedMeanwhileException>();
        var current = await Api.GetEntry(Entry1Id);
        current!.Senses[0].Gloss["en"].Should().Be("theirs");

        await Api.DeleteEntry(Entry1Id, current);
        (await Api.GetEntry(Entry1Id)).Should().BeNull();
    }
}
