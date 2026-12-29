using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.ExampleSentences;
using MiniLcm.Media;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Two devices edit the same word without knowing of each other. Their changes are replayed one after the other here,
/// as if the second device's had just arrived. The API can't make most of these, because it checks what it knows first.
/// </summary>
public class ChangesFromTwoDevicesTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private CrdtMiniLcmApi Api => fixture.Api;

    private async Task Receive(params IChange[] changes) => await fixture.DataModel.AddChanges(Guid.NewGuid(), changes);

    private async Task<Entry> CreateWord() => await Api.CreateEntry(new Entry
    {
        LexemeForm = { ["en"] = "apple" },
        Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "fruit" } }]
    });

    private async Task<Sense> GetSense(Entry entry) => (await Api.GetEntry(entry.Id))!.Senses.Single();

    private async Task<SemanticDomain> CreateDomain(string code) => await Api.CreateSemanticDomain(
        new SemanticDomain { Id = Guid.NewGuid(), Code = code, Abbreviation = { ["en"] = code }, Name = { ["en"] = code } });

    private async Task<Publication> CreatePublication(string name) => await Api.CreatePublication(
        new Publication { Id = Guid.NewGuid(), Name = { ["en"] = name } });

    private static Translation Translation(string text) =>
        new() { Id = Guid.NewGuid(), Text = { ["en"] = new RichString(text, "en") } };

    private async Task<(Entry Entry, ExampleSentence Example)> CreateExample(params Translation[] translations)
    {
        var entry = await CreateWord();
        var example = await Api.CreateExampleSentence(entry.Id, entry.Senses[0].Id, new ExampleSentence
        {
            Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("We ate an apple", "en") }, Translations = [.. translations]
        });
        return (entry, example);
    }

    private async Task<string[]> GetTranslations(Entry entry) =>
        [.. (await GetSense(entry)).ExampleSentences.Single().Translations.Select(t => t.Text["en"].GetPlainText())];

    // An item that is on a word but no longer in the project can't be synced to FieldWorks

    [Fact]
    public async Task ASemanticDomainThatWasDeletedMeanwhile_IsNotAddedToASense()
    {
        var entry = await CreateWord();
        var kept = await CreateDomain("1.1");
        var deleted = await CreateDomain("1.2");
        await Api.DeleteSemanticDomain(deleted.Id);

        await Receive(
            new AddSemanticDomainChange(kept, entry.Senses[0].Id),
            new AddSemanticDomainChange(deleted, entry.Senses[0].Id));

        (await GetSense(entry)).SemanticDomains.Should().ContainSingle().Which.Id.Should().Be(kept.Id);
    }

    [Fact]
    public async Task ASemanticDomainThatWasDeletedMeanwhile_DoesNotReplaceTheOldOne()
    {
        var entry = await CreateWord();
        var old = await CreateDomain("2.1");
        var other = await CreateDomain("2.2");
        var deleted = await CreateDomain("2.3");
        await Receive(new AddSemanticDomainChange(old, entry.Senses[0].Id), new AddSemanticDomainChange(other, entry.Senses[0].Id));
        await Api.DeleteSemanticDomain(deleted.Id);

        await Receive(new ReplaceSemanticDomainChange(old.Id, deleted, entry.Senses[0].Id));

        (await GetSense(entry)).SemanticDomains.Should().ContainSingle().Which.Id.Should().Be(other.Id);
    }

    [Fact]
    public async Task APublicationThatWasDeletedMeanwhile_IsNotAddedToAnEntry()
    {
        var entry = await CreateWord();
        var kept = await CreatePublication("School");
        var deleted = await CreatePublication("Pocket");
        await Api.DeletePublication(deleted.Id);

        await Receive(new AddPublicationChange(entry.Id, kept), new AddPublicationChange(entry.Id, deleted));
        await Receive(new ReplacePublicationChange(entry.Id, deleted, Guid.NewGuid()));

        (await Api.GetEntry(entry.Id))!.PublishIn.Select(p => p.Id).Should().Contain(kept.Id).And.NotContain(deleted.Id);
    }

    [Fact]
    public async Task AComplexFormTypeThatWasDeletedMeanwhile_IsNotAddedToAnEntry()
    {
        var entry = await CreateWord();
        var kept = await Api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { ["en"] = "Compound" } });
        var deleted = await Api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { ["en"] = "Idiom" } });
        await Api.DeleteComplexFormType(deleted.Id);

        await Receive(new AddComplexFormTypeChange(entry.Id, kept), new AddComplexFormTypeChange(entry.Id, deleted));

        (await Api.GetEntry(entry.Id))!.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(kept.Id);
    }

    [Fact]
    public async Task RemovingASemanticDomain_LeavesTheOthers()
    {
        var entry = await CreateWord();
        var (kept, removed) = (await CreateDomain("4.1"), await CreateDomain("4.2"));
        await Receive(new AddSemanticDomainChange(kept, entry.Senses[0].Id), new AddSemanticDomainChange(removed, entry.Senses[0].Id));

        await Receive(new RemoveSemanticDomainChange(removed.Id, entry.Senses[0].Id));

        (await GetSense(entry)).SemanticDomains.Should().ContainSingle().Which.Id.Should().Be(kept.Id);
    }

    [Fact]
    public async Task AMovedSenseOrExample_GetsItsPlace()
    {
        var (from, example) = await CreateExample();
        var to = await CreateWord();
        var last = await Api.CreateSense(to.Id, new Sense { Id = Guid.NewGuid(), Order = 9 });
        var lastExample = await Api.CreateExampleSentence(to.Id, last.Id, new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("last", "en") } });

        await Receive(new MoveExampleSentenceToSenseChange(example.Id, last.Id, lastExample.Order - 0.5), new MoveSenseToEntryChange(from.Senses[0].Id, to.Id, last.Order - 0.5));

        var senses = (await Api.GetEntry(to.Id))!.Senses;
        senses.Select(s => s.Id).Should().Equal(to.Senses[0].Id, from.Senses[0].Id, last.Id);
        senses[2].ExampleSentences.Select(e => e.Id).Should().Equal(example.Id, lastExample.Id);
    }

    /// <summary>It would be nowhere to be seen, and FieldWorks couldn't take it</summary>
    [Fact]
    public async Task ASenseOrExampleThatIsMovedIntoSomethingDeleted_IsDeletedToo()
    {
        var (from, example) = await CreateExample();
        var deleted = await CreateWord();
        await Api.DeleteEntry(deleted.Id);

        await Receive(new MoveExampleSentenceToSenseChange(example.Id, deleted.Senses[0].Id, 1), new MoveSenseToEntryChange(from.Senses[0].Id, deleted.Id, 1));

        (await fixture.DataModel.GetLatest<ExampleSentence>(example.Id))!.DeletedAt.Should().NotBeNull();
        (await fixture.DataModel.GetLatest<Sense>(from.Senses[0].Id))!.DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task RemovingAPublicationOrType_LeavesTheOthers()
    {
        var entry = await CreateWord();
        var (kept, removed) = (await CreatePublication("Pocket 2"), await CreatePublication("School 2"));
        var (keptType, removedType) = (await Type("Compound 2"), await Type("Idiom 2"));
        await Receive(new AddPublicationChange(entry.Id, kept), new AddPublicationChange(entry.Id, removed), new AddComplexFormTypeChange(entry.Id, keptType), new AddComplexFormTypeChange(entry.Id, removedType));

        await Receive(new RemovePublicationChange(entry.Id, removed.Id), new RemoveComplexFormTypeChange(entry.Id, removedType.Id));

        var after = (await Api.GetEntry(entry.Id))!;
        after.PublishIn.Select(p => p.Id).Should().Contain(kept.Id).And.NotContain(removed.Id);
        after.ComplexFormTypes.Select(t => t.Id).Should().Equal(keptType.Id);

        Task<ComplexFormType> Type(string name) => Api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { ["en"] = name } });
    }

    [Fact]
    public async Task APartOfSpeechThatWasDeletedMeanwhile_LeavesTheSenseWithoutOne()
    {
        var entry = await CreateWord();
        var deleted = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "Noun" } });
        await Api.DeletePartOfSpeech(deleted.Id);
        var added = new Sense { Id = Guid.NewGuid(), PartOfSpeechId = deleted.Id };

        await Receive(new SetPartOfSpeechChange(entry.Senses[0].Id, deleted.Id), new CreateSenseChange(added, entry.Id));

        var senses = (await Api.GetEntry(entry.Id))!.Senses;
        senses.Should().HaveCount(2).And.OnlyContain(s => s.PartOfSpeechId == null && s.PartOfSpeech == null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APartOfSpeech_IsTakenAwayByNoneAndByADeletedOne(bool byADeletedOne)
    {
        var entry = await CreateWord();
        var (noun, deleted) = (await PartOfSpeech("Noun"), await PartOfSpeech("Verb"));
        await Api.DeletePartOfSpeech(deleted.Id);
        await Receive(new SetPartOfSpeechChange(entry.Senses[0].Id, noun.Id));
        (await GetSense(entry)).PartOfSpeechId.Should().Be(noun.Id);

        await Receive(new SetPartOfSpeechChange(entry.Senses[0].Id, byADeletedOne ? deleted.Id : null));

        var sense = await GetSense(entry);
        (sense.PartOfSpeechId, sense.PartOfSpeech).Should().Be((null, null));

        Task<PartOfSpeech> PartOfSpeech(string name) => Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = name } });
    }

    [Fact]
    public async Task ANewSenseKeepsOnlyTheSemanticDomainsThatStillExist()
    {
        var entry = await CreateWord();
        var kept = await CreateDomain("3.1");
        var deleted = await CreateDomain("3.2");
        await Api.DeleteSemanticDomain(deleted.Id);
        var added = new Sense { Id = Guid.NewGuid(), SemanticDomains = [deleted, kept] };

        await Receive(new CreateSenseChange(added, entry.Id));

        var sense = await Api.GetSense(entry.Id, added.Id);
        sense!.SemanticDomains.Should().ContainSingle().Which.Id.Should().Be(kept.Id);
    }

    [Fact]
    public async Task WhatIsAddedToADeletedWord_IsDeletedToo()
    {
        var entry = await CreateWord();
        var otherEntry = await CreateWord();
        await Api.DeleteEntry(entry.Id);
        await Api.DeleteSense(otherEntry.Id, otherEntry.Senses[0].Id);
        var sense = new Sense { Id = Guid.NewGuid() };
        var example = new ExampleSentence { Id = Guid.NewGuid() };

        await Receive(new CreateSenseChange(sense, entry.Id), new CreateExampleSentenceChange(example, otherEntry.Senses[0].Id));

        (await fixture.DataModel.GetLatest<Sense>(sense.Id))!.DeletedAt.Should().NotBeNull();
        (await fixture.DataModel.GetLatest<ExampleSentence>(example.Id))!.DeletedAt.Should().NotBeNull();
        (await Api.GetEntry(otherEntry.Id))!.Senses.Should().BeEmpty();
    }

    [Fact]
    public async Task WhatBothDevicesAdded_IsThereOnce()
    {
        var entry = await CreateWord();
        var domain = await CreateDomain("4.1");
        var publication = await CreatePublication("Learners");
        var type = await Api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { ["en"] = "Derivative" } });
        IChange[] additions =
        [
            new AddSemanticDomainChange(domain, entry.Senses[0].Id),
            new AddPublicationChange(entry.Id, publication),
            new AddComplexFormTypeChange(entry.Id, type)
        ];

        await Receive(additions);
        await Receive(additions);

        var actual = (await Api.GetEntry(entry.Id))!;
        actual.Senses.Single().SemanticDomains.Should().ContainSingle(d => d.Id == domain.Id);
        actual.PublishIn.Should().ContainSingle(p => p.Id == publication.Id);
        actual.ComplexFormTypes.Should().ContainSingle(t => t.Id == type.Id);
    }

    [Fact]
    public async Task ReplacingAnItemByOneThatIsAlreadyThere_KeepsItOnceAndTheOthersToo()
    {
        var entry = await CreateWord();
        var senseId = entry.Senses[0].Id;
        SemanticDomain[] domains = [await CreateDomain("5.1"), await CreateDomain("5.2"), await CreateDomain("5.3")];
        Publication[] publications = [await CreatePublication("A"), await CreatePublication("B"), await CreatePublication("C")];
        await Receive([
            .. domains.Select(d => new AddSemanticDomainChange(d, senseId)),
            .. publications.Select(p => new AddPublicationChange(entry.Id, p))
        ]);

        await Receive(
            new ReplaceSemanticDomainChange(domains[0].Id, domains[1], senseId),
            new ReplacePublicationChange(entry.Id, publications[1], publications[0].Id));

        var actual = (await Api.GetEntry(entry.Id))!;
        actual.Senses.Single().SemanticDomains.Select(d => d.Id).Should().BeEquivalentTo([domains[1].Id, domains[2].Id]);
        actual.PublishIn.Select(p => p.Id).Where(id => publications.Any(p => p.Id == id))
            .Should().BeEquivalentTo([publications[1].Id, publications[2].Id]);
    }

    [Fact]
    public async Task ATranslationEdit_ChangesOnlyThatTranslation()
    {
        var (first, second) = (Translation("first"), Translation("second"));
        var (entry, example) = await CreateExample(first, second);

        await Receive(new UpdateTranslationChange(example.Id, second.Id,
            new JsonPatchDocument<Translation>().Replace(t => t.Text["en"], new RichString("edited", "en"))));
        (await GetTranslations(entry)).Should().Equal("first", "edited");

        await Receive(new RemoveTranslationChange(example.Id, second.Id));
        (await GetTranslations(entry)).Should().Equal("first");
    }

    [Fact]
    public async Task AnEditOfATranslationThatWasDeletedMeanwhile_ChangesNoOther()
    {
        var (deleted, other) = (Translation("deleted"), Translation("other"));
        var (entry, example) = await CreateExample(deleted, other);
        await Api.RemoveTranslation(entry.Id, entry.Senses[0].Id, example.Id, deleted.Id);

        await Receive(new UpdateTranslationChange(example.Id, deleted.Id,
            new JsonPatchDocument<Translation>().Replace(t => t.Text["en"], new RichString("edited", "en"))));

        (await GetTranslations(entry)).Should().Equal("other");
    }

    [Fact]
    public async Task ATranslationAddedTwice_IsThereOnceWithTheLaterText()
    {
        var (added, other) = (Translation("early"), Translation("other"));
        var (entry, example) = await CreateExample(other);

        await Receive(new AddTranslationChange(example.Id, added));
        await Receive(new AddTranslationChange(example.Id, new Translation { Id = added.Id, Text = { ["en"] = new RichString("late", "en") } }));

        (await GetTranslations(entry)).Should().Equal("other", "late");
    }

    [Fact]
    public async Task ASecondMainPublication_BecomesAnOrdinaryOne()
    {
        var main = await Api.GetPublications().SingleOrDefaultAsync(p => p.IsMain);
        if (main is null)
        {
            var created = Guid.NewGuid();
            await Receive(new CreatePublicationChange(created, new MultiString { ["en"] = "Main" }, true));
            main = (await Api.GetPublication(created))!;
            main.IsMain.Should().BeTrue();
        }
        var second = await CreatePublication("Also main");
        var third = Guid.NewGuid();

        await Receive(new SetMainPublicationChange(second.Id), new CreatePublicationChange(third, new MultiString { ["en"] = "Third" }, true));

        (await Api.GetPublications().Where(p => p.IsMain).ToArrayAsync()).Should().ContainSingle().Which.Id.Should().Be(main.Id);
        (await Api.GetPublication(third)).Should().NotBeNull();
    }

    [Fact]
    public async Task PictureChanges_ReachTheRightPicture_AndDoNothingWhenItIsGone()
    {
        var entry = await CreateWord();
        var senseId = entry.Senses[0].Id;
        Picture[] pictures = [NewPicture("one"), NewPicture("two"), NewPicture("three")];
        await Receive([.. pictures.Select(p => new CreateSensePictureChange(p, senseId))]);
        (await GetCaptions(entry)).Should().Equal("one", "two", "three");

        await Receive(new UpdateSensePictureChange(pictures[1].Id, senseId,
            new JsonPatchDocument<Picture>().Replace(p => p.Caption["en"], new RichString("edited", "en"))));
        (await GetCaptions(entry)).Should().Equal("one", "edited", "three");

        await Receive(new ReorderSensePictureChange(pictures[0].Id, senseId, 10));
        (await GetCaptions(entry)).Should().Equal("edited", "three", "one");

        await Receive(new RemoveSensePictureChange(pictures[1].Id, senseId));
        (await GetCaptions(entry)).Should().Equal("three", "one");

        // the second device still had it
        await Receive(
            new ReorderSensePictureChange(pictures[1].Id, senseId, 20),
            new UpdateSensePictureChange(pictures[1].Id, senseId,
                new JsonPatchDocument<Picture>().Replace(p => p.Caption["en"], new RichString("late", "en"))));
        (await GetCaptions(entry)).Should().Equal("three", "one");

        static Picture NewPicture(string caption) => new()
        {
            Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = { ["en"] = new RichString(caption, "en") }
        };
    }

    private async Task<string[]> GetCaptions(Entry entry) =>
        [.. (await GetSense(entry)).Pictures.Select(p => p.Caption["en"].GetPlainText())];

    [Fact]
    public async Task ACommentOnAThreadThatWasDeletedMeanwhile_IsDeletedToo()
    {
        var thread = new CommentThread { Id = Guid.NewGuid(), SubjectId = Guid.NewGuid(), SubjectType = SubjectType.Entry };
        var comment = new UserComment { Id = Guid.NewGuid(), CommentThreadId = thread.Id, Text = "too late" };
        await Receive(new CreateCommentThreadChange(thread), new DeleteChange<CommentThread>(thread.Id));

        await Receive(new CreateUserCommentChange(comment));

        (await fixture.DataModel.GetLatest<UserComment>(comment.Id))!.DeletedAt.Should().NotBeNull();
    }

    /// <summary>An unknown one is for example from a newer version, with a change that this one can't read</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ALinkWithAnEntryThatIsDeletedOrUnknown_IsDeleted(bool isTheOtherOne, bool isKnown)
    {
        var (entry, gone) = (await CreateWord(), isKnown ? (await CreateWord()).Id : Guid.NewGuid());
        if (isKnown) await Api.DeleteEntry(gone);
        var (from, to) = isTheOtherOne ? (entry.Id, gone) : (gone, entry.Id);
        var (component, variant) = (Guid.NewGuid(), Guid.NewGuid());

        await Receive(new AddEntryComponentChange(component, 1, from, to), new AddVariantChange(variant, from, to));

        (await fixture.DataModel.GetLatest<ComplexFormComponent>(component))!.DeletedAt.Should().NotBeNull();
        (await fixture.DataModel.GetLatest<Variant>(variant))!.DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task ALinkToASenseThatWasDeletedMeanwhile_IsDeleted()
    {
        var (entry, other) = (await CreateWord(), await CreateWord());
        var senseId = other.Senses[0].Id;
        await Api.DeleteSense(other.Id, senseId);
        var (component, variant) = (Guid.NewGuid(), Guid.NewGuid());

        await Receive(new AddEntryComponentChange(component, 1, entry.Id, other.Id, senseId), new AddVariantChange(variant, entry.Id, other.Id, senseId));

        (await fixture.DataModel.GetLatest<ComplexFormComponent>(component))!.DeletedAt.Should().NotBeNull();
        (await fixture.DataModel.GetLatest<Variant>(variant))!.DeletedAt.Should().NotBeNull();
    }

    /// <summary>FieldWorks can't have an object twice, so the sync would stop there</summary>
    [Fact]
    public async Task APictureThatBothAdded_IsThereOnce()
    {
        var entry = await CreateWord();
        var picture = new Picture { Id = Guid.NewGuid(), MediaUri = MediaUri.NotFound };

        await Receive(new CreateSensePictureChange(picture, entry.Senses[0].Id));
        await Receive(new CreateSensePictureChange(picture, entry.Senses[0].Id));

        (await GetSense(entry)).Pictures.Should().ContainSingle();
    }

    [Fact]
    public async Task PicturesWithoutAnId_GetOneEach()
    {
        var entry = await CreateWord();

        await Receive(Picture("one"), Picture("two"));

        (await GetSense(entry)).Pictures.Select(p => p.Caption["en"].GetPlainText()).Should().Equal("one", "two");

        CreateSensePictureChange Picture(string caption) => new(new Picture { MediaUri = MediaUri.NotFound, Caption = { ["en"] = new RichString(caption, "en") } }, entry.Senses[0].Id);
    }

    [Fact]
    public async Task APictureWhoseOrderWasPatched_IsMoved()
    {
        var entry = await CreateWord();
        var (senseId, first, second) = (entry.Senses[0].Id, Guid.NewGuid(), Guid.NewGuid());
        await Receive(new CreateSensePictureChange(new Picture { Id = first, MediaUri = MediaUri.NotFound }, senseId), new CreateSensePictureChange(new Picture { Id = second, MediaUri = MediaUri.NotFound }, senseId));

        await Receive(new UpdateSensePictureChange(first, senseId, new JsonPatchDocument<Picture>().Replace(p => p.Order, 100)));

        (await GetSense(entry)).Pictures.Select(p => p.Id).Should().Equal(second, first);
    }
}
