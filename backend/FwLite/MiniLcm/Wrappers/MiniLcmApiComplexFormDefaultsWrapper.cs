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
/// When a user gives an entry its first component, FLEx makes it an "Unspecified Complex Form" and
/// turns a root into a stem (LibLCM's <c>LexEntry.AddComponent</c>, plus FLEx forbidding complex roots).
/// This applies the same defaults to user edits on both CRDT and FwData. Sync must not apply them:
/// it mirrors whatever the other side holds.
/// </summary>
public partial class MiniLcmApiComplexFormDefaultsWrapper(IMiniLcmApi api) : IMiniLcmApi
{
    public static readonly Guid UnspecifiedComplexFormTypeId = new("fec038ed-6a8c-4fa5-bc96-a4f515a98c50");

    [BeaKona.AutoInterface(IncludeBaseInterfaces = true, MemberMatch = BeaKona.MemberMatchTypes.Any)]
    private readonly IMiniLcmApi _api = api;

    public async Task<Entry> CreateEntry(Entry entry, CreateEntryOptions? options = null)
    {
        if (options?.IncludeComplexFormsAndComponents == false) return await _api.CreateEntry(entry, options);
        if (entry.Components.Count > 0 && entry.ComplexFormTypes.Count == 0)
        {
            entry = entry.Copy();
            if (await _api.GetComplexFormType(UnspecifiedComplexFormTypeId) is { } unspecified)
                entry.ComplexFormTypes = [unspecified];
            entry.MorphType = StemFor(entry.MorphType) ?? entry.MorphType;
        }

        var newComplexForms = await BareEntries(entry.ComplexForms.Select(c => c.ComplexFormEntryId));
        var created = await _api.CreateEntry(entry, options);
        foreach (var complexForm in newComplexForms) await ApplyDefaults(complexForm);
        return newComplexForms.Count == 0 ? created : await _api.GetEntry(created.Id) ?? created;
    }

    public async Task<ComplexFormComponent> CreateComplexFormComponent(ComplexFormComponent complexFormComponent,
        BetweenPosition<ComplexFormComponent>? position = null)
    {
        var newComplexForm = await BareEntries([complexFormComponent.ComplexFormEntryId]);
        var created = await _api.CreateComplexFormComponent(complexFormComponent, position);
        foreach (var complexForm in newComplexForm) await ApplyDefaults(complexForm);
        return created;
    }

    // The editor adds components through UpdateEntry, whose diff calls this
    public async Task SubmitCreateComplexFormComponent(ComplexFormComponent complexFormComponent,
        BetweenPosition<ComplexFormComponent>? position = null)
    {
        var newComplexForm = await BareEntries([complexFormComponent.ComplexFormEntryId]);
        await _api.SubmitCreateComplexFormComponent(complexFormComponent, position);
        foreach (var complexForm in newComplexForm) await ApplyDefaults(complexForm);
    }

    private async Task<List<Entry>> BareEntries(IEnumerable<Guid> entryIds)
    {
        var bare = new List<Entry>();
        foreach (var id in entryIds.Distinct())
        {
            if (await _api.GetEntry(id) is { Components.Count: 0, ComplexFormTypes.Count: 0 } entry) bare.Add(entry);
        }
        return bare;
    }

    private async Task ApplyDefaults(Entry bareEntry)
    {
        // CRDT can drop a submitted component, e.g. one that would make a cycle
        if (await _api.GetEntry(bareEntry.Id) is not { Components.Count: > 0 } complexForm) return;
        if (await _api.GetComplexFormType(UnspecifiedComplexFormTypeId) is not null)
            await _api.AddComplexFormType(complexForm.Id, UnspecifiedComplexFormTypeId);
        if (StemFor(complexForm.MorphType) is { } stem)
            await _api.UpdateEntry(complexForm.Id, new UpdateObjectInput<Entry>().Set(e => e.MorphType, stem));
    }

    private static MorphTypeKind? StemFor(MorphTypeKind morphType) => morphType switch
    {
        MorphTypeKind.Root => MorphTypeKind.Stem,
        MorphTypeKind.BoundRoot => MorphTypeKind.BoundStem,
        _ => null,
    };
}
