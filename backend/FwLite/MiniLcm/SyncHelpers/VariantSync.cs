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

    /// <summary>The ends of the link, without the entry of the sense: it differs while a move isn't synced</summary>
    public static (Guid VariantEntryId, Guid TargetId) Target(Variant link) => (link.VariantEntryId, link.MainSenseId ?? link.MainEntryId);

    /// <summary>
    /// Stands in for the last synced link when that isn't known. As the before of a sync from <paramref name="source"/>,
    /// it takes nothing off <paramref name="target"/> that only the target has.
    /// </summary>
    public static Variant WithOnlyWhatBothHave(Variant target, Variant source) => target with
    {
        Types = [.. target.Types.Where(t => source.Types.Any(s => s.Id == t.Id))],
        Comment = new(target.Comment.Where(c => source.Comment.ContainsKey(c.Key)).ToDictionary()),
    };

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
