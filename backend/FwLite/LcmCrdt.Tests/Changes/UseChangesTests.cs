using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Bogus;
using FluentAssertions.Execution;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.ExampleSentences;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using SIL.Harmony.Resource;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Changes;

public class UseChangesTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{

    private static readonly Randomizer random = new();
    private static readonly Lazy<JsonSerializerOptions> LazyOptions = new(() =>
    {
        var options = TestJsonOptions.Harmony();
        options.ReadCommentHandling = JsonCommentHandling.Skip;
        return options;
    });
    private static readonly JsonSerializerOptions Options = LazyOptions.Value;

    [Fact]
    public async Task CanAddAllChangeTypes()
    {
        var shuffledChangesWithDependencies = random.Shuffle(GetAllChanges())
            .ToDictionary(change => change.Change, change => change.Dependencies == null ? null : random.Shuffle(change.Dependencies).ToList());
        var pendingChanges = shuffledChangesWithDependencies.Select(c => c.Key).ToList();
        var queuedChanges = new List<IChange>(pendingChanges.Count);

        while (pendingChanges is not [])
        {
            var change = FindFirstSatisfiedChangeRecursive(pendingChanges, shuffledChangesWithDependencies, queuedChanges);
            if (!pendingChanges.Remove(change)) throw new InvalidOperationException("Change not found in pending changes");
            queuedChanges.Add(change);
        }

        try
        {
            await fixture.DataModel.AddChanges(Guid.NewGuid(), queuedChanges);
        }
        catch (Exception e)
        {
            var serializedQueuedChanges = JsonSerializer.Serialize(queuedChanges, Options);
            throw new Exception($"Failed to add changes: {e.Message}. JSON:\n\n{serializedQueuedChanges}", e);
        }
    }

    [Fact]
    public async Task CanSyncAllChangesWithDuplicates()
    {
        var shuffledChangesWithDependencies = random.Shuffle(GetAllChanges())
            .ToDictionary(change => change.Change, change => change.Dependencies == null ? null : random.Shuffle(change.Dependencies).ToList());
        var pendingChanges = shuffledChangesWithDependencies.Select(c => c.Key).ToList();
        var committedChanges = new List<IChange>(pendingChanges.Count);

        while (pendingChanges is not [])
        {
            var change = FindFirstSatisfiedChangeRecursive(pendingChanges, shuffledChangesWithDependencies, committedChanges);
            if (!pendingChanges.Remove(change)) throw new InvalidOperationException("Change not found in pending changes");

            await fixture.DataModel.AddChange(Guid.NewGuid(), change);

            // Add a duplicate change
            var duplicateChange = JsonSerializer.Deserialize(
                JsonSerializer.Serialize(change, Options),
                change.GetType()) as IChange;
            duplicateChange.Should().NotBeNull();
            duplicateChange.GetType().Should().Be(change.GetType());
            await fixture.DataModel.AddChange(Guid.NewGuid(), duplicateChange);

            if (change.SupportsNewEntity())
            {
                // The previous duplicate change is presumably a no-op, so we'll make a duplicate entity with a different ID as well.
                var duplicateCreateChange = JsonSerializer.Deserialize(
                    JsonSerializer.Serialize(change, Options),
                    change.GetType()) as IChange;
                duplicateCreateChange.Should().NotBeNull();
                duplicateCreateChange.EntityId = Guid.NewGuid();
                duplicateCreateChange.GetType().Should().Be(change.GetType());
                await fixture.DataModel.AddChange(Guid.NewGuid(), duplicateCreateChange);
            }

            var allEntries = await fixture.Api.GetEntries().ToArrayAsync();
            var result = await EntrySync.SyncFull(allEntries, allEntries, fixture.Api);
            result.Should().Be(0);

            committedChanges.Add(change);
        }
    }

    private bool AreSatisfied([NotNullWhen(false)] IEnumerable<IChange>? dependencies, IEnumerable<IChange> appliedChanges)
    {
        return dependencies == null || dependencies.All(appliedChanges.Contains);
    }

    private IChange FindFirstSatisfiedChangeRecursive(List<IChange> changes,
        Dictionary<IChange, List<IChange>?> allChangesWithDependencies,
        List<IChange> appliedChanges)
    {
        var change = changes.First(d => !appliedChanges.Contains(d));
        var dependencies = allChangesWithDependencies[change];
        if (AreSatisfied(dependencies, appliedChanges))
        {
            return change;
        }
        else
        {
            return FindFirstSatisfiedChangeRecursive(dependencies, allChangesWithDependencies, appliedChanges);
        }
    }

    [Fact]
    public void ChangesIncludeAllExpectedChangeTypes()
    {
        var allExpectedChangeTypes = LcmCrdtKernel.AllChangeTypes()
            .Where(type => !type.Name.StartsWith("DeleteChange`") && !type.Name.StartsWith("JsonPatchChange`")).ToArray();
        allExpectedChangeTypes.Should().NotBeEmpty();

        var testedTypes = GetAllChanges().Select(c => c.Change.GetType()).ToArray();
        using (new AssertionScope())
        {
            foreach (var allChangeType in allExpectedChangeTypes)
            {
                testedTypes.Should().Contain(allChangeType);
            }
        }
    }

    // Every change type, dependency-ordered so it can be applied in one pass. Shared with
    // ActivityChangeInfoResolverCoverageTests, which drives the whole catalogue through the activity feed.
    internal static IReadOnlyList<IChange> AllChangesInDependencyOrder()
    {
        var remaining = GetAllChanges().ToList();
        var ordered = new List<IChange>(remaining.Count);
        while (remaining.Count > 0)
        {
            var ready = remaining
                .Where(c => c.Dependencies is null || c.Dependencies.All(d => ordered.Contains(d)))
                .ToList();
            if (ready.Count == 0) throw new InvalidOperationException("Cyclic or unsatisfiable change dependencies");
            foreach (var c in ready)
            {
                ordered.Add(c.Change);
                remaining.Remove(c);
            }
        }
        return ordered;
    }

    private record ChangeWithDependencies(IChange Change, IEnumerable<IChange>? Dependencies = null);

    /// <summary>One word with one of everything, merged into another</summary>
    private static IEnumerable<ChangeWithDependencies> GetMergeChanges(Entry linkedEntry, IChange createLinkedEntry)
    {
        var (source, target) = (new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "merge source" } } }, new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "merge target" } } });
        var (sourceSense, targetSense) = (new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "merge source" } } }, new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "merge target" } } });
        IChange createSource = new CreateEntryChange(source), createTarget = new CreateEntryChange(target);
        yield return new ChangeWithDependencies(createSource);
        yield return new ChangeWithDependencies(createTarget);
        var createSourceSense = new CreateSenseChange(sourceSense, source.Id);
        var createTargetSense = new CreateSenseChange(targetSense, target.Id);
        yield return new ChangeWithDependencies(createSourceSense, [createSource]);
        yield return new ChangeWithDependencies(createTargetSense, [createTarget]);
        var createExample = new CreateExampleSentenceChange(new ExampleSentence { Id = Guid.NewGuid() }, sourceSense.Id);
        var createComponent = new AddEntryComponentChange(Guid.NewGuid(), 1, linkedEntry.Id, source.Id);
        var createVariant = new AddVariantChange(Guid.NewGuid(), linkedEntry.Id, source.Id, sourceSense.Id);
        var createThread = new CreateCommentThreadChange(new CommentThread { Id = Guid.NewGuid(), SubjectId = source.Id, SubjectType = SubjectType.Entry });
        yield return new ChangeWithDependencies(createExample, [createSourceSense]);
        yield return new ChangeWithDependencies(createComponent, [createSource, createLinkedEntry]);
        yield return new ChangeWithDependencies(createVariant, [createSourceSense, createLinkedEntry]);
        yield return new ChangeWithDependencies(createThread, [createSource]);

        IChange[] moves =
        [
            new RepointChange<Sense>(sourceSense.Id, source.Id, target.Id, 2),
            new RepointChange<ExampleSentence>(createExample.EntityId, sourceSense.Id, targetSense.Id, 2),
            new RepointChange<ComplexFormComponent>(createComponent.EntityId, source.Id, target.Id),
            new RepointChange<Variant>(createVariant.EntityId, sourceSense.Id, targetSense.Id),
            new RepointChange<CommentThread>(createThread.EntityId, source.Id, target.Id),
        ];
        IChange[] created = [createTargetSense, createExample, createComponent, createVariant, createThread];
        foreach (var move in moves) yield return new ChangeWithDependencies(move, created);
        var mergeSense = new MergeChange<Sense>(sourceSense.Id, targetSense.Id);
        yield return new ChangeWithDependencies(mergeSense, moves);
        yield return new ChangeWithDependencies(new TakeMergedChange<Sense>(targetSense.Id, sourceSense.Id), [mergeSense]);
        yield return new ChangeWithDependencies(new UndoSenseMergeChange(sourceSense.Id, source.Id, targetSense.Id, [Guid.NewGuid()]), [mergeSense]);
        yield return new ChangeWithDependencies(new GiveBackMergedChange(targetSense.Id, sourceSense.Id, [Guid.NewGuid()], [Guid.NewGuid()]), [mergeSense]);
        var mergeEntry = new MergeChange<Entry>(source.Id, target.Id);
        yield return new ChangeWithDependencies(mergeEntry, [mergeSense]);
        yield return new ChangeWithDependencies(new TakeMergedChange<Entry>(target.Id, source.Id), [mergeEntry]);
    }

    private static IEnumerable<ChangeWithDependencies> GetAllChanges()
    {
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "test entry" } } };
        var createEntryChange = new CreateEntryChange(entry);
        yield return new ChangeWithDependencies(createEntryChange);

        var partOfSpeech = new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "test pos" } } };
        var createPartOfSpeechChange = new CreatePartOfSpeechChange(partOfSpeech.Id, partOfSpeech.Name);
        yield return new ChangeWithDependencies(createPartOfSpeechChange);

        var sense = new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "test sense" } } };
        var createSenseChange = new CreateSenseChange(sense, entry.Id);
        yield return new ChangeWithDependencies(createSenseChange, [createEntryChange]);

        var exampleSentence = new ExampleSentence { Id = Guid.NewGuid(), Sentence = new() { { "en", new RichString("test sentence") } } };
        var createExampleSentenceChange = new CreateExampleSentenceChange(exampleSentence, sense.Id);
        yield return new ChangeWithDependencies(createExampleSentenceChange, [createSenseChange]);

        var jsonPatchExampleSentenceChange = new JsonPatchExampleSentenceChange(
            exampleSentence.Id,
            new JsonPatchDocument<ExampleSentence>()
                .Replace(sentence => sentence.Reference, new RichString("hello", "en"))
            );
        yield return new ChangeWithDependencies(jsonPatchExampleSentenceChange, [createExampleSentenceChange]);

        var translation = new Translation { Id = Guid.NewGuid(), Text = new() { { "en", new RichString("test translation") } } };
        var createTranslationChange = new AddTranslationChange(exampleSentence.Id, translation);
        yield return new ChangeWithDependencies(createTranslationChange, [createExampleSentenceChange]);

        var updateTranslationChange = new UpdateTranslationChange(exampleSentence.Id, translation.Id,
        new JsonPatchDocument<Translation>()
            .Replace(sentence => sentence.Text, new() { { "en", new RichString("test translation update") } }));
        yield return new ChangeWithDependencies(updateTranslationChange, [createTranslationChange]);

        var setFirstTranslationIdChange = new SetFirstTranslationIdChange(exampleSentence.Id, Guid.NewGuid());
        yield return new ChangeWithDependencies(setFirstTranslationIdChange, [createExampleSentenceChange]);

        var removeTranslationChange = new RemoveTranslationChange(exampleSentence.Id, translation.Id);
        yield return new ChangeWithDependencies(removeTranslationChange, [createTranslationChange]);

        var picture = new Picture { Id = Guid.NewGuid(), Caption = { { "en", new RichString("test pic") } } };
        var createSensePictureChange = new CreateSensePictureChange(picture, sense.Id, between: null);
        yield return new ChangeWithDependencies(createSensePictureChange, [createSenseChange]);

        var semanticDomain = new SemanticDomain { Id = Guid.NewGuid(), Name = { { "en", "test sd" } } };
        var createSemanticDomainChange = new CreateSemanticDomainChange(new SemanticDomain { Id = semanticDomain.Id, Name = semanticDomain.Name, Code = "1.1.1" });
        yield return new ChangeWithDependencies(createSemanticDomainChange);

        var writingSystem = new WritingSystem { Id = Guid.NewGuid(), WsId = "de", Name = "test ws", Abbreviation = "tws", Font = "Arial", Type = WritingSystemType.Vernacular };
        var createWritingSystemChange = new CreateWritingSystemChange(writingSystem, writingSystem.Id, 0);
        yield return new ChangeWithDependencies(createWritingSystemChange);

        var complexFormTypeName = new MultiString { { "en", "test cft" } };
        var complexFormType = new ComplexFormType { Id = Guid.NewGuid(), Name = complexFormTypeName };
        var createComplexFormType = new CreateComplexFormType(complexFormType.Id, complexFormTypeName);
        yield return new ChangeWithDependencies(createComplexFormType);

        var complexFormEntry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "test complex form" } } };
        var createComplexFormEntryChange = new CreateEntryChange(complexFormEntry);
        yield return new ChangeWithDependencies(createComplexFormEntryChange);

        var complexFormComponent = ComplexFormComponent.FromEntries(complexFormEntry, entry, sense.Id);
        var createComplexFormComponentChange = new AddEntryComponentChange(complexFormComponent);
        yield return new ChangeWithDependencies(createComplexFormComponentChange, [createComplexFormEntryChange, createEntryChange, createSenseChange]);

        var morphType = CanonicalMorphTypes.All[MorphTypeKind.Root].Copy();
        var createMorphTypeChange = new CreateMorphTypeChange(morphType);
        yield return new ChangeWithDependencies(createMorphTypeChange);

        var setPartOfSpeechChange = new SetPartOfSpeechChange(sense.Id, partOfSpeech.Id);
        yield return new ChangeWithDependencies(setPartOfSpeechChange, [createSenseChange, createPartOfSpeechChange]);

        var senseEntryMoveTarget = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "sense move target" } } };
        var createSenseEntryMoveTargetChange = new CreateEntryChange(senseEntryMoveTarget);
        yield return new ChangeWithDependencies(createSenseEntryMoveTargetChange);
        var setSenseEntryChange = new MoveSenseToEntryChange(sense.Id, senseEntryMoveTarget.Id, 1);
        yield return new ChangeWithDependencies(setSenseEntryChange, [createSenseChange, createSenseEntryMoveTargetChange]);

        var addSemanticDomainChange = new AddSemanticDomainChange(semanticDomain, sense.Id);
        yield return new ChangeWithDependencies(addSemanticDomainChange, [createSenseChange, createSemanticDomainChange]);

        var semanticDomain2 = new SemanticDomain { Id = Guid.NewGuid(), Name = { { "en", "sd 2" } } };
        var addSemanticDomain2Change = new CreateSemanticDomainChange(new SemanticDomain { Id = semanticDomain2.Id, Name = semanticDomain2.Name, Code = "1.1.2" });
        yield return new ChangeWithDependencies(addSemanticDomain2Change);

        var replaceSemanticDomainChange = new ReplaceSemanticDomainChange(semanticDomain.Id, semanticDomain2, sense.Id);
        yield return new ChangeWithDependencies(replaceSemanticDomainChange, [addSemanticDomain2Change, addSemanticDomainChange]);

        var removeSemanticDomainChange = new RemoveSemanticDomainChange(semanticDomain2.Id, sense.Id);
        yield return new ChangeWithDependencies(removeSemanticDomainChange, [replaceSemanticDomainChange]);

        var addComplexFormTypeChange = new AddComplexFormTypeChange(entry.Id, complexFormType);
        yield return new ChangeWithDependencies(addComplexFormTypeChange, [createComplexFormType, createEntryChange]);

        var removeComplexFormTypeChange = new RemoveComplexFormTypeChange(entry.Id, complexFormType.Id);
        yield return new ChangeWithDependencies(removeComplexFormTypeChange, [addComplexFormTypeChange]);

        var componentEntry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "test component" } } };
        var createcomponentEntryChange = new CreateEntryChange(componentEntry);
        yield return new ChangeWithDependencies(createcomponentEntryChange);

        var variantType = new VariantType { Id = Guid.NewGuid(), Name = new() { { "en", "test variant type" } } };
        var createVariantTypeChange = new CreateVariantTypeChange(variantType.Id, variantType.Name);
        yield return new ChangeWithDependencies(createVariantTypeChange);

        var variantType2 = new VariantType { Id = Guid.NewGuid(), Name = new() { { "en", "test variant type 2" } } };
        var createVariantType2Change = new CreateVariantTypeChange(variantType2.Id, variantType2.Name);
        yield return new ChangeWithDependencies(createVariantType2Change);

        var variantEntry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "test variant" } } };
        var createVariantEntryChange = new CreateEntryChange(variantEntry);
        yield return new ChangeWithDependencies(createVariantEntryChange);

        var variant = Variant.FromEntries(variantEntry, entry, sense.Id) with
        {
            Types = [variantType.ToRef()],
            HideMinorEntry = true,
            Comment = new() { { "en", new RichString("test comment") } }
        };
        var addVariantChange = new AddVariantChange(variant);
        yield return new ChangeWithDependencies(addVariantChange, [createVariantEntryChange, createEntryChange, createSenseChange, createVariantTypeChange]);

        var addVariantTypeChange = new AddVariantTypeChange(variant.Id, variantType2.Id);
        yield return new ChangeWithDependencies(addVariantTypeChange, [createVariantType2Change, addVariantChange]);

        var removeVariantTypeChange = new RemoveVariantTypeChange(variant.Id, variantType2.Id);
        yield return new ChangeWithDependencies(removeVariantTypeChange, [addVariantTypeChange]);

        yield return new ChangeWithDependencies(new MoveComponentWithSenseChange(complexFormComponent.Id), [createComplexFormComponentChange, setSenseEntryChange]);
        var customFieldChanges = new Dictionary<string, CreateCustomFieldDefinitionChange>();
        foreach (var @class in new[] { CustomFieldClass.Entry, CustomFieldClass.Sense, CustomFieldClass.ExampleSentence })
        {
            var id = CustomFieldDefinition.MakeId(@class, CustomFieldType.PlainMultiText, "Test");
            customFieldChanges[@class] = new CreateCustomFieldDefinitionChange(id, @class, CustomFieldType.PlainMultiText, "Test", "Test", null, -3, true);
            yield return new ChangeWithDependencies(customFieldChanges[@class]);
        }
        yield return new ChangeWithDependencies(
            new EditCustomFieldDefinitionChange(customFieldChanges[CustomFieldClass.Entry].EntityId, "Renamed", "help", -4, true),
            [customFieldChanges[CustomFieldClass.Entry]]);
        yield return new ChangeWithDependencies(
            new SetCustomFieldTextChange<Entry>(entry.Id, customFieldChanges[CustomFieldClass.Entry].EntityId, "en", new RichString("test", "en")),
            [createEntryChange, customFieldChanges[CustomFieldClass.Entry]]);
        yield return new ChangeWithDependencies(
            new SetCustomFieldTextChange<Sense>(sense.Id, customFieldChanges[CustomFieldClass.Sense].EntityId, "en", new RichString("test", "en")),
            [createSenseChange, customFieldChanges[CustomFieldClass.Sense]]);
        yield return new ChangeWithDependencies(
            new SetCustomFieldTextChange<ExampleSentence>(exampleSentence.Id, customFieldChanges[CustomFieldClass.ExampleSentence].EntityId, "en", new RichString("test", "en")),
            [createExampleSentenceChange, customFieldChanges[CustomFieldClass.ExampleSentence]]);
        var reversalParent = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = { { "en", "fruit" } } };
        var createReversalParentChange = new CreateReversalEntryChange(reversalParent);
        yield return new ChangeWithDependencies(createReversalParentChange);
        var reversalEntry = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = { { "en", "apple" } } };
        var createReversalEntryChange = new CreateReversalEntryChange(reversalEntry);
        yield return new ChangeWithDependencies(createReversalEntryChange);
        yield return new ChangeWithDependencies(new SetReversalEntryParentChange(reversalEntry.Id, reversalParent.Id), [createReversalParentChange, createReversalEntryChange]);
        yield return new ChangeWithDependencies(new LcmCrdt.Changes.SetOrderChange<ReversalEntry>(reversalEntry.Id, 10), [createReversalEntryChange]);
        var addReversalSenseChange = new AddReversalSenseChange(reversalEntry.Id, sense.Id, null);
        yield return new ChangeWithDependencies(addReversalSenseChange, [createReversalEntryChange, createSenseChange]);
        yield return new ChangeWithDependencies(new RemoveReversalSenseChange(reversalEntry.Id, sense.Id), [addReversalSenseChange]);

        var setSenseOrderChange = new LcmCrdt.Changes.SetOrderChange<Sense>(sense.Id, 10);
        yield return new ChangeWithDependencies(setSenseOrderChange, [createSenseChange]);

        var setExampleSentenceOrderChange = new LcmCrdt.Changes.SetOrderChange<ExampleSentence>(exampleSentence.Id, 10);
        yield return new ChangeWithDependencies(setExampleSentenceOrderChange, [createExampleSentenceChange]);

        var exampleMoveTargetSense = new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "example move target" } } };
        var createExampleMoveTargetSenseChange = new CreateSenseChange(exampleMoveTargetSense, entry.Id);
        yield return new ChangeWithDependencies(createExampleMoveTargetSenseChange, [createEntryChange]);
        var moveExampleSentenceToSenseChange = new MoveExampleSentenceToSenseChange(exampleSentence.Id, exampleMoveTargetSense.Id, 1);
        yield return new ChangeWithDependencies(moveExampleSentenceToSenseChange, [createExampleSentenceChange, createExampleMoveTargetSenseChange]);

        var setPictureOrderChange = new ReorderSensePictureChange(picture.Id, sense.Id, 10);
        yield return new ChangeWithDependencies(setPictureOrderChange, [createSenseChange, createSensePictureChange]);

        var updatePictureChange = new UpdateSensePictureChange(picture.Id, sense.Id, new JsonPatchDocument<Picture>()
            .Replace(pic => pic.Caption, new() { { "en", new RichString("test caption update") } }));
        yield return new ChangeWithDependencies(updatePictureChange, [createSenseChange, createSensePictureChange]);

        var removePictureChange = new RemoveSensePictureChange(picture.Id, sense.Id);
        yield return new ChangeWithDependencies(removePictureChange, [createSenseChange, createSensePictureChange, setPictureOrderChange, updatePictureChange]);

        var setComplexFormComponentOrderChange = new LcmCrdt.Changes.SetOrderChange<ComplexFormComponent>(complexFormComponent.Id, 10);
        yield return new ChangeWithDependencies(setComplexFormComponentOrderChange, [createComplexFormComponentChange]);

        var setWritingSystemOrderChange = new LcmCrdt.Changes.SetOrderChange<WritingSystem>(writingSystem.Id, 10);
        yield return new ChangeWithDependencies(setWritingSystemOrderChange, [createWritingSystemChange]);

        var publication = new Publication { Id = Guid.NewGuid(), Name = { { "en", "Main" } } };
        var createPublicationChange = new CreatePublicationChange(publication.Id, publication.Name);
        yield return new ChangeWithDependencies(createPublicationChange);

        var publication2 = new Publication { Id = Guid.NewGuid(), Name = { { "en", "Second" } } };
        var createPublication2Change = new CreatePublicationChange(publication2.Id, publication2.Name);
        yield return new ChangeWithDependencies(createPublication2Change);

        var setMainPublicationChange = new SetMainPublicationChange(publication.Id);
        yield return new ChangeWithDependencies(setMainPublicationChange, [createPublicationChange]);

        var addPublicationChange = new AddPublicationChange(entry.Id, publication);
        yield return new ChangeWithDependencies(addPublicationChange, [createPublicationChange, createEntryChange]);

        var replacePublicationChange = new ReplacePublicationChange(entry.Id, publication2, publication.Id);
        yield return new ChangeWithDependencies(replacePublicationChange, [createPublicationChange, addPublicationChange, createPublication2Change]);

        var removePublicationChange = new RemovePublicationChange(entry.Id, publication2.Id);
        yield return new ChangeWithDependencies(removePublicationChange, [replacePublicationChange]);

        yield return new ChangeWithDependencies(new CreateRemoteResourceChange<LcmFileMetadata>(Guid.NewGuid(), "test-remote-id"));
        var createRemoteResourcePendingUploadChange = new CreateRemoteResourcePendingUploadChange<LcmFileMetadata>(Guid.NewGuid());
        yield return new ChangeWithDependencies(createRemoteResourcePendingUploadChange);
        yield return new ChangeWithDependencies(
            new RemoteResourceUploadedChange<LcmFileMetadata>(createRemoteResourcePendingUploadChange.EntityId, "test-remote-id"),
            [createRemoteResourcePendingUploadChange]);
        yield return new ChangeWithDependencies(
            new SetRemoteResourceMetadataChange<LcmFileMetadata>(createRemoteResourcePendingUploadChange.EntityId, new LcmFileMetadata("test.txt", "text/plain")),
            [createRemoteResourcePendingUploadChange]);

        var createRemoteResourceChange = new CreateRemoteResourceChange<LcmFileMetadata>(Guid.NewGuid(), "test-remote-id2");
        yield return new ChangeWithDependencies(createRemoteResourceChange);
        yield return new ChangeWithDependencies(new DeleteRemoteResourceChange<LcmFileMetadata>(createRemoteResourceChange.EntityId), [createRemoteResourceChange]);

        var customView = new CustomView
        {
            Id = Guid.NewGuid(),
            Name = "Test View",
            Base = ViewBase.FwLite,
            EntryFields = [new ViewField { FieldId = "lexemeForm" }],
            SenseFields = [],
            ExampleFields = [new ViewField { FieldId = "sentence" }],
            Vernacular = null,
            Analysis = [new ViewWritingSystem { WsId = "en" }],
        };
        var createCustomViewChange = new CreateCustomViewChange(
            customView.Id,
            customView
        );
        yield return new ChangeWithDependencies(createCustomViewChange);
        var editCustomViewChange = new EditCustomViewChange(
            customView.Id,
            customView with
            {
                Name = "Updated View",
                Base = ViewBase.FieldWorks,
                EntryFields = [new ViewField { FieldId = "citationForm" }],
                SenseFields = [new ViewField { FieldId = "definition" }],
                ExampleFields = [],
                Vernacular = [new ViewWritingSystem { WsId = "fr" }],
                Analysis = null
            });
        yield return new ChangeWithDependencies(editCustomViewChange, [createCustomViewChange]);

        var plugin = new Plugin
        {
            Id = Guid.NewGuid(),
            Name = "Test Plugin",
            MediaUri = new MediaUri(Guid.NewGuid(), "test.lexbox.org"),
            FileSize = 42,
            Permissions = ["edit"],
            Contexts = ["entry"],
            Requires = ["history"],
        };
        var createPluginChange = new CreatePluginChange(plugin.Id, plugin);
        yield return new ChangeWithDependencies(createPluginChange);
        var editPluginChange = new EditPluginChange(
            plugin.Id,
            plugin with
            {
                Name = "Updated Plugin",
                MediaUri = new MediaUri(Guid.NewGuid(), "test.lexbox.org"),
                FileSize = 43,
            });
        yield return new ChangeWithDependencies(editPluginChange, [createPluginChange]);

        var commentThread = new CommentThread
        {
            Id = Guid.NewGuid(),
            SubjectId = entry.Id,
            SubjectType = SubjectType.Entry,
            Status = ThreadStatus.Open,
            AuthorId = "author-id",
            AuthorName = "Author",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        var createCommentThreadChange = new CreateCommentThreadChange(commentThread);
        yield return new ChangeWithDependencies(createCommentThreadChange, [createEntryChange]);

        var userComment = new UserComment
        {
            Id = Guid.NewGuid(),
            CommentThreadId = commentThread.Id,
            Text = "Test comment",
            AuthorId = "author-id",
            AuthorName = "Author",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        var createUserCommentChange = new CreateUserCommentChange(userComment);
        yield return new ChangeWithDependencies(createUserCommentChange, [createCommentThreadChange]);

        var editUserCommentChange = new EditUserCommentChange(userComment.Id, "Updated comment", DateTimeOffset.UtcNow);
        yield return new ChangeWithDependencies(editUserCommentChange, [createUserCommentChange]);

        var closeCommentThreadChange = new SetCommentThreadStatusChange(commentThread.Id, ThreadStatus.Closed, DateTimeOffset.UtcNow);
        yield return new ChangeWithDependencies(closeCommentThreadChange, [createCommentThreadChange]);

        foreach (var change in GetMergeChanges(entry, createEntryChange)) yield return change;
    }
}
