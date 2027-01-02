using FluentValidation;
using MiniLcm.Exceptions;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Wrappers;

namespace MiniLcm.Validators;

public class MiniLcmApiValidationWrapperFactory(MiniLcmValidators validators) : IMiniLcmWrapperFactory
{
    public IMiniLcmApi Create(IMiniLcmApi api, IProjectIdentifier _unused) => Create(api);

    public virtual IMiniLcmApi Create(IMiniLcmApi api)
    {
        return new MiniLcmApiValidationWrapper(api, validators);
    }

    /// <summary>
    /// The sync carries over changes that were already made elsewhere,
    /// so it must accept morph type changes that users can't make here,
    /// and write what only FieldWorks may change.
    /// </summary>
    public virtual IMiniLcmApi CreateForSync(IMiniLcmApi api)
    {
        return new MiniLcmApiValidationWrapper(api, validators, isSync: true);
    }
}

public partial class MiniLcmApiValidationWrapper(
    IMiniLcmApi api,
    MiniLcmValidators validators,
    bool isSync = false) : IMiniLcmApi
{
    private readonly IMiniLcmApi _api = api;

    // BeaKona.AutoInterface only forwards IMiniLcmReadApi methods.
    // IMiniLcmWriteApi methods are NOT auto-forwarded, ensuring compile-time
    // enforcement that all write methods are manually implemented below.
    [BeaKona.AutoInterface]
    private IMiniLcmReadApi ReadApi => _api;

    #region WritingSystem

    public async Task<WritingSystem> CreateWritingSystem(WritingSystem writingSystem, BetweenPosition<WritingSystemId?>? between = null)
    {
        await validators.ValidateAndThrow(writingSystem);
        return await _api.CreateWritingSystem(writingSystem, between);
    }

    public async Task<WritingSystem> UpdateWritingSystem(WritingSystemId id, WritingSystemType type, UpdateObjectInput<WritingSystem> update)
    {
        await validators.ValidateAndThrow(update);
        // The patch alone can't show cross-field rules (e.g. collation rules vs. locale), so validate the patched result
        var current = await ReadApi.GetWritingSystem(id, type);
        if (current is not null)
        {
            var patched = current.Copy();
            update.Apply(patched);
            await validators.ValidateAndThrow(patched);
        }
        return await _api.UpdateWritingSystem(id, type, update);
    }

    public async Task<WritingSystem> UpdateWritingSystem(WritingSystem before, WritingSystem after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        return await _api.UpdateWritingSystem(before, after, api ?? this);
    }

    public Task MoveWritingSystem(WritingSystemId id, WritingSystemType type, BetweenPosition<WritingSystemId?> between)
    {
        return _api.MoveWritingSystem(id, type, between);
    }

    #endregion

    #region PartOfSpeech

    public async Task<PartOfSpeech> CreatePartOfSpeech(PartOfSpeech partOfSpeech)
    {
        await validators.ValidateAndThrow(partOfSpeech);
        return await _api.CreatePartOfSpeech(partOfSpeech);
    }

    public Task<PartOfSpeech> UpdatePartOfSpeech(Guid id, UpdateObjectInput<PartOfSpeech> update)
    {
        return _api.UpdatePartOfSpeech(id, update);
    }

    public Task SubmitUpdatePartOfSpeech(Guid id, UpdateObjectInput<PartOfSpeech> update)
    {
        return _api.SubmitUpdatePartOfSpeech(id, update);
    }

    public async Task<PartOfSpeech> UpdatePartOfSpeech(PartOfSpeech before, PartOfSpeech after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        return await _api.UpdatePartOfSpeech(before, after, api ?? this);
    }

    public Task DeletePartOfSpeech(Guid id)
    {
        return _api.DeletePartOfSpeech(id);
    }

    #endregion

    #region Publication

    public async Task<Publication> CreatePublication(Publication pub)
    {
        await validators.ValidateAndThrow(pub);
        if (pub.IsMain && await GetExistingMain() is not null)
            throw new ValidationException("Cannot create a second main publication. A main publication already exists.");
        return await _api.CreatePublication(pub);
    }

    public async Task<Publication> UpdatePublication(Guid id, UpdateObjectInput<Publication> update)
    {
        await validators.ValidateAndThrow(update);
        if (update.TryGetPropertyChange<Publication, bool>(nameof(Publication.IsMain), out var isMain) && isMain)
            await ThrowIfAnotherMainExists(id);
        return await _api.UpdatePublication(id, update);
    }

    public async Task SubmitUpdatePublication(Guid id, UpdateObjectInput<Publication> update)
    {
        await validators.ValidateAndThrow(update);
        if (update.TryGetPropertyChange<Publication, bool>(nameof(Publication.IsMain), out var isMain) && isMain)
            await ThrowIfAnotherMainExists(id);
        await _api.SubmitUpdatePublication(id, update);
    }

    public async Task<Publication> UpdatePublication(Publication before, Publication after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        // This overload bypasses PublicationUpdateValidator, so enforce the single-main invariant here too.
        if (after.IsMain && !before.IsMain)
            await ThrowIfAnotherMainExists(after.Id);
        if (before.IsMain && !after.IsMain)
            throw new ValidationException("Cannot turn off the IsMain flag on a publication; the main publication is fixed.");
        return await _api.UpdatePublication(before, after, api ?? this);
    }

    public Task DeletePublication(Guid id)
    {
        return _api.DeletePublication(id);
    }

    private async Task ThrowIfAnotherMainExists(Guid id)
    {
        if (await GetExistingMain() is { } main && main.Id != id)
            throw new ValidationException("Cannot set IsMain on this publication. Another publication is already the main publication.");
    }

    private async Task<Publication?> GetExistingMain()
    {
        await foreach (var publication in _api.GetPublications())
        {
            if (publication.IsMain) return publication;
        }
        return null;
    }

    #endregion

    #region SemanticDomain

    public async Task<SemanticDomain> CreateSemanticDomain(SemanticDomain semanticDomain)
    {
        await validators.ValidateAndThrow(semanticDomain);
        return await _api.CreateSemanticDomain(semanticDomain);
    }

    public Task<SemanticDomain> UpdateSemanticDomain(Guid id, UpdateObjectInput<SemanticDomain> update)
    {
        return _api.UpdateSemanticDomain(id, update);
    }

    public Task SubmitUpdateSemanticDomain(Guid id, UpdateObjectInput<SemanticDomain> update)
    {
        return _api.SubmitUpdateSemanticDomain(id, update);
    }

    public async Task<SemanticDomain> UpdateSemanticDomain(SemanticDomain before, SemanticDomain after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        return await _api.UpdateSemanticDomain(before, after, api ?? this);
    }

    public Task DeleteSemanticDomain(Guid id)
    {
        return _api.DeleteSemanticDomain(id);
    }

    #endregion

    #region ComplexFormType

    public async Task<ComplexFormType> CreateComplexFormType(ComplexFormType complexFormType)
    {
        await validators.ValidateAndThrow(complexFormType);
        return await _api.CreateComplexFormType(complexFormType);
    }

    public Task<ComplexFormType> UpdateComplexFormType(Guid id, UpdateObjectInput<ComplexFormType> update)
    {
        return _api.UpdateComplexFormType(id, update);
    }

    public Task SubmitUpdateComplexFormType(Guid id, UpdateObjectInput<ComplexFormType> update)
    {
        return _api.SubmitUpdateComplexFormType(id, update);
    }

    public async Task<ComplexFormType> UpdateComplexFormType(ComplexFormType before, ComplexFormType after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        return await _api.UpdateComplexFormType(before, after, api ?? this);
    }

    public Task DeleteComplexFormType(Guid id)
    {
        return _api.DeleteComplexFormType(id);
    }

    #endregion

    #region VariantType

    public async Task<VariantType> CreateVariantType(VariantType variantType)
    {
        await validators.ValidateAndThrow(variantType);
        return await _api.CreateVariantType(variantType);
    }

    public Task<VariantType> UpdateVariantType(Guid id, UpdateObjectInput<VariantType> update)
    {
        return _api.UpdateVariantType(id, update);
    }

    public Task SubmitUpdateVariantType(Guid id, UpdateObjectInput<VariantType> update)
    {
        return _api.SubmitUpdateVariantType(id, update);
    }

    public async Task<VariantType> UpdateVariantType(VariantType before, VariantType after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        return await _api.UpdateVariantType(before, after, api ?? this);
    }

    public Task DeleteVariantType(Guid id)
    {
        return _api.DeleteVariantType(id);
    }

    #endregion

    #region MorphType

    public async Task<MorphType> CreateMorphType(MorphType morphType)
    {
        await validators.ValidateAndThrow(morphType);
        return await _api.CreateMorphType(morphType);
    }

    public async Task<MorphType> UpdateMorphType(Guid id, UpdateObjectInput<MorphType> update)
    {
        await validators.ValidateAndThrow(update);
        return await _api.UpdateMorphType(id, update);
    }

    public async Task<MorphType> UpdateMorphType(MorphType before, MorphType after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        return await _api.UpdateMorphType(before, after, api ?? this);
    }

    #endregion

    #region Entry

    public async Task<Entry> CreateEntry(Entry entry, CreateEntryOptions? options = null)
    {
        await validators.ValidateAndThrow(entry);
        // Left out, they are created later, when the senses they point at may have moved
        if (options is null or { IncludeComplexFormsAndComponents: true })
        {
            await ThrowIfComponentSenseNotInEntry(entry, [..entry.Components, ..entry.ComplexForms]);
            await ThrowIfMainSenseNotInEntry(entry, [..entry.VariantOf, ..entry.Variants]);
            await ThrowIfCreatesLoop(ToLinks(entry));
        }
        entry = await ValidateNewCustomFieldTexts(entry);
        return await _api.CreateEntry(entry, options);
    }

    public async Task<Entry> UpdateEntry(Guid id, UpdateObjectInput<Entry> update)
    {
        await ValidateMorphTypeChange(id, update);
        ThrowIfPatchesCustomFields(update);
        return await _api.UpdateEntry(id, update);
    }

    public async Task SubmitUpdateEntry(Guid id, UpdateObjectInput<Entry> update)
    {
        await ValidateMorphTypeChange(id, update);
        ThrowIfPatchesCustomFields(update);
        await _api.SubmitUpdateEntry(id, update);
    }

    public async Task<Entry> UpdateEntry(Entry before, Entry after, IMiniLcmApi? api, Entry? onlyIfStill)
    {
        await validators.ValidateAndThrow(after);
        await ValidateMorphTypeChange(before, after);
        // Only new links: an existing one may point at a sense that has since moved to another entry.
        var existing = before.Components.Concat(before.ComplexForms).Select(ComponentKey).ToHashSet();
        var existingVariants = before.VariantOf.Concat(before.Variants).Select(v => v.Ends()).ToHashSet();
        ComplexFormComponent[] newComponents = [..after.Components.Concat(after.ComplexForms).Where(c => !existing.Contains(ComponentKey(c)))];
        Variant[] newVariants = [..after.VariantOf.Concat(after.Variants).Where(v => !existingVariants.Contains(v.Ends()))];
        await ThrowIfComponentSenseNotInEntry(after, newComponents);
        await ThrowIfMainSenseNotInEntry(after, newVariants);
        await ThrowIfCreatesLoop(ToLinks(after, newComponents, newVariants), removed: [..ToLinks(before).Except(ToLinks(after))]);
        await ValidateCustomFieldTextChanges(before, after);
        return await _api.UpdateEntry(before, after, api ?? this, onlyIfStill);
    }

    private static (Guid, Guid, Guid?) ComponentKey(ComplexFormComponent c) =>
        (c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId);

    private async Task ThrowIfComponentSenseNotInEntry(Entry entry, IEnumerable<ComplexFormComponent> components)
    {
        foreach (var component in components)
        {
            if (component.ComponentSenseId is not { } senseId) continue;
            var componentEntryId = component.ComponentEntryId == Guid.Empty ? entry.Id : component.ComponentEntryId;
            var senseEntryId = entry.Senses.Any(s => s.Id == senseId)
                ? entry.Id
                : (await ReadApi.GetSense(senseId))?.EntryId;
            ThrowIfSenseEntryMismatch(senseId, senseEntryId, componentEntryId);
        }
    }

    private async Task ThrowIfMainSenseNotInEntry(Entry entry, IEnumerable<Variant> variants)
    {
        foreach (var variant in variants)
        {
            if (variant.MainSenseId is not { } senseId) continue;
            var mainEntryId = variant.MainEntryId == Guid.Empty ? entry.Id : variant.MainEntryId;
            var senseEntryId = entry.Senses.Any(s => s.Id == senseId)
                ? entry.Id
                : (await ReadApi.GetSense(senseId))?.EntryId;
            ThrowIfSenseEntryMismatch(senseId, senseEntryId, mainEntryId);
        }
    }

    private static void ThrowIfSenseEntryMismatch(Guid senseId, Guid? senseEntryId, Guid linkedEntryId)
    {
        if (senseEntryId is not null && senseEntryId != linkedEntryId)
            throw new ValidationException(
                $"Linked sense {senseId} belongs to entry {senseEntryId}, not to linked entry {linkedEntryId}");
    }

    /// <summary>A new entry's links may leave out its own id</summary>
    private static LinkGraph.Link[] ToLinks(Entry entry) =>
        ToLinks(entry, entry.Components.Concat(entry.ComplexForms), entry.VariantOf.Concat(entry.Variants));

    private static LinkGraph.Link[] ToLinks(Entry entry, IEnumerable<ComplexFormComponent> components, IEnumerable<Variant> variants)
    {
        return [..components.Select(ToLink).Concat(variants.Select(ToLink)).Select(l => l with
        {
            FromEntryId = l.FromEntryId == Guid.Empty ? entry.Id : l.FromEntryId,
            ToEntryId = l.ToEntryId == Guid.Empty ? entry.Id : l.ToEntryId,
        })];
    }

    private static LinkGraph.Link ToLink(ComplexFormComponent c) =>
        new(c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId is not null);

    private static LinkGraph.Link ToLink(Variant v) =>
        new(v.VariantEntryId, v.MainEntryId, v.MainSenseId is not null);

    private async Task ThrowIfCreatesLoop(LinkGraph.Link[] added, LinkGraph.Link[]? removed = null)
    {
        foreach (var link in added)
        {
            if (await LinkGraph.WouldCreateLoop(link, LinksFrom, throughSenses: true))
                throw new ValidationException("This link would create a loop: an entry can't be a component or a variant of itself, also not through other entries.");
        }

        async IAsyncEnumerable<LinkGraph.Link> LinksFrom(Guid entryId)
        {
            foreach (var link in added.Where(l => l.FromEntryId == entryId)) yield return link;
            if (await ReadApi.GetEntry(entryId) is not { } entry) yield break;
            foreach (var link in entry.Components.Select(ToLink).Concat(entry.VariantOf.Select(ToLink)))
            {
                if (removed?.Contains(link) is not true) yield return link;
            }
        }
    }

    private async Task ValidateMorphTypeChange(Guid entryId, UpdateObjectInput<Entry> update)
    {
        // Saves loading the entry for updates that leave the morph type alone
        if (isSync || !update.Patch.Operations.Any(op =>
                op.Path?.Contains(nameof(Entry.MorphType), StringComparison.OrdinalIgnoreCase) is true)) return;
        var current = await ReadApi.GetEntry(entryId);
        if (current is null) return;
        var patched = current.Copy();
        update.Apply(patched);
        ThrowIfMorphTypeChangeNotAllowed(current, current, patched);
    }

    private async Task ValidateMorphTypeChange(Entry before, Entry after)
    {
        if (isSync || before.MorphType == after.MorphType) return;
        // before may be out of date
        var current = await ReadApi.GetEntry(after.Id);
        if (current is not null) ThrowIfMorphTypeChangeNotAllowed(current, before, after);
    }

    private static void ThrowIfMorphTypeChangeNotAllowed(Entry current, Entry before, Entry after)
    {
        if (current.MorphType == after.MorphType) return;
        if (!current.MorphType.CanChangeTo(after.MorphType))
            throw new ValidationException($"Cannot change the morph type from {current.MorphType} to {after.MorphType}. Change it in FieldWorks instead.");
        // FieldWorks deletes the components of an entry that becomes a root. Those that the same edit takes away are gone by then
        if (after.MorphType.IsRoot() && (after.Components.Count > 0
                || current.Components.Any(c => !before.Components.Exists(b => (b.ComponentEntryId, b.ComponentSenseId) == (c.ComponentEntryId, c.ComponentSenseId)))))
            throw new ValidationException($"Cannot change the morph type to {after.MorphType} while the entry has components. Remove them first.");
    }

    public Task DeleteEntry(Guid id, Entry? onlyIfStill)
    {
        return _api.DeleteEntry(id, onlyIfStill);
    }

    public async Task<Entry> MergeEntries(Entry source, Entry target, Entry result, IReadOnlyDictionary<Guid, Guid>? combinedSenses = null, bool customTextsChosen = false)
    {
        await validators.ValidateAndThrow(result);
        if (result.Id != target.Id) throw new ValidationException("The result of a merge must be the entry that stays.");
        if (source.Id == target.Id) throw new ValidationException("An entry can't be merged into itself.");
        // Not as the user saw them: others may have changed them since
        var currentSource = await ReadApi.GetEntry(source.Id) ?? throw NotFoundException.ForType<Entry>(source.Id);
        var currentTarget = await ReadApi.GetEntry(target.Id) ?? throw NotFoundException.ForType<Entry>(target.Id);
        if (currentSource.MorphType.IsAffix() != currentTarget.MorphType.IsAffix() || result.MorphType.IsAffix() != currentTarget.MorphType.IsAffix())
            throw new ValidationException("An affix can't be merged with an entry that isn't one.");
        ThrowIfSensesCantBeCombined(currentSource, currentTarget, combinedSenses);
        if (await IsLinkedThroughOthers(currentSource, currentTarget) || await IsLinkedThroughOthers(currentTarget, currentSource))
            throw new ValidationException("These entries can't be merged, because their links would create a loop through another entry.");
        return await _api.MergeEntries(source, target, result, combinedSenses, customTextsChosen);
    }

    private static void ThrowIfSensesCantBeCombined(Entry source, Entry target, IReadOnlyDictionary<Guid, Guid>? combinedSenses)
    {
        foreach (var (senseId, intoId) in combinedSenses ?? new Dictionary<Guid, Guid>())
        {
            foreach (var id in new[] { senseId, intoId })
            {
                if (source.Senses.Concat(target.Senses).All(s => s.Id != id)) throw NotFoundException.ForType<Sense>(id);
            }
            if (combinedSenses!.ContainsKey(intoId))
                throw new ValidationException($"Sense {senseId} can't become part of {intoId}, because that one becomes part of another sense.");
        }
    }

    /// <summary>A direct link just goes when the two are merged. One through another entry would then lead back to where it started.</summary>
    private async Task<bool> IsLinkedThroughOthers(Entry from, Entry to)
    {
        return await LinkGraph.WouldCreateLoop(new(to.Id, from.Id, false), LinksFrom, throughSenses: true);

        async IAsyncEnumerable<LinkGraph.Link> LinksFrom(Guid entryId)
        {
            if ((entryId == from.Id ? from : await ReadApi.GetEntry(entryId)) is not { } entry) yield break;
            foreach (var link in entry.Components.Select(ToLink).Concat(entry.VariantOf.Select(ToLink)))
            {
                if (entryId != from.Id || link.ToEntryId != to.Id) yield return link;
            }
        }
    }

    public Task<Entry[]> UndoMergeEntries(Guid mergedEntryId)
    {
        return _api.UndoMergeEntries(mergedEntryId);
    }

    public async Task<ComplexFormComponent> CreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? position = null)
    {
        if (complexFormComponent.ComponentSenseId is { } senseId)
            ThrowIfSenseEntryMismatch(senseId, (await ReadApi.GetSense(senseId))?.EntryId, complexFormComponent.ComponentEntryId);
        await ThrowIfCreatesLoop([ToLink(complexFormComponent)]);
        return await _api.CreateComplexFormComponent(complexFormComponent, position);
    }

    public Task SubmitCreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? position = null)
    {
        return _api.SubmitCreateComplexFormComponent(complexFormComponent, position);
    }

    public Task MoveComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent> between)
    {
        return _api.MoveComplexFormComponent(complexFormComponent, between);
    }

    public Task SubmitMoveComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent> between)
    {
        return _api.SubmitMoveComplexFormComponent(complexFormComponent, between);
    }

    public Task SubmitMoveSense(Guid entryId, Guid senseId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        return _api.SubmitMoveSense(entryId, senseId, position, kind);
    }

    public Task SubmitMoveExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        return _api.SubmitMoveExampleSentence(entryId, senseId, exampleSentenceId, position, kind);
    }

    public Task DeleteComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        return _api.DeleteComplexFormComponent(complexFormComponent);
    }

    public Task AddComplexFormType(Guid entryId, Guid complexFormTypeId)
    {
        return _api.AddComplexFormType(entryId, complexFormTypeId);
    }

    public Task RemoveComplexFormType(Guid entryId, Guid complexFormTypeId)
    {
        return _api.RemoveComplexFormType(entryId, complexFormTypeId);
    }

    public Task AddPublication(Guid entryId, Guid publicationId)
    {
        return _api.AddPublication(entryId, publicationId);
    }

    public Task RemovePublication(Guid entryId, Guid publicationId)
    {
        return _api.RemovePublication(entryId, publicationId);
    }

    public Task<Allomorph> AddAllomorph(Guid entryId, Guid id, MultiString form, MorphTypeKind morphType)
    {
        return _api.AddAllomorph(entryId, id, form, morphType);
    }

    #endregion

    #region Variant

    public async Task<Variant> CreateVariant(Variant variant)
    {
        await validators.ValidateAndThrow(variant);
        if (variant.MainSenseId is { } senseId)
            ThrowIfSenseEntryMismatch(senseId, (await ReadApi.GetSense(senseId))?.EntryId, variant.MainEntryId);
        await ThrowIfCreatesLoop([ToLink(variant)]);
        return await _api.CreateVariant(variant);
    }

    public async Task SubmitCreateVariant(Variant variant)
    {
        await validators.ValidateAndThrow(variant);
        await _api.SubmitCreateVariant(variant);
    }

    public async Task<Variant> UpdateVariant(Variant before, Variant after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        if (before.Ends() != after.Ends())
            throw new ValidationException("A variant can't be changed to another entry or sense: delete it and create a new one.");
        return await _api.UpdateVariant(before, after, api ?? this);
    }

    public async Task SubmitUpdateVariant(Variant variant, UpdateObjectInput<Variant> update)
    {
        await validators.ValidateAndThrow(update);
        await _api.SubmitUpdateVariant(variant, update);
    }

    public Task DeleteVariant(Variant variant)
    {
        return _api.DeleteVariant(variant);
    }

    public Task AddVariantType(Variant variant, Guid variantTypeId)
    {
        return _api.AddVariantType(variant, variantTypeId);
    }

    public Task RemoveVariantType(Variant variant, Guid variantTypeId)
    {
        return _api.RemoveVariantType(variant, variantTypeId);
    }

    #endregion

    #region Sense

    public async Task<Sense> CreateSense(Guid entryId, Sense sense, BetweenPosition? between = null)
    {
        await validators.ValidateAndThrow(sense);
        sense = await ValidateNewCustomFieldTexts(sense);
        return await _api.CreateSense(entryId, sense, between);
    }

    public async Task SubmitCreateSense(Guid entryId, Sense sense, BetweenPosition? position = null)
    {
        await validators.ValidateAndThrow(sense);
        sense = await ValidateNewCustomFieldTexts(sense);
        await _api.SubmitCreateSense(entryId, sense, position);
    }

    public async Task<Sense> UpdateSense(Guid entryId, Guid senseId, UpdateObjectInput<Sense> update)
    {
        ThrowIfPatchesCustomFields(update);
        await validators.ValidateAndThrow(update);
        return await _api.UpdateSense(entryId, senseId, update);
    }

    public async Task SubmitUpdateSense(Guid entryId, Guid senseId, UpdateObjectInput<Sense> update)
    {
        ThrowIfPatchesCustomFields(update);
        await validators.ValidateAndThrow(update);
        await _api.SubmitUpdateSense(entryId, senseId, update);
    }

    public async Task<Sense> UpdateSense(Guid entryId, Sense before, Sense after, IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        await ValidateCustomFieldTextChanges(before, after);
        return await _api.UpdateSense(entryId, before, after, api ?? this);
    }

    public Task MoveSense(Guid entryId, Guid senseId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        return _api.MoveSense(entryId, senseId, position, kind);
    }

    public Task DeleteSense(Guid entryId, Guid senseId)
    {
        return _api.DeleteSense(entryId, senseId);
    }

    public async Task AddSemanticDomainToSense(Guid senseId, SemanticDomain semanticDomain)
    {
        await validators.ValidateAndThrow(semanticDomain);
        await _api.AddSemanticDomainToSense(senseId, semanticDomain);
    }

    public Task RemoveSemanticDomainFromSense(Guid senseId, Guid semanticDomainId)
    {
        return _api.RemoveSemanticDomainFromSense(senseId, semanticDomainId);
    }

    public Task SetSensePartOfSpeech(Guid senseId, Guid? partOfSpeechId)
    {
        return _api.SetSensePartOfSpeech(senseId, partOfSpeechId);
    }

    #endregion

    #region ExampleSentence

    public async Task<ExampleSentence> CreateExampleSentence(Guid entryId,
        Guid senseId,
        ExampleSentence exampleSentence,
        BetweenPosition? between = null)
    {
        await validators.ValidateAndThrow(exampleSentence);
        exampleSentence = await ValidateNewCustomFieldTexts(exampleSentence);
        return await _api.CreateExampleSentence(entryId, senseId, exampleSentence, between);
    }

    public async Task SubmitCreateExampleSentence(Guid entryId, Guid senseId, ExampleSentence exampleSentence, BetweenPosition? position = null)
    {
        await validators.ValidateAndThrow(exampleSentence);
        exampleSentence = await ValidateNewCustomFieldTexts(exampleSentence);
        await _api.SubmitCreateExampleSentence(entryId, senseId, exampleSentence, position);
    }

    public async Task<ExampleSentence> UpdateExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId, UpdateObjectInput<ExampleSentence> update)
    {
        ThrowIfPatchesCustomFields(update);
        return await _api.UpdateExampleSentence(entryId, senseId, exampleSentenceId, update);
    }

    public async Task SubmitUpdateExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId, UpdateObjectInput<ExampleSentence> update)
    {
        ThrowIfPatchesCustomFields(update);
        await _api.SubmitUpdateExampleSentence(entryId, senseId, exampleSentenceId, update);
    }

    public async Task<ExampleSentence> UpdateExampleSentence(Guid entryId,
        Guid senseId,
        ExampleSentence before,
        ExampleSentence after,
        IMiniLcmApi? api = null)
    {
        await validators.ValidateAndThrow(after);
        await ValidateCustomFieldTextChanges(before, after);
        return await _api.UpdateExampleSentence(entryId, senseId, before, after, api ?? this);
    }

    public Task MoveExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        return _api.MoveExampleSentence(entryId, senseId, exampleSentenceId, position, kind);
    }

    public Task DeleteExampleSentence(Guid entryId, Guid senseId, Guid exampleSentenceId)
    {
        return _api.DeleteExampleSentence(entryId, senseId, exampleSentenceId);
    }

    public async Task AddTranslation(Guid entryId, Guid senseId, Guid exampleSentenceId, Translation translation)
    {
        await validators.ValidateAndThrow(translation);
        await _api.AddTranslation(entryId, senseId, exampleSentenceId, translation);
    }

    public Task RemoveTranslation(Guid entryId, Guid senseId, Guid exampleSentenceId, Guid translationId)
    {
        return _api.RemoveTranslation(entryId, senseId, exampleSentenceId, translationId);
    }

    public Task UpdateTranslation(Guid entryId, Guid senseId, Guid exampleSentenceId, Guid translationId, UpdateObjectInput<Translation> update)
    {
        return _api.UpdateTranslation(entryId, senseId, exampleSentenceId, translationId, update);
    }

    #endregion

    #region Picture

    public Task<Picture> CreatePicture(Guid entryId, Guid senseId, Picture picture, BetweenPosition? position = null)
    {
        return _api.CreatePicture(entryId, senseId, picture, position);
    }

    public async Task SubmitCreatePicture(Guid entryId, Guid senseId, Picture picture, BetweenPosition? position = null)
    {
        await _api.SubmitCreatePicture(entryId, senseId, picture, position);
    }

    public async Task<Picture> UpdatePicture(Guid entryId, Guid senseId, Guid pictureId, UpdateObjectInput<Picture> update)
    {
        await validators.ValidateAndThrow(update);
        return await _api.UpdatePicture(entryId, senseId, pictureId, update);
    }

    public async Task SubmitUpdatePicture(Guid entryId, Guid senseId, Guid pictureId, UpdateObjectInput<Picture> update)
    {
        await validators.ValidateAndThrow(update);
        await _api.SubmitUpdatePicture(entryId, senseId, pictureId, update);
    }

    public Task<Picture> UpdatePicture(Guid entryId, Guid senseId, Picture before, Picture after, IMiniLcmApi? api = null)
    {
        return _api.UpdatePicture(entryId, senseId, before, after, api ?? this);
    }

    public async Task MovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        await _api.MovePicture(entryId, senseId, pictureId, position, kind);
    }

    public async Task SubmitMovePicture(Guid entryId, Guid senseId, Guid pictureId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        await _api.SubmitMovePicture(entryId, senseId, pictureId, position, kind);
    }

    public Task DeletePicture(Guid entryId, Guid senseId, Guid pictureId)
    {
        return _api.DeletePicture(entryId, senseId, pictureId);
    }

    #endregion

    #region Bulk Import

    // Bulk import forwards to the inner api, which preserves source data (including empty FLEx values)
    // by not routing through the validating single-entry CreateEntry.
    public Task BulkImportSemanticDomains(IAsyncEnumerable<SemanticDomain> semanticDomains)
    {
        return _api.BulkImportSemanticDomains(semanticDomains);
    }

    public Task BulkCreateEntries(IAsyncEnumerable<Entry> entries)
    {
        return _api.BulkCreateEntries(entries);
    }

    #endregion

    #region CustomView

    public Task<CustomView> CreateCustomView(CustomView customView)
    {
        return _api.CreateCustomView(customView);
    }

    public Task<CustomView> UpdateCustomView(CustomView customView, CustomView? before = null)
    {
        return _api.UpdateCustomView(customView, before);
    }

    public Task DeleteCustomView(Guid id)
    {
        return _api.DeleteCustomView(id);
    }

    public Task SetDefaultView(string? viewId)
    {
        return _api.SetDefaultView(viewId);
    }

    #endregion

    #region ReversalEntry

    // Written by the sync only, which passes on what FieldWorks has
    public Task CreateReversalEntries(IReadOnlyCollection<ReversalEntry> reversalEntries)
    {
        return _api.CreateReversalEntries(reversalEntries);
    }

    public Task UpdateReversalEntries(IReadOnlyCollection<(ReversalEntry Before, ReversalEntry After)> updates)
    {
        return _api.UpdateReversalEntries(updates);
    }

    public Task DeleteReversalEntries(IReadOnlyCollection<Guid> ids)
    {
        return _api.DeleteReversalEntries(ids);
    }

    #endregion

    #region Plugin

    public async Task<Plugin> CreatePlugin(Plugin plugin)
    {
        await validators.ValidateAndThrow(plugin);
        return await _api.CreatePlugin(plugin);
    }

    public async Task<Plugin> UpdatePlugin(Plugin plugin)
    {
        await validators.ValidateAndThrow(plugin);
        return await _api.UpdatePlugin(plugin);
    }

    public Task DeletePlugin(Guid id)
    {
        return _api.DeletePlugin(id);
    }

    #endregion

    #region Comments

    public Task<CommentThread> CreateCommentThread(CommentThread thread, UserComment firstComment)
    {
        return _api.CreateCommentThread(thread, firstComment);
    }

    public Task<UserComment> AddUserComment(Guid threadId, UserComment comment)
    {
        return _api.AddUserComment(threadId, comment);
    }

    public Task<UserComment> EditUserComment(Guid commentId, string text)
    {
        return _api.EditUserComment(commentId, text);
    }

    public Task<CommentThread> SetCommentThreadStatus(Guid threadId, ThreadStatus status)
    {
        return _api.SetCommentThreadStatus(threadId, status);
    }

    public Task DeleteUserComment(Guid commentId)
    {
        return _api.DeleteUserComment(commentId);
    }

    public Task DeleteCommentThread(Guid threadId)
    {
        return _api.DeleteCommentThread(threadId);
    }

    public Task MarkCommentRead(Guid commentId)
    {
        return _api.MarkCommentRead(commentId);
    }

    public Task MarkCommentThreadUnread(Guid threadId)
    {
        return _api.MarkCommentThreadUnread(threadId);
    }

    public Task MarkCommentThreadRead(Guid threadId)
    {
        return _api.MarkCommentThreadRead(threadId);
    }

    public Task<Guid[]> MarkAllCommentsRead()
    {
        return _api.MarkAllCommentsRead();
    }

    public Task MarkCommentsUnread(Guid[] commentIds)
    {
        return _api.MarkCommentsUnread(commentIds);
    }

    #endregion

    #region Review

    public Task<int> MarkReviewed(IReadOnlyCollection<CheckedEntry> entries)
    {
        return _api.MarkReviewed(entries);
    }

    public Task RemoveReviewMark(Guid entryId)
    {
        return _api.RemoveReviewMark(entryId);
    }

    #endregion

    #region File Operations

    public async Task<UploadFileResponse> SaveFile(Stream stream, LcmFileMetadata metadata)
    {
        await validators.ValidateAndThrow(metadata);
        return await _api.SaveFile(stream, metadata);
    }

    public Task DeleteFile(MediaUri mediaUri)
    {
        return _api.DeleteFile(mediaUri);
    }

    #endregion

    void IDisposable.Dispose()
    {
    }
}
