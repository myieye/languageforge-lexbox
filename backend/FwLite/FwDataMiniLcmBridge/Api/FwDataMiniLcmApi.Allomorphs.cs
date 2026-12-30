using MiniLcm.Models;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Api;

public partial class FwDataMiniLcmApi
{
    public IAsyncEnumerable<Allomorph> GetAllomorphs(Guid entryId)
    {
        if (!EntriesRepository.TryGetObject(entryId, out var entry)) return AsyncEnumerable.Empty<Allomorph>();
        return entry.AllAllomorphs.ToAsyncEnumerable().Select(FromLcmAllomorph);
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
