using System.Data;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Objects;
using LcmCrdt.Utils;
using MiniLcm.Exceptions;
using MiniLcm.Media;
using MiniLcm.Project;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Resource;

namespace LcmCrdt.Tests;

public class EntryRestoreTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly List<MiniLcmApiFixture> _otherDevices = [];
    private CrdtMiniLcmApi Api => _fixture.Api;
    private EntryRestoreService Service => _fixture.GetService<EntryRestoreService>();

    public Task InitializeAsync() => _fixture.InitializeAsync();

    public async Task DisposeAsync()
    {
        foreach (var device in _otherDevices) await device.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    private async Task<MiniLcmApiFixture> AddSyncedDevice()
    {
        var device = MiniLcmApiFixture.Create(seedWs: false);
        await device.InitializeAsync();
        _otherDevices.Add(device);
        await SyncWith(device);
        return device;
    }

    private async Task SyncWith(MiniLcmApiFixture device) => await _fixture.DataModel.SyncWith(device.DataModel);

    private async Task<Entry> CreateEntry(string headword, params Sense[] senses) =>
        await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = headword }, Senses = [.. senses] }, CreateEntryOptions.AsIs);

    private static Sense NewSense(string gloss, params string[] examples) => new()
    {
        Id = Guid.NewGuid(),
        Gloss = { ["en"] = gloss },
        ExampleSentences = [.. examples.Select(e => new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString(e, "en") } })],
    };

    private async Task<int> CommitCount() => await _fixture.DbContext.Set<SIL.Harmony.Commit>().ToAsyncEnumerable().CountAsync();

    private static void AssertSame(Entry? actual, Entry expected) =>
        actual.Should().BeEquivalentTo(expected, options => options.WithStrictOrdering());

    #region Nothing is forgotten

    // Every object type is either brought back with its entry or has a reason not to be.
    private static readonly Dictionary<Type, string?> RestoredWithTheEntry = new()
    {
        [typeof(Entry)] = null,
        [typeof(Sense)] = null,
        [typeof(ExampleSentence)] = null,
        [typeof(ComplexFormComponent)] = null,
        [typeof(Variant)] = null,
        [typeof(CommentThread)] = "stays when its subject is deleted",
        [typeof(UserComment)] = "stays when its subject is deleted",
        [typeof(ReviewMark)] = "stays when its word is deleted, and then asks for another check",
        [typeof(PartOfSpeech)] = "belongs to the project",
        [typeof(Publication)] = "belongs to the project",
        [typeof(SemanticDomain)] = "belongs to the project",
        [typeof(ComplexFormType)] = "belongs to the project",
        [typeof(VariantType)] = "belongs to the project",
        [typeof(CustomFieldDefinition)] = "belongs to the project",
        [typeof(ReversalEntry)] = "keeps the ids of deleted senses, so a restored one is linked again",
        [typeof(MorphType)] = "belongs to the project",
        [typeof(WritingSystem)] = "belongs to the project",
        [typeof(CustomView)] = "belongs to the project",
        [typeof(ViewAssignment)] = "belongs to the project",
        [typeof(Plugin)] = "belongs to the project",
        [typeof(RemoteResource<LcmFileMetadata>)] = "belongs to the project",
    };

    [Fact]
    public void EveryObjectTypeIsConsidered()
    {
        _fixture.HarmonyConfig.ObjectTypes.Should().BeEquivalentTo(RestoredWithTheEntry.Keys,
            $"a new object type that belongs to an entry must be restored by {nameof(EntryRestoreService)} and be in {nameof(CreateFullEntry)}");
    }

    [Fact]
    public async Task RestoresEverything()
    {
        var before = await CreateFullEntry();
        AssertEveryPropertyIsSet(before);

        await Api.DeleteEntry(before.Id);
        (await Api.GetEntry(before.Id)).Should().BeNull();
        var restored = await Service.RestoreEntry(before.Id);

        restored.LeftOut.Should().BeEmpty();
        AssertSame(restored.Entry, before);
        await _fixture.DataModel.RegenerateSnapshots();
        AssertSame(await Api.GetEntry(before.Id), before);
    }

    [Fact]
    public async Task ACustomFieldDeletedInTheMeantime_DoesNotStopTheRestore()
    {
        var before = await CreateFullEntry();
        await Api.DeleteEntry(before.Id);
        await Api.DeleteCustomFieldDefinition(before.CustomFields!.Texts.Keys.Single());

        await Service.RestoreEntry(before.Id);

        before.CustomFields = new();
        AssertSame(await Api.GetEntry(before.Id), before);
        await _fixture.DataModel.RegenerateSnapshots();
        AssertSame(await Api.GetEntry(before.Id), before);
    }

    private async Task<Entry> CreateFullEntry()
    {
        var complexForm = await CreateEntry("complex form");
        var component = await CreateEntry("component", NewSense("component sense"));
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        var domain = await Api.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "1.1", Name = { ["en"] = "Sky" } });
        var publication = await Api.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { ["en"] = "Main" } });
        var type = await Api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { ["en"] = "Compound" } });
        var variant = await CreateEntry("variant");
        var mainEntry = await CreateEntry("main entry", NewSense("main sense"));
        VariantType[] variantTypes = [await CreateVariantType("Spelling"), await CreateVariantType("Dialectal")];
        RichMultiString Rich(string text) => new() { ["en"] = new RichString(text, "en") };
        var entryField = await CreateCustomField(CustomFieldClass.Entry);
        var senseField = await CreateCustomField(CustomFieldClass.Sense);
        var exampleField = await CreateCustomField(CustomFieldClass.ExampleSentence);
        CustomFieldValues CustomText(Guid fieldId, string text) => new() { Texts = { [fieldId] = Rich(text) } };
        var id = Guid.NewGuid();
        var sense = new Sense
        {
            Id = Guid.NewGuid(),
            Gloss = { ["en"] = "gloss" },
            Definition = Rich("definition"),
            PartOfSpeech = partOfSpeech,
            PartOfSpeechId = partOfSpeech.Id,
            SemanticDomains = [domain],
            Pictures = [new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = Rich("caption") }],
            CustomFields = CustomText(senseField, "custom sense text"),
            ExampleSentences =
            [
                new ExampleSentence
                {
                    Id = Guid.NewGuid(),
                    Sentence = Rich("sentence"),
                    Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich("translation") }],
                    Reference = new RichString("reference", "en"),
                    CustomFields = CustomText(exampleField, "custom example text"),
                }
            ],
        };
        // The entry is their third homograph
        await CreateEntry("citation");
        await CreateEntry("citation");
        await Api.CreateEntry(new Entry
        {
            Id = id,
            CustomFields = CustomText(entryField, "custom entry text"),
            LexemeForm = { ["en"] = "lexeme" },
            CitationForm = { ["en"] = "citation" },
            LiteralMeaning = Rich("literal"),
            Note = Rich("note"),
            MorphType = MorphTypeKind.Root,
            HomographNumber = 3,
            Senses = [sense, NewSense("second", "one", "two")],
            PublishIn = [publication],
            ComplexFormTypes = [type],
            Components =
            [
                new() { Id = Guid.NewGuid(), ComplexFormEntryId = id, ComponentEntryId = component.Id, ComponentSenseId = component.Senses[0].Id },
                new() { Id = Guid.NewGuid(), ComplexFormEntryId = id, ComponentEntryId = component.Id },
            ],
            ComplexForms =
            [
                new() { Id = Guid.NewGuid(), ComplexFormEntryId = complexForm.Id, ComponentEntryId = id, ComponentSenseId = sense.Id },
                new() { Id = Guid.NewGuid(), ComplexFormEntryId = complexForm.Id, ComponentEntryId = id },
            ],
            VariantOf = [NewVariant(id, mainEntry.Id, mainEntry.Senses[0].Id), NewVariant(id, mainEntry.Id)],
            Variants = [NewVariant(variant.Id, id, sense.Id), NewVariant(variant.Id, id)],
        }, CreateEntryOptions.AsIs);
        return (await Api.GetEntry(id))!;

        Variant NewVariant(Guid variantId, Guid mainId, Guid? mainSenseId = null) => new()
        {
            Id = Guid.NewGuid(),
            VariantEntryId = variantId,
            MainEntryId = mainId,
            MainSenseId = mainSenseId,
            Types = [variantTypes[1].ToRef(), variantTypes[0].ToRef()],
            HideMinorEntry = true,
            Comment = Rich("comment"),
        };
    }

    private async Task<Guid> CreateCustomField(string @class)
    {
        var id = CustomFieldDefinition.MakeId(@class, CustomFieldType.PlainMultiText, "Test");
        await Api.CreateCustomFieldDefinition(new CustomFieldDefinition
        {
            Id = id,
            Class = @class,
            Type = CustomFieldType.PlainMultiText,
            Name = "Test",
            Label = "Test",
        });
        return id;
    }

    private async Task<VariantType> CreateVariantType(string name) =>
        await Api.CreateVariantType(new VariantType { Id = Guid.NewGuid(), Name = new() { ["en"] = name } });

    // Fails for a new property until CreateFullEntry sets it, which makes RestoresEverything compare it.
    private static void AssertEveryPropertyIsSet(Entry entry)
    {
        string[] notContent =
        [
            nameof(IObjectWithId.DeletedAt), nameof(IMergeable.Merged), nameof(IMergeable.FromMerged), nameof(IMergeable.MergedHere),
            // copied from FieldWorks again by the next sync
            nameof(Sense.ParentSenseId),
        ];
        foreach (var obj in new object[] { entry, entry.Senses[0], entry.Senses[0].ExampleSentences[0], entry.Senses[0].Pictures[0], entry.VariantOf.Single(v => v.MainSenseId is not null) })
        {
            foreach (var property in obj.GetType().GetProperties().Where(p => p.CanWrite && !notContent.Contains(p.Name)))
            {
                var value = property.GetValue(obj);
                var isSet = value switch
                {
                    null => false,
                    System.Collections.IEnumerable items => items.Cast<object>().Any(),
                    CustomFieldValues values => values.Texts.Count > 0,
                    _ => !value.Equals(property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null),
                };
                isSet.Should().BeTrue($"{obj.GetType().Name}.{property.Name} must be set in {nameof(CreateFullEntry)}, so that this test shows it is restored");
            }
        }
    }

    #endregion

    #region One device

    [Fact]
    public async Task WritesOneLabelledCommit()
    {
        var entry = await CreateEntry("word", [.. Enumerable.Range(0, 60).Select(i => NewSense($"sense {i}", "example"))]);
        await Api.DeleteEntry(entry.Id);
        var commits = await CommitCount();

        await Service.RestoreEntry(entry.Id);

        (await CommitCount()).Should().Be(commits + 1);
        var activity = (await _fixture.GetService<HistoryService>().ProjectActivity(0, 1))[0];
        activity.Changes.Should().HaveCount(121);
        activity.Metadata[CommitHelpers.RestoredEntryProp].Should().Be(entry.Id.ToString());
        activity.ChangeName.Should().Be("Restore entry");
    }

    [Fact]
    public async Task HistoryCallsItARestore()
    {
        var entry = await CreateEntry("word", NewSense("gloss"));
        await Api.DeleteEntry(entry.Id);
        await Service.RestoreEntry(entry.Id);
        var history = _fixture.GetService<HistoryService>();

        var entryHistory = await history.GetHistory(entry.Id);
        entryHistory.Select(h => h.ChangeName).Should().Equal("Create entry", "Delete entry", "Restore entry");
        (await history.GetHistory(entry.Senses[0].Id))[^1].ChangeName.Should().Be("Restore sense");
        (await history.LoadChangeContext(entryHistory[^1].CommitId, 0)).ChangeName.Should().Be("Restore entry");
    }

    [Fact]
    public async Task DoesNothingWhenTheEntryIsNotDeleted()
    {
        var entry = await CreateEntry("word", NewSense("sense"));
        await Api.DeleteEntry(entry.Id);
        await Service.RestoreEntry(entry.Id);
        await Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        var commits = await CommitCount();

        var again = await Service.RestoreEntry(entry.Id);

        again.Entry.Senses.Should().BeEmpty();
        (await CommitCount()).Should().Be(commits);
    }

    [Fact]
    public async Task RestoringTwiceAtOnce_GivesTheSameEntry()
    {
        var entry = await CreateFullEntry();
        await Api.DeleteEntry(entry.Id);

        await Task.WhenAll(Service.RestoreEntry(entry.Id), Service.RestoreEntry(entry.Id));

        AssertSame(await Api.GetEntry(entry.Id), entry);
    }

    [Fact]
    public async Task UnknownEntry_Throws()
    {
        await Service.Awaiting(s => s.RestoreEntry(Guid.NewGuid())).Should().ThrowAsync<NotFoundException>();
        (await Service.GetDeletedEntry(Guid.NewGuid())).Should().BeNull();
    }

    [Theory]
    [InlineData(UserProjectRole.Observer)]
    [InlineData(UserProjectRole.Commenter)]
    public async Task RolesThatCannotEdit_CannotRestore(UserProjectRole role)
    {
        var entry = await CreateEntry("word");
        await Api.DeleteEntry(entry.Id);
        await _fixture.GetService<CurrentProjectService>().UpdateUserRole(role);

        await Service.Awaiting(s => s.RestoreEntry(entry.Id)).Should().ThrowAsync<ReadOnlyException>();
        (await Api.GetEntry(entry.Id)).Should().BeNull();
    }

    [Fact]
    public async Task PartsRemovedBeforeTheEntry_StayRemoved()
    {
        var other = await CreateEntry("other");
        var entry = await CreateEntry("word", NewSense("keep", "keep", "remove"), NewSense("remove", "gone too"));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, other));
        entry = (await Api.GetEntry(entry.Id))!;
        await Api.DeleteComplexFormComponent(entry.Components[0]);
        await Api.DeleteExampleSentence(entry.Id, entry.Senses[0].Id, entry.Senses[0].ExampleSentences[1].Id);
        await Api.DeleteSense(entry.Id, entry.Senses[1].Id);
        var before = (await Api.GetEntry(entry.Id))!;

        await Api.DeleteEntry(entry.Id);
        var restored = await Service.RestoreEntry(entry.Id);

        AssertSame(restored.Entry, before);
        restored.LeftOut.Should().BeEmpty();
    }

    [Fact]
    public async Task PartsMovedAway_StayWhereTheyAre()
    {
        var target = await CreateEntry("target");
        var entry = await CreateEntry("word", NewSense("stays"), NewSense("moves", "example"));
        await Api.MoveSense(target.Id, entry.Senses[1].Id, new BetweenPosition(null, null), MoveKind.Reparent);

        await Api.DeleteEntry(entry.Id);
        var restored = await Service.RestoreEntry(entry.Id);

        restored.Entry.Senses.Should().ContainSingle().Which.Id.Should().Be(entry.Senses[0].Id);
        (await Api.GetEntry(target.Id))!.Senses.Should().ContainSingle().Which.ExampleSentences.Should().HaveCount(1);
    }

    [Fact]
    public async Task ReferencesToThingsDeletedMeanwhile_AreLeftOutAndNamed()
    {
        var entry = await CreateFullEntry();
        await Api.DeleteEntry(entry.Id);
        await Api.DeletePartOfSpeech(entry.Senses[0].PartOfSpeechId!.Value);
        await Api.DeleteSemanticDomain(entry.Senses[0].SemanticDomains[0].Id);
        await Api.DeletePublication(entry.PublishIn[0].Id);
        await Api.DeleteComplexFormType(entry.ComplexFormTypes[0].Id);
        await Api.DeleteEntry(entry.Components[0].ComponentEntryId);
        await Api.DeleteEntry(entry.ComplexForms[0].ComplexFormEntryId);
        await Api.DeleteEntry(entry.VariantOf[0].MainEntryId);
        await Api.DeleteEntry(entry.Variants[0].VariantEntryId);

        var restored = await Service.RestoreEntry(entry.Id);

        restored.LeftOut.Should().BeEquivalentTo([
            new LeftOutPart(LeftOutPartKind.PartOfSpeech, "noun"),
            new LeftOutPart(LeftOutPartKind.SemanticDomain, "1.1 Sky"),
            new LeftOutPart(LeftOutPartKind.Publication, "Main"),
            new LeftOutPart(LeftOutPartKind.ComplexFormType, "Compound"),
            new LeftOutPart(LeftOutPartKind.Component, "component"),
            new LeftOutPart(LeftOutPartKind.ComplexForm, "complex form"),
            new LeftOutPart(LeftOutPartKind.VariantOf, "main entry"),
            new LeftOutPart(LeftOutPartKind.Variant, "variant"),
        ]);
        var expected = entry.Copy();
        expected.PublishIn = [];
        expected.ComplexFormTypes = [];
        expected.Components = [];
        expected.ComplexForms = [];
        expected.VariantOf = [];
        expected.Variants = [];
        expected.Senses[0].PartOfSpeech = null;
        expected.Senses[0].PartOfSpeechId = null;
        expected.Senses[0].SemanticDomains = [];
        AssertSame(restored.Entry, expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BothEndsOfALinkDeleted_LinkComesBackWithTheSecondOne(bool restoreComplexFormFirst)
    {
        var component = await CreateEntry("component");
        var complexForm = await CreateEntry("complex form");
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component));
        await Api.DeleteEntry(complexForm.Id);
        await Api.DeleteEntry(component.Id);

        await Service.RestoreEntry(restoreComplexFormFirst ? complexForm.Id : component.Id);
        (await Service.RestoreEntry(restoreComplexFormFirst ? component.Id : complexForm.Id)).LeftOut.Should().BeEmpty();

        (await Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle();
        (await Api.GetEntry(component.Id))!.ComplexForms.Should().ContainSingle();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BothEndsOfAVariantLinkDeleted_LinkComesBackWithTheSecondOne(bool restoreVariantFirst)
    {
        var main = await CreateEntry("main entry");
        var variant = await CreateEntry("variant");
        await Api.CreateVariant(Variant.FromEntries(variant, main));
        await Api.DeleteEntry(variant.Id);
        await Api.DeleteEntry(main.Id);

        await Service.RestoreEntry(restoreVariantFirst ? variant.Id : main.Id);
        (await Service.RestoreEntry(restoreVariantFirst ? main.Id : variant.Id)).LeftOut.Should().BeEmpty();

        (await Api.GetEntry(variant.Id))!.VariantOf.Should().ContainSingle();
        (await Api.GetEntry(main.Id))!.Variants.Should().ContainSingle();
    }

    [Fact]
    public async Task VariantTypeDeletedMeanwhile_IsOnlyMissingFromTheLink()
    {
        var entry = await CreateFullEntry();
        await Api.DeleteEntry(entry.Id);
        var deletedType = entry.VariantOf[0].Types[0].Id;
        await Api.DeleteVariantType(deletedType);

        var restored = (await Service.RestoreEntry(entry.Id)).Entry;

        var expected = entry.Copy();
        foreach (var link in expected.VariantOf.Concat(expected.Variants)) link.Types.RemoveAll(t => t.Id == deletedType);
        AssertSame(restored, expected);
    }

    [Fact]
    public async Task RemovedOrNowImpossibleVariantLinks_StayAway()
    {
        var (entry, removed, other) = (await CreateEntry("entry"), await CreateEntry("removed"), await CreateEntry("other"));
        await Api.DeleteVariant(await Api.CreateVariant(Variant.FromEntries(entry, removed)));
        await Api.CreateVariant(Variant.FromEntries(entry, other));
        var third = await CreateEntry("third");
        await Api.CreateVariant(Variant.FromEntries(third, entry));
        await Api.DeleteEntry(entry.Id);
        // With both old links back, this one closes a loop. The old one that closes it stays away.
        await Api.CreateVariant(Variant.FromEntries(other, third));

        var restored = (await Service.RestoreEntry(entry.Id)).Entry;

        restored.VariantOf.Concat(restored.Variants).Should().ContainSingle();
        (await Api.GetEntry(other.Id))!.VariantOf.Should().ContainSingle();
        (await Api.GetEntry(removed.Id))!.Variants.Should().BeEmpty();
    }

    [Fact]
    public async Task SeveralEntriesDeletedInOneCommit_AreRestoredOneByOne()
    {
        var first = await CreateEntry("first", NewSense("one"));
        var second = await CreateEntry("second", NewSense("two"));
        await _fixture.DataModel.AddChanges(Guid.NewGuid(), [new DeleteChange<Entry>(first.Id), new DeleteChange<Entry>(second.Id)]);

        AssertSame((await Service.RestoreEntry(second.Id)).Entry, second);

        (await Api.GetEntry(first.Id)).Should().BeNull();
        AssertSame((await Service.RestoreEntry(first.Id)).Entry, first);
    }

    [Fact]
    public async Task DeletedAndRestoredAgain_RestoresTheLatestVersion()
    {
        var entry = await CreateEntry("word", NewSense("removed between the deletes"), NewSense("kept"));
        await Api.DeleteEntry(entry.Id);
        await Service.RestoreEntry(entry.Id);
        await Api.DeleteSense(entry.Id, entry.Senses[0].Id);
        var before = (await Api.GetEntry(entry.Id))!;
        await Api.DeleteEntry(entry.Id);

        AssertSame((await Service.RestoreEntry(entry.Id)).Entry, before);
    }

    [Fact]
    public async Task DeletedAndRestoredAgain_PartsMovedAwayBetweenTheDeletesStayAway()
    {
        var target = await CreateEntry("target");
        var entry = await CreateEntry("word", NewSense("moves"), NewSense("stays"));
        await Api.DeleteEntry(entry.Id);
        await Service.RestoreEntry(entry.Id);
        await Api.MoveSense(target.Id, entry.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.DeleteEntry(target.Id);
        await Api.DeleteEntry(entry.Id);

        (await Service.RestoreEntry(entry.Id)).Entry.Senses.Should().ContainSingle().Which.Id.Should().Be(entry.Senses[1].Id);
    }

    [Fact]
    public async Task CommentsAndSearchFindTheRestoredEntry()
    {
        await _fixture.GetService<CurrentProjectService>().UpdateLastUser("user", "user-id");
        var entry = await CreateEntry("findable", NewSense("gloss"));
        var thread = new CommentThread { Id = Guid.NewGuid(), SubjectId = entry.Id, SubjectType = SubjectType.Entry };
        await Api.CreateCommentThread(thread, new UserComment { Id = Guid.NewGuid(), CommentThreadId = thread.Id, Text = "hello" });
        await Api.DeleteEntry(entry.Id);
        (await Api.SearchEntries("findable").ToArrayAsync()).Should().BeEmpty();

        await Service.RestoreEntry(entry.Id);

        (await Api.SearchEntries("findable").ToArrayAsync()).Should().ContainSingle();
        (await Api.GetCommentThreads(SubjectType.Entry, entry.Id).ToArrayAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task HomographNumber_IsGivenWhenANewHomographAppeared()
    {
        var entry = await CreateEntry("bank");
        await Api.DeleteEntry(entry.Id);
        var newer = await CreateEntry("bank");
        var changed = new List<Guid>();

        var restored = await Service.RestoreEntry(entry.Id, changed);

        restored.Entry.HomographNumber.Should().Be(2);
        (await Api.GetEntry(newer.Id))!.HomographNumber.Should().Be(1);
        changed.Should().BeEquivalentTo([entry.Id, newer.Id]);
    }

    [Fact]
    public async Task WhatWasRenamedMeanwhile_HasItsNewName()
    {
        var before = await CreateFullEntry();
        await Api.DeleteEntry(before.Id);
        var (publication, type, partOfSpeech, domain) = (before.PublishIn[0], before.ComplexFormTypes[0], before.Senses[0].PartOfSpeech!, before.Senses[0].SemanticDomains[0]);
        await Api.UpdatePublication(publication.Id, new UpdateObjectInput<Publication>().Set(p => p.Name["en"], "new"));
        await Api.UpdateComplexFormType(type.Id, new UpdateObjectInput<ComplexFormType>().Set(t => t.Name["en"], "new"));
        await Api.UpdatePartOfSpeech(partOfSpeech.Id, new UpdateObjectInput<PartOfSpeech>().Set(p => p.Name["en"], "new"));
        await Api.UpdateSemanticDomain(domain.Id, new UpdateObjectInput<SemanticDomain>().Set(d => d.Name["en"], "new"));

        await Service.RestoreEntry(before.Id);

        foreach (var name in new[] { publication.Name, type.Name, partOfSpeech.Name, domain.Name }) name["en"] = "new";
        before.Senses[0].PartOfSpeech = partOfSpeech;
        AssertSame(await Api.GetEntry(before.Id), before);
    }

    [Fact]
    public async Task GetDeletedEntry_TellsWhetherTheDeletionLeftThisDevice()
    {
        var entry = await CreateEntry("word");
        (await Service.GetDeletedEntry(entry.Id)).Should().BeNull();
        await Api.DeleteEntry(entry.Id);

        var unsynced = await Service.GetDeletedEntry(entry.Id);
        var syncRepository = _fixture.GetService<SyncRepository>();
        await syncRepository.UpdateSyncDate(DateTimeOffset.UtcNow, (await syncRepository.GetUnsyncedCommits()).Select(c => c.Id));
        var synced = await Service.GetDeletedEntry(entry.Id);

        unsynced!.Entry.LexemeForm["en"].Should().Be("word");
        unsynced.DeletionSynced.Should().BeFalse();
        synced!.DeletionSynced.Should().BeTrue();
        await Service.RestoreEntry(entry.Id);
        (await Service.GetDeletedEntry(entry.Id)).Should().BeNull();
    }

    #endregion

    #region Several devices

    /// <summary>The same as with a meaning or example. The FAQ tells people to remove it again</summary>
    [Fact]
    public async Task LinkRemovedOfflineBeforeTheRestore_IsBack()
    {
        var component = await CreateEntry("component");
        var complexForm = await CreateEntry("complex form");
        var link = await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component));
        var offline = await AddSyncedDevice();
        await Api.DeleteEntry(component.Id);
        await offline.Api.DeleteComplexFormComponent(link);

        await Service.RestoreEntry(component.Id);
        await SyncWith(offline);

        foreach (var api in new[] { Api, offline.Api })
            (await api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(component.Id);
    }

    [Fact]
    public async Task EditsMadeOfflineToTheDeletedEntry_AreKept()
    {
        var entry = await CreateEntry("word", NewSense("gloss", "example"), NewSense("removed offline"));
        var offline = await AddSyncedDevice();
        await Api.DeleteEntry(entry.Id);
        await offline.Api.UpdateSense(entry.Id, entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited offline"));
        var added = await offline.Api.CreateSense(entry.Id, NewSense("added offline", "added too"));
        await offline.Api.DeleteSense(entry.Id, entry.Senses[1].Id);
        var addedAndRemoved = await offline.Api.CreateSense(entry.Id, NewSense("changed my mind"));
        await offline.Api.DeleteSense(entry.Id, addedAndRemoved.Id);
        var expected = (await offline.Api.GetEntry(entry.Id))!;
        await SyncWith(offline);
        (await offline.Api.GetEntry(entry.Id)).Should().BeNull();

        var restored = await Service.RestoreEntry(entry.Id);

        restored.Entry.Senses.Select(s => s.Id).Should().Equal(entry.Senses[0].Id, added.Id);
        AssertSame(restored.Entry, expected);
        await SyncWith(offline);
        AssertSame(await offline.Api.GetEntry(entry.Id), expected);
    }

    [Fact]
    public async Task SearchFindsARestoredEntryAgain_OnEveryDevice()
    {
        var entry = await CreateFullEntry();
        var other = await AddSyncedDevice();
        await Api.DeleteEntry(entry.Id);
        await SyncWith(other);
        await AssertSearchFinds(false);

        await Service.RestoreEntry(entry.Id);
        await SyncWith(other);

        await AssertSearchFinds(true);

        async Task AssertSearchFinds(bool expected)
        {
            var options = new QueryOptions { SearchFields = ExtraSearchFields.All };
            foreach (var api in new[] { Api, other.Api })
                foreach (var query in new[] { entry.LexemeForm["en"], "gloss", "definition", "sentence", "translation" })
                    (await api.SearchEntries(query, options).AnyAsync(e => e.Id == entry.Id)).Should().Be(expected, query);
        }
    }

    [Fact]
    public async Task RestoredOnTwoDevicesAtOnce_BothEndUpTheSame()
    {
        var entry = await CreateFullEntry();
        var other = await AddSyncedDevice();
        await Api.DeleteEntry(entry.Id);
        await SyncWith(other);

        await Service.RestoreEntry(entry.Id);
        await other.GetService<EntryRestoreService>().RestoreEntry(entry.Id);
        await Api.UpdateSense(entry.Id, entry.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited after"));
        await SyncWith(other);

        var expected = entry.Copy();
        expected.Senses[0].Gloss["en"] = "edited after";
        AssertSame(await Api.GetEntry(entry.Id), expected);
        AssertSame(await other.Api.GetEntry(entry.Id), expected);
    }

    [Fact]
    public async Task DeletedOnTwoDevices_RestoresTheEntryAsItWasBeforeTheFirstDelete()
    {
        var entry = await CreateEntry("word", NewSense("gloss", "example"));
        var other = await AddSyncedDevice();
        await Api.DeleteEntry(entry.Id);
        await other.Api.DeleteEntry(entry.Id);
        await SyncWith(other);

        AssertSame((await Service.RestoreEntry(entry.Id)).Entry, entry);
    }

    [Fact]
    public async Task EditsThatArriveAfterTheRestore_AreKept()
    {
        var entry = await CreateFullEntry();
        var publication = await Api.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { ["en"] = "Second" } });
        var offline = await AddSyncedDevice();
        var (sense, example) = (entry.Senses[0], entry.Senses[0].ExampleSentences[0]);
        await offline.Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "before the delete"));
        await Api.DeleteEntry(entry.Id);
        await offline.Api.AddPublication(entry.Id, publication.Id);
        await offline.Api.RemoveComplexFormType(entry.Id, entry.ComplexFormTypes[0].Id);
        await offline.Api.UpdateSense(entry.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited offline"));
        await offline.Api.RemoveSemanticDomainFromSense(sense.Id, sense.SemanticDomains[0].Id);
        await offline.Api.MoveSense(entry.Id, entry.Senses[1].Id, new BetweenPosition(null, sense.Id));
        await offline.Api.UpdateExampleSentence(entry.Id, sense.Id, example.Id,
            new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], new RichString("edited offline", "en")));
        var expected = (await offline.Api.GetEntry(entry.Id))!;

        await Service.RestoreEntry(entry.Id);
        await SyncWith(offline);

        AssertSame(await Api.GetEntry(entry.Id), expected);
        AssertSame(await offline.Api.GetEntry(entry.Id), expected);
        await _fixture.DataModel.RegenerateSnapshots();
        AssertSame(await Api.GetEntry(entry.Id), expected);
    }

    [Fact]
    public async Task RestoredAgainByADeviceThatWasOffline_KeepsLaterChangesToTheEntry()
    {
        var entry = await CreateFullEntry();
        var offline = await AddSyncedDevice();
        await Api.DeleteEntry(entry.Id);
        await SyncWith(offline);
        await Service.RestoreEntry(entry.Id);
        await Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm["en"], "edited after"));
        await Api.RemovePublication(entry.Id, entry.PublishIn[0].Id);
        await Api.RemoveComplexFormType(entry.Id, entry.ComplexFormTypes[0].Id);
        var expected = (await Api.GetEntry(entry.Id))!;

        await offline.GetService<EntryRestoreService>().RestoreEntry(entry.Id);
        await SyncWith(offline);

        AssertSame(await Api.GetEntry(entry.Id), expected);
        AssertSame(await offline.Api.GetEntry(entry.Id), expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PartsMovedAwayWhileTheEntryWasDeleted_ComeBackWhereTheyWereMoved(bool targetStillExists)
    {
        var target = await CreateEntry("target", NewSense("target sense"));
        var entry = await CreateEntry("word", NewSense("stays", "moves", "stays"), NewSense("moves", "example"));
        var offline = await AddSyncedDevice();
        await Api.DeleteEntry(entry.Id);
        await offline.Api.MoveSense(target.Id, entry.Senses[1].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await offline.Api.MoveExampleSentence(target.Id, target.Senses[0].Id, entry.Senses[0].ExampleSentences[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        if (!targetStillExists) await offline.Api.DeleteEntry(target.Id);
        await SyncWith(offline);

        var restored = (await Service.RestoreEntry(entry.Id)).Entry;

        restored.Senses.Should().HaveCount(targetStillExists ? 1 : 2);
        restored.Senses.Single(s => s.Id == entry.Senses[0].Id).ExampleSentences.Should().HaveCount(targetStillExists ? 1 : 2);
        if (!targetStillExists) return;
        var targetNow = (await Api.GetEntry(target.Id))!;
        targetNow.Senses.Should().HaveCount(2);
        targetNow.Senses.Should().OnlyContain(s => s.ExampleSentences.Count == 1);
    }

    // A device only stores some past states. One that got the whole history in a single sync never stored the sense under the deleted entry
    [Fact]
    public async Task PartsMovedAwayWhileTheEntryWasDeleted_AreAlsoFoundByANewDevice()
    {
        var (origin, target) = (await CreateEntry("origin", NewSense("moves twice", "example")), await CreateEntry("target"));
        var entry = await CreateEntry("word");
        var senseId = origin.Senses[0].Id;
        await Api.MoveSense(entry.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        var offline = await AddSyncedDevice();
        await Api.DeleteEntry(entry.Id);
        await offline.Api.MoveSense(target.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await SyncWith(offline);
        var newDevice = await AddSyncedDevice();

        await newDevice.GetService<EntryRestoreService>().RestoreEntry(entry.Id);

        (await newDevice.Api.GetEntry(target.Id))!.Senses.Should().ContainSingle(s => s.Id == senseId)
            .Which.ExampleSentences.Should().ContainSingle();
    }

    /// <summary>The sense had the link before it was moved, or got it afterwards</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task LinkToASenseThatWasMovedBefore_ComesBackWithTheEntryItIsInNow(bool restoreComplexForm, bool linkedAfterTheMove)
    {
        var oldComponent = await CreateEntry("old component", NewSense("moves"));
        var component = await CreateEntry("component");
        var complexForm = await CreateEntry("complex form");
        var senseId = oldComponent.Senses[0].Id;
        if (!linkedAfterTheMove) await Link(oldComponent.Id);
        await Api.MoveSense(component.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        if (linkedAfterTheMove) await Link(component.Id);

        var deletedId = restoreComplexForm ? complexForm.Id : component.Id;
        await Api.DeleteEntry(deletedId);
        (await Service.RestoreEntry(deletedId)).LeftOut.Should().BeEmpty();

        await ShouldHaveTheLink();
        await _fixture.DataModel.RegenerateSnapshots();
        await ShouldHaveTheLink();
        // The link has nothing to do with this one any more
        await Api.DeleteEntry(oldComponent.Id);
        await Service.RestoreEntry(oldComponent.Id);
        await ShouldHaveTheLink();

        async Task Link(Guid componentId) => await Api.CreateComplexFormComponent(
            new ComplexFormComponent { ComplexFormEntryId = complexForm.Id, ComponentEntryId = componentId, ComponentSenseId = senseId });
        async Task ShouldHaveTheLink()
        {
            (await Api.GetEntry(component.Id))!.Senses.Should().ContainSingle().Which.Id.Should().Be(senseId);
            var link = (await Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
            (link.ComponentEntryId, link.ComponentSenseId).Should().Be((component.Id, senseId));
            (await Api.GetEntry(component.Id))!.ComplexForms.Should().ContainSingle();
            (await Api.GetEntry(oldComponent.Id))!.ComplexForms.Should().BeEmpty();
        }
    }

    /// <summary>The link comes back with the second of the two, whatever was deleted first</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task BothEndsOfALinkToAMovedSenseDeleted_LinkComesBackWithTheSecondOne(bool deleteComplexFormFirst, bool restoreComplexFormFirst)
    {
        var oldComponent = await CreateEntry("old component", NewSense("moves"));
        var component = await CreateEntry("component");
        var complexForm = await CreateEntry("complex form");
        var senseId = oldComponent.Senses[0].Id;
        await Api.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = complexForm.Id, ComponentEntryId = oldComponent.Id, ComponentSenseId = senseId });
        await Api.MoveSense(component.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        foreach (var id in InOrder(deleteComplexFormFirst)) await Api.DeleteEntry(id);

        foreach (var id in InOrder(restoreComplexFormFirst)) await Service.RestoreEntry(id);

        var link = (await Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
        (link.ComponentEntryId, link.ComponentSenseId).Should().Be((component.Id, senseId));

        Guid[] InOrder(bool complexFormFirst) => complexFormFirst ? [complexForm.Id, component.Id] : [component.Id, complexForm.Id];
    }

    [Fact]
    public async Task LinkThatWentWithTheOldEntryOfAMovedSense_ComesBackWithTheComplexForm()
    {
        var oldComponent = await CreateEntry("old component", NewSense("moves"));
        var component = await CreateEntry("component");
        var complexForm = await CreateEntry("complex form");
        var senseId = oldComponent.Senses[0].Id;
        await Api.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = complexForm.Id, ComponentEntryId = oldComponent.Id, ComponentSenseId = senseId });
        await Api.MoveSense(component.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.DeleteEntry(oldComponent.Id);
        await Api.DeleteEntry(complexForm.Id);

        (await Service.RestoreEntry(complexForm.Id)).LeftOut.Should().BeEmpty();

        var link = (await Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
        (link.ComponentEntryId, link.ComponentSenseId).Should().Be((component.Id, senseId));
    }

    [Fact]
    public async Task ReversalLinkToAMovedSense_ComesBackWithTheEntryItIsInNow()
    {
        var oldEntry = await CreateEntry("old entry", NewSense("moves"));
        var entry = await CreateEntry("entry");
        var senseId = oldEntry.Senses[0].Id;
        var reversalEntry = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = { ["en"] = "reversal" }, SenseIds = [senseId] };
        await Api.CreateReversalEntries([reversalEntry]);
        await Api.MoveSense(entry.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);

        await Api.DeleteEntry(entry.Id);
        (await Api.GetReversalEntriesForSense(senseId).ToArrayAsync()).Should().BeEmpty();
        await Service.RestoreEntry(entry.Id);

        (await Api.GetReversalEntriesForSense(senseId).SingleAsync()).Id.Should().Be(reversalEntry.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinkToASenseThatWasMovedMeanwhile_FollowsTheSense(bool restoreComplexForm)
    {
        var target = await CreateEntry("target");
        var component = await CreateEntry("component", NewSense("moves"));
        var complexForm = await CreateEntry("complex form");
        var senseId = component.Senses[0].Id;
        await Api.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = complexForm.Id, ComponentEntryId = component.Id, ComponentSenseId = senseId });
        var offline = await AddSyncedDevice();
        var deletedId = restoreComplexForm ? complexForm.Id : component.Id;
        await Api.DeleteEntry(deletedId);
        await offline.Api.MoveSense(target.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await SyncWith(offline);

        (await Service.RestoreEntry(deletedId)).LeftOut.Should().BeEmpty();

        var link = (await Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Subject;
        (link.ComponentEntryId, link.ComponentSenseId).Should().Be((target.Id, senseId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LinkToASenseThatWasMovedInMeanwhile_ComesBackWithTheSense(bool isVariant)
    {
        var origin = await CreateEntry("origin", NewSense("moves"));
        var word = await CreateEntry("word");
        var linked = await CreateEntry("linked");
        var senseId = origin.Senses[0].Id;
        if (isVariant) await Api.CreateVariant(Variant.FromEntries(linked, origin, senseId));
        else await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(linked, origin, senseId));
        var offline = await AddSyncedDevice();
        await Api.DeleteEntry(word.Id);
        await offline.Api.MoveSense(word.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await SyncWith(offline);

        (await Service.RestoreEntry(word.Id)).LeftOut.Should().BeEmpty();
        await SyncWith(offline);

        foreach (var api in new[] { Api, offline.Api })
        {
            (await api.GetEntry(word.Id))!.Senses.Should().ContainSingle(s => s.Id == senseId);
            var entry = (await api.GetEntry(linked.Id))!;
            (Guid, Guid?)[] links = isVariant ? [.. entry.VariantOf.Select(v => (v.MainEntryId, v.MainSenseId))] : [.. entry.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId))];
            links.Should().Equal((word.Id, senseId));
        }
    }

    /// <summary>The sense moves while one of its two entries is deleted, and the entry with the link is deleted too</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task LinkToASenseThatWasMovedMeanwhile_ComesBackWithItsSecondEntry(bool isVariant, bool movedIntoTheDeleted)
    {
        var origin = await CreateEntry("origin", NewSense("moves"));
        var target = await CreateEntry("target");
        var linked = await CreateEntry("linked");
        var senseId = origin.Senses[0].Id;
        if (isVariant) await Api.CreateVariant(Variant.FromEntries(linked, origin, senseId));
        else await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(linked, origin, senseId));
        var offline = await AddSyncedDevice();
        var deletedId = movedIntoTheDeleted ? target.Id : origin.Id;
        await Api.DeleteEntry(deletedId);
        await offline.Api.MoveSense(target.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await SyncWith(offline);
        await Api.DeleteEntry(linked.Id);

        await Service.RestoreEntry(deletedId);
        (await Service.RestoreEntry(linked.Id)).LeftOut.Should().BeEmpty();

        (await Api.GetEntry(target.Id))!.Senses.Should().ContainSingle(s => s.Id == senseId);
        var entry = (await Api.GetEntry(linked.Id))!;
        (Guid, Guid?)[] links = isVariant ? [.. entry.VariantOf.Select(v => (v.MainEntryId, v.MainSenseId))] : [.. entry.Components.Select(c => (c.ComponentEntryId, c.ComponentSenseId))];
        links.Should().Equal((target.Id, senseId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VariantOfASenseThatWasMovedMeanwhile_FollowsTheSense(bool restoreVariant)
    {
        var target = await CreateEntry("target");
        var main = await CreateEntry("main entry", NewSense("moves"));
        var variant = await CreateEntry("variant");
        var senseId = main.Senses[0].Id;
        await Api.CreateVariant(Variant.FromEntries(variant, main, senseId));
        var offline = await AddSyncedDevice();
        var deletedId = restoreVariant ? variant.Id : main.Id;
        await Api.DeleteEntry(deletedId);
        await offline.Api.MoveSense(target.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        await SyncWith(offline);

        (await Service.RestoreEntry(deletedId)).LeftOut.Should().BeEmpty();
        await SyncWith(offline);

        foreach (var api in new[] { Api, offline.Api })
        {
            var link = (await api.GetEntry(variant.Id))!.VariantOf.Should().ContainSingle().Subject;
            (link.MainEntryId, link.MainSenseId).Should().Be((target.Id, senseId));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VariantOfASenseThatWasMovedBefore_ComesBackWithTheEntryItIsInNow(bool restoreVariant)
    {
        var oldMain = await CreateEntry("old main entry", NewSense("moves"));
        var main = await CreateEntry("main entry");
        var variant = await CreateEntry("variant");
        var senseId = oldMain.Senses[0].Id;
        await Api.CreateVariant(Variant.FromEntries(variant, oldMain, senseId));
        await Api.MoveSense(main.Id, senseId, new BetweenPosition(null, null), MoveKind.Reparent);
        // The link has nothing to do with this one any more
        await Api.DeleteEntry(oldMain.Id);
        (await Service.RestoreEntry(oldMain.Id)).Entry.Variants.Should().BeEmpty();
        (await Api.GetEntry(variant.Id))!.VariantOf.Should().ContainSingle();

        var deletedId = restoreVariant ? variant.Id : main.Id;
        await Api.DeleteEntry(deletedId);
        (await Service.RestoreEntry(deletedId)).LeftOut.Should().BeEmpty();

        var link = (await Api.GetEntry(variant.Id))!.VariantOf.Should().ContainSingle().Subject;
        (link.MainEntryId, link.MainSenseId).Should().Be((main.Id, senseId));
        (await Api.GetEntry(main.Id))!.Variants.Should().ContainSingle().Which.VariantEntryId.Should().Be(variant.Id);
        (await Api.GetEntry(oldMain.Id))!.Variants.Should().BeEmpty();
    }

    [Fact]
    public async Task AMergedEntry_ComesBackAsBeforeTheMerge()
    {
        var target = await CreateEntry("target", NewSense("stays"));
        var source = await CreateEntry("source", NewSense("combined"), NewSense("moves"));
        await Api.MergeEntries(source, target, target, new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });
        (await Service.GetDeletedEntry(source.Id)).Should().NotBeNull();

        var changed = new List<Guid>();
        var restored = await Service.RestoreEntry(source.Id, changed);

        restored.LeftOut.Should().BeEmpty();
        restored.Entry.Senses.Select(s => s.Id).Should().Equal(source.Senses.Select(s => s.Id));
        (await Api.GetEntry(target.Id))!.Senses.Select(s => s.Id).Should().Equal(target.Senses[0].Id);
        changed.Should().BeEquivalentTo([source.Id, target.Id], "a window that shows the other word has to know");
    }

    [Fact]
    public async Task AnEntryThatOthersWereMergedInto_ComesBackWithWhatCameFromThem()
    {
        var target = await CreateEntry("target", NewSense("stays"));
        var source = await CreateEntry("source", NewSense("combined"), NewSense("moves"));
        var variant = await CreateEntry("variant");
        await Api.CreateVariant(Variant.FromEntries(variant, source, source.Senses[0].Id));
        await Api.MergeEntries((await Api.GetEntry(source.Id))!, target, target, new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });
        var merged = (await Api.GetEntry(target.Id))!;
        merged.Senses.Should().HaveCount(2);
        await Api.DeleteEntry(target.Id);

        var changed = new List<Guid>();
        var restored = await Service.RestoreEntry(target.Id, changed);

        restored.LeftOut.Should().BeEmpty();
        restored.Entry.Senses.Select(s => s.Id).Should().Equal(merged.Senses.Select(s => s.Id));
        restored.Entry.Variants.Should().ContainSingle().Which.Ends().Should().Be((variant.Id, target.Senses[0].Id));
        changed.Should().Contain([target.Id, variant.Id]);
        (await Api.GetEntry(source.Id)).Should().BeNull("it is still merged");
    }

    [Fact]
    public async Task VariantLinkEditedOfflineWhileDeleted_IsRestoredWithTheEdit()
    {
        var main = await CreateEntry("main entry");
        var variant = await CreateEntry("variant");
        var type = await CreateVariantType("Spelling");
        var link = await Api.CreateVariant(Variant.FromEntries(variant, main));
        var offline = await AddSyncedDevice();
        await Api.DeleteEntry(main.Id);
        await offline.Api.AddVariantType(link, type.Id);
        await SyncWith(offline);

        await Service.RestoreEntry(main.Id);

        (await Api.GetEntry(variant.Id))!.VariantOf.Should().ContainSingle().Which.Types.Should().ContainSingle(t => t.Id == type.Id);
    }

    // A row whose parent is missing would fail the foreign key check, and with it every later sync
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PartsMovedToAnEntryWhoseDeleteArrivesAfterTheRestore(bool moveIsKnown)
    {
        var target = await CreateEntry("target", NewSense("target sense"));
        var entry = await CreateEntry("word", NewSense("stays", "moves"), NewSense("moves", "example"));
        var offline = await AddSyncedDevice();
        await Api.DeleteEntry(entry.Id);
        await offline.Api.MoveSense(target.Id, entry.Senses[1].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await offline.Api.MoveExampleSentence(target.Id, target.Senses[0].Id, entry.Senses[0].ExampleSentences[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        if (moveIsKnown) await SyncWith(offline);
        await offline.Api.DeleteEntry(target.Id);

        await Service.RestoreEntry(entry.Id);
        await SyncWith(offline);

        var restored = (await Api.GetEntry(entry.Id))!;
        restored.Senses.Should().HaveCount(moveIsKnown ? 1 : 2).And.OnlyContain(s => s.ExampleSentences.Count == (moveIsKnown ? 0 : 1));
        (await Api.GetEntry(target.Id)).Should().BeNull();
        AssertSame(await offline.Api.GetEntry(entry.Id), restored);
        await _fixture.DataModel.RegenerateSnapshots();
        AssertSame(await Api.GetEntry(entry.Id), restored);
    }

    #endregion

    [Fact]
    public async Task AnOldComplexFormComesBackAsARootWithoutAType()
    {
        await CreateUnspecifiedType();
        var component = await CreateEntry("component");
        var word = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, MorphType = MorphTypeKind.Root });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, component));
        var before = (await Api.GetEntry(word.Id))!;
        before.ComplexFormTypes.Should().BeEmpty();

        await Api.DeleteEntry(word.Id);
        AssertSame((await Service.RestoreEntry(word.Id)).Entry, before);

        await Api.DeleteEntry(component.Id);
        await Service.RestoreEntry(component.Id);
        AssertSame(await Api.GetEntry(word.Id), before);
    }

    [Fact]
    public async Task TwoOfflineDevices_FirstComponentsAndAType()
    {
        await CreateUnspecifiedType();
        var compound = await Api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { ["en"] = "compound" } });
        var (a, b) = (await CreateEntry("a"), await CreateEntry("b"));
        var word = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, MorphType = MorphTypeKind.Root });
        var typed = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "typed" } });
        var device = await AddSyncedDevice();
        var here = MiniLcm.Tests.TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(Api, null!);
        var there = MiniLcm.Tests.TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(device.Api, null!);

        await here.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, a));
        await there.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, b));
        await here.CreateComplexFormComponent(ComplexFormComponent.FromEntries(typed, a));
        await there.AddComplexFormType(typed.Id, compound.Id);
        await SyncWith(device);

        foreach (var api in new[] { here, there })
        {
            var both = (await api.GetEntry(word.Id))!;
            both.Components.Select(c => c.ComponentEntryId).Should().BeEquivalentTo([a.Id, b.Id]);
            both.ComplexFormTypes.Should().ContainSingle();
            both.MorphType.Should().Be(MorphTypeKind.Stem);
            (await api.GetEntry(typed.Id))!.ComplexFormTypes.Should().HaveCount(2);
        }
        AssertSame(await device.Api.GetEntry(word.Id), (await Api.GetEntry(word.Id))!);
    }

    private async Task CreateUnspecifiedType() => await Api.CreateComplexFormType(new()
    {
        Id = MiniLcm.Wrappers.MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId, Name = new() { ["en"] = "Unspecified Complex Form" }
    });
}
