using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtVariantApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter, CrdtVariantTypesApi variantTypesApi)
{
    public async Task<Variant> CreateVariant(Variant variant)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await SubmitCreateVariant(repo, variant);
        // The change drops a link that has lost an end or closes a loop
        return await repo.FindVariant(variant) ?? throw NotFoundException.ForType<Variant>(variant.VariantEntryId);
    }

    /// <summary>
    /// The link can exist already: hidden, while its sense was in the variant itself, it looked new to the sync.
    /// Then it takes the values of <paramref name="variant"/> and keeps the types and comments that only it has.
    /// </summary>
    public async Task SubmitCreateVariant(Variant variant, IMiniLcmApi api)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (await repo.FindVariant(variant) is { } existing)
            await VariantSync.Sync(VariantSync.WithOnlyWhatBothHave(existing, variant), variant, api);
        else
            await SubmitCreateVariant(repo, variant);
    }

    private async Task SubmitCreateVariant(MiniLcmRepository repo, Variant variant)
    {
        if (await repo.FindVariant(variant) is not null) return;
        await variantTypesApi.StoreStandardTypesOnFirstUse();
        // Never the caller's id: it can belong to a link that was deleted, and FwData has none
        await harmonyChangeWriter.AddChange(new AddVariantChange(variant with { Id = Guid.NewGuid() }));
    }

    public async Task<Variant> UpdateVariant(Variant before, Variant after, IMiniLcmApi api)
    {
        return await harmonyChangeWriter.SaveTogether(async () =>
        {
            await VariantSync.Sync(before, after, api);
            await using var repo = await repoFactory.CreateRepoAsync();
            // throws when the variant is deleted by now, and then nothing may be saved
            return await repo.FindVariant(after) ?? throw NotFoundException.ForType<Variant>(after.VariantEntryId);
        });
    }

    public Task SubmitUpdateVariant(Variant variant, UpdateObjectInput<Variant> update)
    {
        return ChangeExisting(variant, existing => new JsonPatchChange<Variant>(existing.Id, update.Patch));
    }

    public Task DeleteVariant(Variant variant)
    {
        return ChangeExisting(variant, existing => new DeleteChange<Variant>(existing.Id));
    }

    public Task AddVariantType(Variant variant, Guid variantTypeId)
    {
        return ChangeExisting(variant, existing => new AddVariantTypeChange(existing.Id, variantTypeId));
    }

    public Task RemoveVariantType(Variant variant, Guid variantTypeId)
    {
        return ChangeExisting(variant, existing => new RemoveVariantTypeChange(existing.Id, variantTypeId));
    }

    /// <summary>A link that someone else deleted stays deleted</summary>
    private async Task ChangeExisting(Variant variant, Func<Variant, IChange> change)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (await repo.FindVariant(variant) is not { } existing) return;
        await harmonyChangeWriter.AddChange(change(existing));
    }
}
