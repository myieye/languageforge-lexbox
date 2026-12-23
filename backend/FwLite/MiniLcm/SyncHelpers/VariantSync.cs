using MiniLcm.Models;
using SystemTextJsonPatch;

namespace MiniLcm.SyncHelpers;

public static class VariantSync
{
    /// <summary>Both must have the same <see cref="Variant.Key"/>: a link to another entry is a new link</summary>
    public static async Task<int> Sync(Variant before, Variant after, IMiniLcmApi api)
    {
        var changes = 0;
        if (VariantDiffToUpdate(before, after) is { } update)
        {
            await api.SubmitUpdateVariant(after, update);
            changes++;
        }
        return changes + await DiffCollection.DiffOrderable(before.Types, after.Types, new VariantTypesDiffApi(api, after));
    }

    public static UpdateObjectInput<Variant>? VariantDiffToUpdate(Variant before, Variant after)
    {
        JsonPatchDocument<Variant> patchDocument = new();
        patchDocument.Operations.AddRange(BoolDiff.GetBoolDiff<Variant>(nameof(Variant.HideMinorEntry), before.HideMinorEntry, after.HideMinorEntry));
        patchDocument.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<Variant>(nameof(Variant.Comment), before.Comment, after.Comment));
        return patchDocument.Operations.Count == 0 ? null : new UpdateObjectInput<Variant>(patchDocument);
    }

    private class VariantTypesDiffApi(IMiniLcmApi api, Variant variant) : IOrderableCollectionDiffApi<VariantTypeRef, Guid>
    {
        public Guid GetId(VariantTypeRef type) => type.Id;

        public async Task<int> Add(VariantTypeRef type, BetweenPosition<VariantTypeRef> between)
        {
            await api.AddVariantType(variant, type.Id, new BetweenPosition(between.Previous?.Id, between.Next?.Id));
            return 1;
        }

        public async Task<int> Move(VariantTypeRef type, BetweenPosition<VariantTypeRef> between)
        {
            await api.MoveVariantType(variant, type.Id, new BetweenPosition(between.Previous?.Id, between.Next?.Id));
            return 1;
        }

        public async Task<int> Remove(VariantTypeRef type)
        {
            await api.RemoveVariantType(variant, type.Id);
            return 1;
        }

        public Task<int> Replace(VariantTypeRef before, VariantTypeRef after) => Task.FromResult(0);
    }
}
