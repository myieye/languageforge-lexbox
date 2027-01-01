using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Utils;
using LinqToDB.Async;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtVariantTypesApi(
    MiniLcmRepositoryFactory repoFactory,
    HarmonyChangeWriter harmonyChangeWriter,
    CommitMetadataInterceptor commitMetadataInterceptor)
{
    /// <summary>
    /// A project without a server and without FieldWorks shows the standard types, but only stores them with its first variant or
    /// change to a type: an older app can't sync anymore once it gets them.
    /// With a server they come from FieldWorks, where the team may have deleted some.
    /// </summary>
    private async Task<bool> ShowsStandardTypes(MiniLcmRepository repo)
    {
        return harmonyChangeWriter.ProjectData is { OriginDomain: null, FwProjectId: null }
            && !await repo.HadVariantTypes();
    }

    public async Task StoreStandardTypesOnFirstUse()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (!await ShowsStandardTypes(repo)) return;
        using (commitMetadataInterceptor.Intercept(CommitHelpers.StampAsTemplate))
        {
            await harmonyChangeWriter.AddChanges(CanonicalVariantTypes.All.Select(t => new CreateVariantTypeChange(t.Id, t.Name.Copy())));
        }
    }

    public async IAsyncEnumerable<VariantType> GetVariantTypes()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (await ShowsStandardTypes(repo))
        {
            foreach (var variantType in CanonicalVariantTypes.All) yield return variantType.Copy();
            yield break;
        }
        await foreach (var variantType in repo.VariantTypes.OrderBy(t => t.Id).AsAsyncEnumerable())
        {
            yield return variantType;
        }
    }

    public async Task<VariantType?> GetVariantType(Guid id)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (await ShowsStandardTypes(repo)) return CanonicalVariantTypes.All.SingleOrDefault(t => t.Id == id)?.Copy();
        return await repo.VariantTypes.SingleOrDefaultAsync(t => t.Id == id);
    }

    /// <summary>Returns the existing one when the id is taken, e.g. by a standard type</summary>
    public async Task<VariantType> CreateVariantType(VariantType variantType)
    {
        if (variantType.Id == default) variantType.Id = Guid.NewGuid();
        await StoreStandardTypesOnFirstUse();
        if (await GetVariantType(variantType.Id) is { } existing) return existing;
        await harmonyChangeWriter.AddChange(new CreateVariantTypeChange(variantType.Id, variantType.Name));
        return await GetVariantType(variantType.Id) ?? throw NotFoundException.ForType<VariantType>(variantType.Id);
    }

    public async Task SubmitUpdateVariantType(Guid id, UpdateObjectInput<VariantType> update)
    {
        await StoreStandardTypesOnFirstUse();
        await harmonyChangeWriter.AddChange(new JsonPatchChange<VariantType>(id, update.Patch));
    }

    public async Task<VariantType> UpdateVariantType(Guid id, UpdateObjectInput<VariantType> update)
    {
        await SubmitUpdateVariantType(id, update);
        return await GetVariantType(id) ?? throw NotFoundException.ForType<VariantType>(id);
    }

    public async Task<VariantType> UpdateVariantType(VariantType before, VariantType after, IMiniLcmApi api)
    {
        await VariantTypeSync.Sync(before, after, api);
        return await GetVariantType(after.Id) ?? throw NotFoundException.ForType<VariantType>(after.Id);
    }

    public async Task DeleteVariantType(Guid id)
    {
        await StoreStandardTypesOnFirstUse();
        await harmonyChangeWriter.AddChange(new DeleteChange<VariantType>(id));
    }
}
