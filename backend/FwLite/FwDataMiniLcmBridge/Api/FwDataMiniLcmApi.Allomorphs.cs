using System.Text;
using FluentValidation;
using MiniLcm.Exceptions;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Api;

public partial class FwDataMiniLcmApi
{
    public IAsyncEnumerable<Allomorph> GetAllomorphs(Guid entryId)
    {
        if (!EntriesRepository.TryGetObject(entryId, out var entry)) return AsyncEnumerable.Empty<Allomorph>();
        return entry.AllAllomorphs.ToAsyncEnumerable().Select(FromLcmAllomorph);
    }

    public Task<NewAllomorphType> GetNewAllomorphType(Guid entryId)
    {
        return Task.FromResult(NewAllomorphType(GetEntryForAllomorph(entryId)));
    }

    public Task<Allomorph> AddAllomorph(Guid entryId, Guid id, MultiString form, MorphTypeKind morphType)
    {
        var entry = GetEntryForAllomorph(entryId);
        ValidateNewAllomorph(entry, id, form, morphType);
        IMoForm? allomorph = null;
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Add Allomorph",
            "Remove Allomorph",
            Cache.ServiceLocator.ActionHandler,
            () =>
            {
                allomorph = LcmHelpers.IsAffixMorphType(morphType)
                    ? Cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create(id)
                    : Cache.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create(id);
                entry.AlternateFormsOS.Add(allomorph);
                allomorph.MorphTypeRA = entry.LexemeFormOA.MorphTypeRA;
                UpdateLcmMultiString(allomorph.Form, form);
            });
        return Task.FromResult(FromLcmAllomorph(allomorph!));
    }

    private ILexEntry GetEntryForAllomorph(Guid entryId)
    {
        return EntriesRepository.TryGetObject(entryId, out var entry) ? entry : throw NotFoundException.ForType<Entry>(entryId);
    }

    // FieldWorks gives its HermitCrab parser the alternate forms first and the lexeme form last. The parser takes the
    // earlier form wherever it fits, and refuses the later one there unless both have the same conditions, where being
    // bound counts as a condition. So a new form of another type, or beside a lexeme form with conditions, can stop
    // words from parsing that parsed before.
    private static NewAllomorphType NewAllomorphType(ILexEntry entry)
    {
        if (entry.LexemeFormOA is not { } lexemeForm) return new(null, NewAllomorphProblem.NoLexemeForm);
        var morphType = LcmHelpers.FromLcmMorphType(lexemeForm.MorphTypeRA);
        if (!NeedsOnlyAText(morphType) || LcmHelpers.IsAffixMorphType(morphType) != lexemeForm is IMoAffixForm)
            return new(null, NewAllomorphProblem.MorphType);
        if (HasConditions(lexemeForm)) return new(null, NewAllomorphProblem.LexemeFormHasConditions);
        return new(morphType, null);
    }

    // An infix is ignored without a position, and each half of a circumfix pairs with every other half
    private static bool NeedsOnlyAText(MorphTypeKind morphType) => morphType
        is MorphTypeKind.Root or MorphTypeKind.BoundRoot or MorphTypeKind.Stem or MorphTypeKind.BoundStem
        or MorphTypeKind.Prefix or MorphTypeKind.Suffix
        or MorphTypeKind.Particle or MorphTypeKind.Phrase
        or MorphTypeKind.Clitic or MorphTypeKind.Enclitic or MorphTypeKind.Proclitic;

    private static bool HasConditions(IMoForm lexemeForm) => IsPattern(lexemeForm.Form.VernacularDefaultWritingSystem.Text) || lexemeForm switch
    {
        IMoStemAllomorph stem => stem.PhoneEnvRC.Count > 0,
        IMoAffixAllomorph affix => affix.PhoneEnvRC.Count > 0 || affix.PositionRS.Count > 0
            || affix.InflectionClassesRC.Count > 0 || affix.MsEnvPartOfSpeechRA is not null
            || affix.MsEnvFeaturesOA is { IsEmpty: false },
        _ => true, // an affix process
    };

    // Such as "[C][V]", which the parser ignores without an environment
    private static bool IsPattern(string? form) => form?.Contains('[') == true;

    private void ValidateNewAllomorph(ILexEntry entry, Guid id, MultiString form, MorphTypeKind morphType)
    {
        if (id == Guid.Empty) throw new ValidationException("An allomorph needs an id");
        if (Cache.ServiceLocator.ObjectRepository.TryGetObject(id, out _))
            throw new DuplicateObjectException($"The id {id} is already in use");
        var (expected, problem) = NewAllomorphType(entry);
        if (problem is not null) throw new ValidationException($"Allomorphs of this entry can only be added in FieldWorks: {problem}");
        if (expected != morphType) throw new ValidationException($"Cannot add a {morphType} to an entry whose lexeme form is a {expected}");
        if (form.Values.Count == 0 || form.Values.Values.Any(string.IsNullOrWhiteSpace))
            throw new ValidationException("An allomorph needs a text, and none that is empty");
        if (form.Values.Values.Any(IsPattern))
            throw new ValidationException("A form with '[' needs an environment, so it can only be added in FieldWorks");
        var vernacular = WritingSystemContainer.CurrentVernacularWritingSystems.Select(ws => (WritingSystemId)ws.Id).ToHashSet();
        var lexemeForm = FromLcmMultiString(entry.LexemeFormOA.Form);
        foreach (var ws in form.Values.Keys)
        {
            if (ws.IsAudio || !vernacular.Contains(ws))
                throw new ValidationException($"An allomorph can't have text in '{ws}', which isn't a vernacular writing system for text");
            // FieldWorks would name the entry after the allomorph there, and may renumber homographs
            if (string.IsNullOrEmpty(lexemeForm[ws]))
                throw new ValidationException($"Fill in the lexeme form of the entry in '{ws}' first");
        }
        if (entry.AllAllomorphs.Any(a => a.MorphTypeRA == entry.LexemeFormOA.MorphTypeRA && IsSameForm(FromLcmMultiString(a.Form), form)))
            throw new ValidationException("The entry already has this form");
    }

    /// <summary>They share a text, and don't differ in any writing system both have.</summary>
    private static bool IsSameForm(MultiString a, MultiString b)
    {
        var shared = a.Values.Where(t => !string.IsNullOrEmpty(b[t.Key])).ToArray();
        return shared.Length > 0 && shared.All(t => t.Value.Normalize(NormalizationForm.FormD) == b[t.Key].Normalize(NormalizationForm.FormD));
    }

    private Allomorph FromLcmAllomorph(IMoForm form)
    {
        return new Allomorph
        {
            Id = form.Guid,
            EntryId = form.Owner.Guid,
            IsLexemeForm = form.OwningFlid == LexEntryTags.kflidLexemeForm,
            Form = FromLcmMultiString(form.Form),
            MorphType = LcmHelpers.FromLcmMorphType(form.MorphTypeRA),
            Kind = form switch
            {
                IMoStemAllomorph => AllomorphKind.Stem,
                IMoAffixProcess => AllomorphKind.AffixProcess,
                _ => AllomorphKind.Affix,
            },
            IsAbstract = form.IsAbstract,
            // AllomorphEnvironments is null for an affix process
            Environments = [.. (form.AllomorphEnvironments ?? Enumerable.Empty<IPhEnvironment>())
                .Concat((form as IMoAffixAllomorph)?.PositionRS ?? Enumerable.Empty<IPhEnvironment>())
                .Distinct()
                .Select(env => new AllomorphEnvironment
                {
                    Id = env.Guid,
                    Text = env.StringRepresentation?.Text ?? string.Empty,
                    Name = FromLcmMultiString(env.Name),
                })],
        };
    }
}
