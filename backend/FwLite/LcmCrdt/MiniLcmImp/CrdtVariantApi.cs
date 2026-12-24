using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtVariantApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter)
{
    public async Task<Variant> CreateVariant(Variant variant)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        variant = await WithEntryOfSense(repo, variant);
        await SubmitCreateVariant(repo, variant);
        // The change drops a link that has lost an end or closes a loop
        return await repo.FindVariant(variant) ?? throw NotFoundException.ForType<Variant>(variant.VariantEntryId);
    }

    public async Task SubmitCreateVariant(Variant variant)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        await SubmitCreateVariant(repo, await WithEntryOfSense(repo, variant));
    }

    private async Task SubmitCreateVariant(MiniLcmRepository repo, Variant variant)
    {
        if (await repo.FindVariant(variant) is not null) return;
        // Never the caller's id: it can belong to a link that was deleted, and FwData has none
        await harmonyChangeWriter.AddChange(new AddVariantChange(variant with { Id = Guid.NewGuid() }));
    }

    /// <summary>As the change will do it, so the link can be found again</summary>
    private static async Task<Variant> WithEntryOfSense(MiniLcmRepository repo, Variant variant)
    {
        return variant.MainSenseId is { } senseId && await repo.GetSenseEntryId(senseId) is { } entryId
            ? variant with { MainEntryId = entryId }
            : variant;
    }

    public async Task<Variant> UpdateVariant(Variant before, Variant after, IMiniLcmApi api)
    {
        await VariantSync.Sync(before, after, api);
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.FindVariant(after) ?? throw NotFoundException.ForType<Variant>(after.VariantEntryId);
    }

    public Task SubmitUpdateVariant(Variant variant, UpdateObjectInput<Variant> update)
    {
        return ChangeExisting(variant, existing => new JsonPatchChange<Variant>(existing.Id, update.Patch));
    }

    public Task DeleteVariant(Variant variant)
    {
        return ChangeExisting(variant, existing => new DeleteChange<Variant>(existing.Id));
    }

    public Task AddVariantType(Variant variant, Guid variantTypeId, BetweenPosition? position = null)
    {
        return ChangeExisting(variant, existing => new AddVariantTypeChange(existing.Id, variantTypeId, position));
    }

    public Task RemoveVariantType(Variant variant, Guid variantTypeId)
    {
        return ChangeExisting(variant, existing => new RemoveVariantTypeChange(existing.Id, variantTypeId));
    }

    public Task MoveVariantType(Variant variant, Guid variantTypeId, BetweenPosition position)
    {
        return ChangeExisting(variant, existing =>
            new ReorderVariantTypeChange(existing.Id, variantTypeId, OrderPicker.PickOrder(existing.Types, position)));
    }

    /// <summary>A link that someone else deleted stays deleted. FieldWorks can still have the sense in the entry it was in before</summary>
    private async Task ChangeExisting(Variant variant, Func<Variant, IChange> change)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var existing = await repo.FindVariant(variant) ?? await repo.FindVariant(await WithEntryOfSense(repo, variant));
        if (existing is null) return;
        await harmonyChangeWriter.AddChange(change(existing));
    }
}
