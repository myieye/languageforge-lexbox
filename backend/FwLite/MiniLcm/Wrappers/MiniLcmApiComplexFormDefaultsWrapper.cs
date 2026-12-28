using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Wrappers;

public class MiniLcmApiComplexFormDefaultsWrapperFactory : IMiniLcmWrapperFactory
{
    public IMiniLcmApi Create(IMiniLcmApi api, IProjectIdentifier project)
    {
        return new MiniLcmApiComplexFormDefaultsWrapper(api);
    }
}

/// <summary>
/// A person's first component does to the word what FLEx does (GhostLexRefSlice, EntryConversion): it becomes an
/// "Unspecified Complex Form" if it has no type yet, and a root becomes a stem.
/// The sync must not use this: it copies what the other side has, so that old complex forms stay as they are.
/// </summary>
public partial class MiniLcmApiComplexFormDefaultsWrapper(IMiniLcmApi api) : IMiniLcmApi
{
    public static readonly Guid UnspecifiedComplexFormTypeId = new("fec038ed-6a8c-4fa5-bc96-a4f515a98c50");

    [BeaKona.AutoInterface(IncludeBaseInterfaces = true, MemberMatch = BeaKona.MemberMatchTypes.Any)]
    private readonly IMiniLcmApi _api = api;

    public async Task<Entry> CreateEntry(Entry entry, CreateEntryOptions? options = null)
    {
        // Without AutoAddMainPublication the entry is wanted as it is given: restoring one must give back exactly what was deleted
        if (options is { AutoAddMainPublication: false } or { IncludeComplexFormsAndComponents: false }) return await _api.CreateEntry(entry, options);
        if (entry.Components.Count > 0)
        {
            entry = entry.Copy();
            if (entry.ComplexFormTypes.Count == 0 && await _api.GetComplexFormType(UnspecifiedComplexFormTypeId) is { } unspecified)
                entry.ComplexFormTypes = [unspecified];
            entry.MorphType = WithoutRoot(entry.MorphType);
        }

        var newComplexForms = await WithoutComponents(entry.ComplexForms.Select(c => c.ComplexFormEntryId));
        var created = await _api.CreateEntry(entry, options);
        foreach (var complexFormId in newComplexForms) await ApplyDefaults(complexFormId);
        return newComplexForms.Count == 0 ? created : await _api.GetEntry(created.Id) ?? created;
    }

    public async Task<ComplexFormComponent> CreateComplexFormComponent(ComplexFormComponent complexFormComponent,
        BetweenPosition<ComplexFormComponent>? position = null)
    {
        var newComplexForms = await WithoutComponents([complexFormComponent.ComplexFormEntryId]);
        var created = await _api.CreateComplexFormComponent(complexFormComponent, position);
        foreach (var complexFormId in newComplexForms) await ApplyDefaults(complexFormId);
        return created;
    }

    /// <summary>The editor's UpdateEntry(before, after) adds components through this</summary>
    public async Task SubmitCreateComplexFormComponent(ComplexFormComponent complexFormComponent,
        BetweenPosition<ComplexFormComponent>? position = null)
    {
        var newComplexForms = await WithoutComponents([complexFormComponent.ComplexFormEntryId]);
        await _api.SubmitCreateComplexFormComponent(complexFormComponent, position);
        foreach (var complexFormId in newComplexForms) await ApplyDefaults(complexFormId);
    }

    private async Task<List<Guid>> WithoutComponents(IEnumerable<Guid> entryIds)
    {
        var result = new List<Guid>();
        foreach (var id in entryIds.Distinct())
        {
            if (await _api.GetEntry(id) is { Components.Count: 0 }) result.Add(id);
        }
        return result;
    }

    private async Task ApplyDefaults(Guid complexFormId)
    {
        // a submitted component can be dropped, e.g. if it would make a loop
        if (await _api.GetEntry(complexFormId) is not { Components.Count: > 0 } complexForm) return;
        if (complexForm.ComplexFormTypes.Count == 0 && await _api.GetComplexFormType(UnspecifiedComplexFormTypeId) is not null)
            await _api.AddComplexFormType(complexFormId, UnspecifiedComplexFormTypeId);
        var morphType = WithoutRoot(complexForm.MorphType);
        if (morphType != complexForm.MorphType)
            await _api.UpdateEntry(complexFormId, new UpdateObjectInput<Entry>().Set(e => e.MorphType, morphType));
    }

    private static MorphTypeKind WithoutRoot(MorphTypeKind morphType) => morphType switch
    {
        MorphTypeKind.Root => MorphTypeKind.Stem,
        MorphTypeKind.BoundRoot => MorphTypeKind.BoundStem,
        _ => morphType,
    };
}
