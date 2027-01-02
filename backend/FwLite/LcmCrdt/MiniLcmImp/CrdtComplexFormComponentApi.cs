using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtComplexFormComponentApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter, DataModel dataModel)
{
    public async Task SubmitCreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? between = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var existing = await repo.FindComplexFormComponent(complexFormComponent);
        // The sync adds a new link from both of its ends. If one of them is deleted here, so is the link that the first of them added.
        if (existing is null && !await repo.BothEndsExist(complexFormComponent)) existing = await FindEvenIfDeleted(repo, complexFormComponent);
        if (existing is null)
        {
            await repo.EnsureComponentSenseIsKnown(complexFormComponent);
            complexFormComponent = await WithEntryOfSense(repo, complexFormComponent);
            var betweenIds = between is null ? null : await GetIds(repo, between);
            // Always generate a new entity ID — the caller's ID is never used.
            // This aligns with FwData (which ignores the ID entirely) and prevents
            // Harmony duplicate-ID pitfalls during sync.
            complexFormComponent.Id = Guid.NewGuid();
            complexFormComponent.Order = await PickOrder(repo, complexFormComponent.ComplexFormEntryId, betweenIds);
            await harmonyChangeWriter.AddChange(new AddEntryComponentChange(complexFormComponent));
            return;
        }

        // The orderable diff sends (null, null) for singletons; skip the move so
        // revisits in one sync don't bump Order via PickOrder.
        if (between is { Previous: not null } or { Next: not null })
        {
            await MoveComplexFormComponent(existing, between);
        }
    }

    public async Task<ComplexFormComponent> CreateComplexFormComponent(ComplexFormComponent complexFormComponent, BetweenPosition<ComplexFormComponent>? between = null)
    {
        await SubmitCreateComplexFormComponent(complexFormComponent, between);
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.FindComplexFormComponent(complexFormComponent) ?? throw NotFoundException.ForType<ComplexFormComponent>(complexFormComponent.ComplexFormEntryId);
    }

    /// <summary>A copy if the entry is another one: a sync still compares the caller's object with FieldWorks</summary>
    private static async Task<ComplexFormComponent> WithEntryOfSense(MiniLcmRepository repo, ComplexFormComponent component)
    {
        if (component.ComponentSenseId is not { } senseId
            || await repo.GetSenseEntryId(senseId) is not { } entryId
            || entryId == component.ComponentEntryId) return component;
        return component with { ComponentEntryId = entryId };
    }

    public async Task MoveComplexFormComponent(ComplexFormComponent component, BetweenPosition<ComplexFormComponent> between)
    {
        await MoveComplexFormComponent(component, between, tolerateMissing: false);
    }

    public async Task SubmitMoveComplexFormComponent(ComplexFormComponent component, BetweenPosition<ComplexFormComponent> between)
    {
        await MoveComplexFormComponent(component, between, tolerateMissing: true);
    }

    private async Task MoveComplexFormComponent(ComplexFormComponent component, BetweenPosition<ComplexFormComponent> between, bool tolerateMissing)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        // FwData components carry no stable Id, so the move target is resolved by its references rather than MaybeId.
        // One that is deleted along with its entry still gets its new place, for when the entry is restored.
        var id = component.MaybeId ?? (tolerateMissing ? await FindEvenIfDeleted(repo, component) : await repo.FindComplexFormComponent(component))?.Id;
        if (id is null)
        {
            if (tolerateMissing) return; // we can't submit the change, because we don't have an ID to refer to
            throw NotFoundException.ForType<ComplexFormComponent>("missing ID");
        }
        var betweenIds = await GetIds(repo, between);
        var order = await PickOrder(repo, component.ComplexFormEntryId, betweenIds, id.Value);
        await harmonyChangeWriter.AddChange(new Changes.SetOrderChange<ComplexFormComponent>(id.Value, order));
    }

    /// <summary>A neighbour that was removed gets an id that no link has. Without one, the link would go to that end of the list.</summary>
    private Task<BetweenPosition> GetIds(MiniLcmRepository repo, BetweenPosition<ComplexFormComponent> between) =>
        between.MapAsync(async c => (await FindEvenIfDeleted(repo, c))?.Id ?? Guid.Empty);

    private async Task<double> PickOrder(MiniLcmRepository repo, Guid complexFormEntryId, BetweenPosition? between, Guid? movedId = null)
    {
        return await OrderPicker.PickOrder(repo.ComplexFormComponents.Where(c => c.ComplexFormEntryId == complexFormEntryId),
            dataModel.GetLatest<ComplexFormComponent>, between, movedId);
    }

    /// <summary>The link that is there, or else the one that was deleted along with its entry, but wasn't itself removed</summary>
    private async Task<ComplexFormComponent?> FindEvenIfDeleted(MiniLcmRepository repo, ComplexFormComponent component)
    {
        if (await repo.FindComplexFormComponent(component) is { } existing) return existing;
        ComplexFormComponent? lastDeleted = null;
        foreach (var id in await repo.GetPastComponentIds(component.ComplexFormEntryId))
        {
            if (await dataModel.GetLatest<ComplexFormComponent>(id) is not { DeletedAt: not null } link) continue;
            if (link.ComplexFormEntryId != component.ComplexFormEntryId || link.ComponentEntryId != component.ComponentEntryId
                || link.ComponentSenseId != component.ComponentSenseId) continue;
            if (lastDeleted?.DeletedAt >= link.DeletedAt || await repo.WasRemoved(link)) continue;
            lastDeleted = link;
        }
        return lastDeleted;
    }

    public async Task DeleteComplexFormComponent(ComplexFormComponent complexFormComponent)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var existing = await repo.FindComplexFormComponent(complexFormComponent);
        if (existing is null) return;
        await harmonyChangeWriter.AddChange(new DeleteChange<ComplexFormComponent>(existing.Id));
    }
}
