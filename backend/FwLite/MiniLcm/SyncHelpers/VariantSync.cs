using MiniLcm.Models;
using SystemTextJsonPatch;

namespace MiniLcm.SyncHelpers;

public static class VariantSync
{
    /// <summary>Both must have the same <see cref="Variant.Ends"/>: a link to another entry is a new link</summary>
    public static async Task<int> Sync(Variant before, Variant after, IMiniLcmApi api)
    {
        var changes = 0;
        if (VariantDiffToUpdate(before, after) is { } update)
        {
            await api.SubmitUpdateVariant(after, update);
            changes++;
        }
        return changes + await DiffCollection.Diff(before.Types, after.Types, new VariantTypesDiffApi(api, after));
    }

    /// <summary>
    /// Stands in for the last synced link when that isn't known. As the before of a sync from <paramref name="source"/>,
    /// it takes nothing off <paramref name="target"/> that only the target has, except "unspecified" beside a real type.
    /// </summary>
    public static Variant WithOnlyWhatBothHave(Variant target, Variant source)
    {
        var joined = VariantTypeRef.Join(target.Types, source.Types).Select(t => t.Id).ToHashSet();
        return target with
        {
            Types = [.. target.Types.UnionBy(source.Types, t => t.Id).Where(t => !joined.Contains(t.Id) || (IsIn(target, t) && IsIn(source, t)))],
            Comment = new(target.Comment.Where(c => source.Comment.ContainsKey(c.Key)).ToDictionary()),
        };

        static bool IsIn(Variant variant, VariantTypeRef type) => variant.Types.Any(t => t.Id == type.Id);
    }

    public static UpdateObjectInput<Variant>? VariantDiffToUpdate(Variant before, Variant after)
    {
        JsonPatchDocument<Variant> patchDocument = new();
        patchDocument.Operations.AddRange(BoolDiff.GetBoolDiff<Variant>(nameof(Variant.HideMinorEntry), before.HideMinorEntry, after.HideMinorEntry));
        patchDocument.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<Variant>(nameof(Variant.Comment), before.Comment, after.Comment));
        return patchDocument.Operations.Count == 0 ? null : new UpdateObjectInput<Variant>(patchDocument);
    }

    private class VariantTypesDiffApi(IMiniLcmApi api, Variant variant) : CollectionDiffApi<VariantTypeRef, Guid>
    {
        public override Guid GetId(VariantTypeRef type) => type.Id;

        public override async Task<int> Add(VariantTypeRef type)
        {
            await api.AddVariantType(variant, type.Id);
            return 1;
        }

        public override async Task<int> Remove(VariantTypeRef type)
        {
            await api.RemoveVariantType(variant, type.Id);
            return 1;
        }

        public override Task<int> Replace(VariantTypeRef before, VariantTypeRef after) => Task.FromResult(0);
    }
}
