using MiniLcm.Models;

namespace MiniLcm.Wrappers;

public class MiniLcmApiVariantDefaultsWrapperFactory : IMiniLcmWrapperFactory
{
    public IMiniLcmApi Create(IMiniLcmApi api, IProjectIdentifier project)
    {
        return new MiniLcmApiVariantDefaultsWrapper(api);
    }
}

/// <summary>
/// A variant that a person leaves without a type becomes an "Unspecified Variant", as in FLEx
/// (LexEntry.MakeVariantOf and LexEntryChangeHandler.Fixup).
/// The sync must not use this: it copies what the other side has, so that old variants stay as they are.
/// </summary>
public partial class MiniLcmApiVariantDefaultsWrapper(IMiniLcmApi api) : IMiniLcmApi
{
    public static readonly Guid UnspecifiedVariantTypeId = new("3942addb-99fd-43e9-ab7d-99025ceb0d4e");

    [BeaKona.AutoInterface(IncludeBaseInterfaces = true, MemberMatch = BeaKona.MemberMatchTypes.Any)]
    private readonly IMiniLcmApi _api = api;

    public async Task<Entry> CreateEntry(Entry entry, CreateEntryOptions? options = null)
    {
        // Without AutoAddMainPublication the entry is wanted as it is given: restoring one must give back exactly what was deleted
        if (options is { AutoAddMainPublication: false } or { IncludeComplexFormsAndComponents: false }
            || entry.VariantOf.Concat(entry.Variants).All(v => v.Types.Count > 0)) return await _api.CreateEntry(entry, options);
        entry = entry.Copy();
        entry.VariantOf = await WithTypes(entry.VariantOf);
        entry.Variants = await WithTypes(entry.Variants);
        return await _api.CreateEntry(entry, options);
    }

    public async Task<Variant> CreateVariant(Variant variant) => await _api.CreateVariant(await WithType(variant));

    /// <summary>The editor's UpdateEntry(before, after) adds links through this</summary>
    public async Task SubmitCreateVariant(Variant variant)
    {
        var alreadyLinked = await Types(variant) is not null;
        await _api.SubmitCreateVariant(alreadyLinked ? variant : await WithType(variant));
    }

    /// <summary>
    /// "Unspecified" stands for having no type, so the first real one replaces it.
    /// FLEx only does that if the old type is taken off first, because it waits until the user leaves the word.
    /// </summary>
    public async Task AddVariantType(Variant variant, Guid variantTypeId)
    {
        var wasUnspecified = await Types(variant) is [var only] && only.Id == UnspecifiedVariantTypeId;
        await _api.AddVariantType(variant, variantTypeId);
        if (wasUnspecified && await Types(variant) is { Count: > 1 })
            await _api.RemoveVariantType(variant, UnspecifiedVariantTypeId);
    }

    public async Task RemoveVariantType(Variant variant, Guid variantTypeId)
    {
        if (await Types(variant) is [var last] && last.Id == variantTypeId && await UnspecifiedExists())
        {
            if (variantTypeId == UnspecifiedVariantTypeId) return;
            await _api.AddVariantType(variant, UnspecifiedVariantTypeId);
        }
        await _api.RemoveVariantType(variant, variantTypeId);
    }

    private async Task<List<VariantTypeRef>?> Types(Variant variant) =>
        (await _api.GetEntry(variant.VariantEntryId))?.VariantOf.FirstOrDefault(v => v.Ends() == variant.Ends())?.Types;

    private async Task<List<Variant>> WithTypes(IEnumerable<Variant> variants)
    {
        var result = new List<Variant>();
        foreach (var variant in variants) result.Add(await WithType(variant));
        return result;
    }

    private async Task<Variant> WithType(Variant variant) => variant.Types.Count == 0 && await UnspecifiedExists()
        ? variant with { Types = [new VariantTypeRef { Id = UnspecifiedVariantTypeId }] }
        : variant;

    private async Task<bool> UnspecifiedExists() => await _api.GetVariantType(UnspecifiedVariantTypeId) is not null;
}
