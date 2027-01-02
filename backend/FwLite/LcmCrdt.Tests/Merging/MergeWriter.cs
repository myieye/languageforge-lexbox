using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Merging;
using LcmCrdt.MiniLcmImp;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Merging;

/// <summary>What an app writes, in one commit, when someone merges two words or undoes that</summary>
internal static class MergeWriter
{
    /// <param name="chosen">the texts for the result</param>
    public static IChange[] Merge(Words words, Guid source, Guid target, IReadOnlyDictionary<Guid, Guid>? combine = null, params IChange[] chosen)
    {
        var senses = words.Senses.OrderBy(s => s.EntryId == source).ThenBy(s => s.Order).ThenBy(s => s.Id).Select(s => s.Id).ToArray();
        Guid[] included = [.. new[] { source, target }.Concat(combine?.Keys ?? []).Concat(combine?.Values ?? []).Concat(chosen.Select(c => c.EntityId)).Distinct().SelectMany(words.MergedHere)];
        return [EntryMerge.MergeEntries(source, target, combine?.OrderBy(c => Array.IndexOf(senses, c.Key)), included, chosen)];
    }

    public static MergeChange<Sense> Combine(Words words, Guid sense, Guid into, params IChange[] chosen) =>
        new(sense, into, included: [.. words.MergedHere(sense), .. words.MergedHere(into)], edits: chosen);

    /// <summary>The same merge with the change types there were before</summary>
    public static IChange[] MergeWithOldTypes(Words words, Guid source, Guid target, IReadOnlyDictionary<Guid, Guid>? combine = null, params IChange[] chosen)
    {
        List<IChange> changes = [];
        foreach (var sense in words.Senses.Where(s => s.EntryId == source))
        {
            changes.Add(new MoveSenseToEntryChange(sense.Id, target, 2));
            if (combine?.TryGetValue(sense.Id, out var into) is not true) continue;
            changes.AddRange([
                .. words.Examples.Where(e => e.SenseId == sense.Id).Select(e => new MoveExampleSentenceToSenseChange(e.Id, into, 2)),
                .. sense.Pictures.Select(p => new CreateSensePictureChange(p, into)),
                .. ReplaceLinks(sense.Id, into),
                new DeleteChange<Sense>(sense.Id)
            ]);
        }
        return [.. changes, .. ReplaceLinks(source, target), new DeleteChange<Entry>(source), .. chosen];

        IEnumerable<IChange> ReplaceLinks(Guid from, Guid into)
        {
            Guid New(Guid id) => id == from ? into : id;
            foreach (var c in words.Components.Where(c => c.ComplexFormEntryId == from || (c.ComponentSenseId ?? c.ComponentEntryId) == from))
            {
                yield return new DeleteChange<ComplexFormComponent>(c.Id);
                yield return new AddEntryComponentChange(Guid.NewGuid(), c.Order, New(c.ComplexFormEntryId), New(c.ComponentEntryId), c.ComponentSenseId is { } id ? New(id) : null);
            }
            foreach (var v in words.Variants.Where(v => v.VariantEntryId == from || (v.MainSenseId ?? v.MainEntryId) == from))
            {
                yield return new DeleteChange<Variant>(v.Id);
                yield return new AddVariantChange(Guid.NewGuid(), New(v.VariantEntryId), New(v.MainEntryId), v.MainSenseId is { } id ? New(id) : null);
            }
        }
    }

    public static Task<IChange> Delete<T>(MergeDevices.Device device, Guid id) where T : class, IMergeable => EntryMerge.Delete<T>(device.Fixture.DataModel, id);

    public static async Task<IChange[]> Undo(MergeDevices.Device device, Guid merged) =>
        (await device.Fixture.GetService<CrdtMergeApi>().PlanUndo(merged)).Changes;
}
