using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Data;
using LcmCrdt.Harmony;
using LcmCrdt.Objects;
using LinqToDB.Async;
using LinqToDB.EntityFrameworkCore;
using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt.MiniLcmImp;

public class CrdtSenseApi(MiniLcmRepositoryFactory repoFactory, HarmonyChangeWriter harmonyChangeWriter)
{
    public async Task<Sense?> GetSense(Guid senseId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.GetSense(senseId);
    }

    public async Task<Sense?> GetSense(Guid entryId, Guid senseId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var sense = await repo.GetSense(senseId);
        if (sense is null) return null;
        VerifySenseBelongsToEntry(entryId, sense);
        return sense;
    }

    internal static void VerifySenseBelongsToEntry(Guid entryId, Sense sense)
    {
        if (sense.EntryId != entryId) throw ParentMismatchException.ForType<Sense>(sense.Id, entryId, sense.EntryId);
    }

    public async Task SubmitCreateSense(Guid entryId, Sense sense, BetweenPosition? between = null)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        sense.Order = await OrderPicker.PickOrder(repo.Senses.Where(s => s.EntryId == entryId), between);
        await harmonyChangeWriter.AddChanges(await CreateSenseChanges(entryId, sense, repo.SemanticDomains, await repo.GetCustomFieldIds()).ToArrayAsync());
    }

    public async Task<Sense> CreateSense(Guid entryId, Sense sense, BetweenPosition? between = null)
    {
        if (sense.PartOfSpeechId.HasValue && !await PartOfSpeechExists(sense.PartOfSpeechId.Value))
            throw new InvalidOperationException($"Part of speech must exist when creating a sense (could not find GUID {sense.PartOfSpeechId.Value})");

        await SubmitCreateSense(entryId, sense, between);
        return await GetSense(entryId, sense.Id) ?? throw NotFoundException.ForType<Sense>(sense.Id);
    }

    private async Task<bool> PartOfSpeechExists(Guid partOfSpeechId)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return await repo.PartsOfSpeech.AnyAsync(pos => pos.Id == partOfSpeechId);
    }

    internal static async IAsyncEnumerable<IChange> CreateSenseChanges(Guid entryId,
        Sense sense,
        IQueryable<SemanticDomain> semanticDomains,
        IReadOnlySet<Guid> customFieldIds)
    {
        sense.SemanticDomains = await semanticDomains
            .Where(sd => sense.SemanticDomains.Select(s => s.Id).Contains(sd.Id))
            .ToListAsync();

        foreach (var change in NewSenseChanges(entryId, sense, customFieldIds))
        {
            yield return change;
        }
    }

    internal static IEnumerable<IChange> NewSenseChanges(Guid entryId, Sense sense, IReadOnlySet<Guid> customFieldIds)
    {
        var pictureOrder = 1;
        foreach (var picture in sense.Pictures)
        {
            picture.Order = pictureOrder++;
        }
        yield return new CreateSenseChange(sense, entryId);
        foreach (var change in CrdtCustomFieldApi.NewObjectChanges(sense.Id, sense, customFieldIds)) yield return change;
        var exampleOrder = 1;
        foreach (var exampleSentence in sense.ExampleSentences)
        {
            exampleSentence.Order = exampleOrder++;
            yield return new CreateExampleSentenceChange(exampleSentence, sense.Id);
            foreach (var change in CrdtCustomFieldApi.NewObjectChanges(exampleSentence.Id, exampleSentence, customFieldIds)) yield return change;
        }
    }

    public async Task SubmitUpdateSense(Guid entryId, Guid senseId, UpdateObjectInput<Sense> update)
    {
        await harmonyChangeWriter.AddChanges(update.Patch.ToChanges(senseId));
    }

    public async Task<Sense> UpdateSense(Guid entryId,
        Guid senseId,
        UpdateObjectInput<Sense> update)
    {
        await SubmitUpdateSense(entryId, senseId, update);
        return await GetSense(entryId, senseId) ?? throw NotFoundException.ForType<Sense>(senseId);
    }

    public async Task<Sense> UpdateSense(Guid entryId, Sense before, Sense after, IMiniLcmApi api)
    {
        await SenseSync.Sync(entryId, before, after, api,
            SyncContext.For(before, after, deferDeletes: false));
        return await GetSense(entryId, after.Id) ?? throw NotFoundException.ForType<Sense>(after.Id);
    }

    public async Task MoveSense(Guid entryId, Guid senseId, BetweenPosition between, MoveKind kind = MoveKind.Reorder)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var sense = await repo.GetSense(senseId) ?? throw NotFoundException.ForType<Sense>(senseId);
        if (kind == MoveKind.Reorder)
        {
            // SetOrder doesn't re-parent, so an order picked against another entry's senses would be silently wrong
            VerifySenseBelongsToEntry(entryId, sense);
            await harmonyChangeWriter.AddChange(new Changes.SetOrderChange<Sense>(senseId, await PickSenseOrder(repo, entryId, between)));
            return;
        }
        if (!await repo.Entries.AnyAsyncEF(e => e.Id == entryId)) throw NotFoundException.ForType<Entry>(entryId);
        await MoveSenseWithItsLinks(repo, senseId, entryId, between);
    }

    public async Task SubmitMoveSense(Guid entryId, Guid senseId, BetweenPosition position, MoveKind kind = MoveKind.Reorder)
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        if (kind == MoveKind.Reorder)
        {
            // the sense is gone or was reparented on this side: the reorder is moot, skip it
            var sense = await repo.GetSense(senseId);
            if (sense is null || sense.EntryId != entryId) return;
            await harmonyChangeWriter.AddChange(new Changes.SetOrderChange<Sense>(senseId, await PickSenseOrder(repo, entryId, position)));
            return;
        }
        // no target check: a deleted target entry is fine, the move change then deletes the sense (delete wins)
        await MoveSenseWithItsLinks(repo, senseId, entryId, position);
    }

    /// <summary>
    /// A link holds the entry of its sense, and a change can't edit other objects. So each link to the sense gets its own change,
    /// in the same commit: otherwise it keeps the old entry, and goes when that entry is deleted.
    /// </summary>
    private async Task MoveSenseWithItsLinks(MiniLcmRepository repo, Guid senseId, Guid entryId, BetweenPosition between)
    {
        List<IChange> changes = [new MoveSenseToEntryChange(senseId, entryId, await PickSenseOrder(repo, entryId, between))];
        await foreach (var id in repo.Variants.Where(v => v.MainSenseId == senseId).Select(v => v.Id).AsAsyncEnumerable())
            changes.Add(new MoveVariantWithSenseChange(id));
        await foreach (var id in repo.ComplexFormComponents.Where(c => c.ComponentSenseId == senseId).Select(c => c.Id).AsAsyncEnumerable())
            changes.Add(new MoveComponentWithSenseChange(id));
        await harmonyChangeWriter.AddChanges(changes);
    }

    /// <summary>
    /// A link that was added on one device while its sense moved on another keeps the sense's old entry.
    /// The conditions match those of the changes, so nothing is left to do the next time.
    /// </summary>
    /// <returns>how many links didn't have the entry of their sense</returns>
    public async Task<int> MoveLinksToTheirSensesEntry()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        var variantIds = await AsyncExtensions.ToArrayAsync(
            from v in repo.Variants
            from s in repo.Senses.Where(s => s.Id == v.MainSenseId)
            where s.EntryId != v.MainEntryId && s.EntryId != v.VariantEntryId
            select v.Id);
        var componentIds = await AsyncExtensions.ToArrayAsync(
            from c in repo.ComplexFormComponents
            from s in repo.Senses.Where(s => s.Id == c.ComponentSenseId)
            where s.EntryId != c.ComponentEntryId && s.EntryId != c.ComplexFormEntryId
            select c.Id);
        if (variantIds.Length + componentIds.Length == 0) return 0;
        await harmonyChangeWriter.AddChanges([
            .. variantIds.Order().Select(id => new MoveVariantWithSenseChange(id)),
            .. componentIds.Order().Select(id => new MoveComponentWithSenseChange(id)),
        ]);
        return variantIds.Length + componentIds.Length;
    }

    public async Task<Dictionary<Guid, Guid>> GetSenseEntryIds()
    {
        await using var repo = await repoFactory.CreateRepoAsync();
        return (await AsyncExtensions.ToArrayAsync(repo.Senses.Select(s => new { s.Id, s.EntryId }))).ToDictionary(s => s.Id, s => s.EntryId);
    }

    private static async Task<double> PickSenseOrder(MiniLcmRepository repo, Guid entryId, BetweenPosition between)
    {
        return await OrderPicker.PickOrder(repo.Senses.Where(s => s.EntryId == entryId), between);
    }

    public async Task DeleteSense(Guid entryId, Guid senseId)
    {
        await harmonyChangeWriter.AddChange(new DeleteChange<Sense>(senseId));
    }
}
