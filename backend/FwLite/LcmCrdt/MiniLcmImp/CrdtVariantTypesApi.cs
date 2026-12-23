using LcmCrdt.Changes;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LinqToDB.Async;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtVariantTypesApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter)
{
    public async IAsyncEnumerable<VariantType> GetVariantTypes()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await foreach (var variantType in repo.VariantTypes.AsAsyncEnumerable())
        {
            yield return variantType;
        }
    }

    public async Task<VariantType?> GetVariantType(Guid id)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.VariantTypes.SingleOrDefaultAsync(t => t.Id == id);
    }

    /// <summary>Returns the existing one when the id is taken, e.g. by a type from the project template</summary>
    public async Task<VariantType> CreateVariantType(VariantType variantType)
    {
        if (variantType.Id == default) variantType.Id = Guid.NewGuid();
        if (await GetVariantType(variantType.Id) is { } existing) return existing;
        await harmonyChangeWriter.AddChange(new CreateVariantTypeChange(variantType.Id, variantType.Name));
        return await GetVariantType(variantType.Id) ?? throw NotFoundException.ForType<VariantType>(variantType.Id);
    }

    public async Task SubmitUpdateVariantType(Guid id, UpdateObjectInput<VariantType> update)
    {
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
        await harmonyChangeWriter.AddChange(new DeleteChange<VariantType>(id));
    }
}
