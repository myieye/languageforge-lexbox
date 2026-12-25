using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Merging;

/// <summary>What an app writes, in one commit, when someone merges two words as they see them</summary>
internal static class MergeWriter
{
    /// <param name="combine">meanings of the source, and the meaning of the target each becomes part of</param>
    public static IChange[] Merge(Words words, Guid source, Guid target, IReadOnlyDictionary<Guid, Guid>? combine = null)
    {
        List<IChange> changes = [];
        var order = words.Senses.Where(s => s.EntryId == target).Select(s => s.Order).DefaultIfEmpty().Max();
        foreach (var sense in words.Senses.Where(s => s.EntryId == source).OrderBy(s => s.Order))
        {
            // Moved in any case, so that it is with the target when it can't be combined
            changes.Add(new RepointChange<Sense>(sense.Id, source, target, ++order));
            if (combine?.TryGetValue(sense.Id, out var into) is not true) continue;
            var exampleOrder = words.Examples.Where(e => e.SenseId == into).Select(e => e.Order).DefaultIfEmpty().Max();
            changes.AddRange([
                .. words.Examples.Where(e => e.SenseId == sense.Id).Select(e => new RepointChange<ExampleSentence>(e.Id, sense.Id, into, ++exampleOrder)),
                .. PointingAt(words, sense.Id, into),
                // Copied: if the meaning stays, it keeps them
                .. sense.Pictures.Select(p => new CreateSensePictureChange(p, into)),
                new MergeChange<Sense>(sense.Id, into)
            ]);
        }
        return [.. changes, .. PointingAt(words, source, target), new MergeChange<Entry>(source, target)];
    }

    private static IEnumerable<IChange> PointingAt(Words words, Guid from, Guid into) =>
    [
        .. words.Components.Where(c => c.ComplexFormEntryId == from || c.ComponentEntryId == from || c.ComponentSenseId == from)
            .Select(c => new RepointChange<ComplexFormComponent>(c.Id, from, into)),
        .. words.Variants.Where(v => v.VariantEntryId == from || v.MainEntryId == from || v.MainSenseId == from)
            .Select(v => new RepointChange<Variant>(v.Id, from, into)),
        .. words.Threads.Where(t => t.SubjectId == from).Select(t => new RepointChange<CommentThread>(t.Id, from, into)),
    ];

    /// <summary>The same merge with the change types there were before</summary>
    public static IChange[] MergeWithOldTypes(Words words, Guid source, Guid target, IReadOnlyDictionary<Guid, Guid>? combine = null)
    {
        List<IChange> changes = [];
        foreach (var sense in words.Senses.Where(s => s.EntryId == source))
        {
            changes.AddRange([
                new MoveSenseToEntryChange(sense.Id, target, 2),
                .. words.Components.Where(c => c.ComponentSenseId == sense.Id).Select(c => new MoveComponentWithSenseChange(c.Id)),
                .. words.Variants.Where(v => v.MainSenseId == sense.Id).Select(v => new MoveVariantWithSenseChange(v.Id))
            ]);
            if (combine?.TryGetValue(sense.Id, out var into) is not true) continue;
            changes.AddRange([
                .. words.Examples.Where(e => e.SenseId == sense.Id).Select(e => new MoveExampleSentenceToSenseChange(e.Id, into, 2)),
                .. sense.Pictures.Select(p => new CreateSensePictureChange(p, into)),
                .. ReplaceLinks(sense.Id, into),
                new DeleteChange<Sense>(sense.Id)
            ]);
        }
        return [.. changes, .. ReplaceLinks(source, target), new DeleteChange<Entry>(source)];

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

    /// <summary>Puts back what a merge moved, from how it was before and how it is now. Later edits stay.</summary>
    public static async Task<IChange[]> Undo(MergeDevices.Device device, Words before, IChange[] merge)
    {
        var entryId = merge[^1].EntityId;
        if (await device.Latest(entryId) is not Entry { DeletedAt: not null, MergedIntoId: not null }) return [];
        var now = await device.Words();
        List<IChange> changes = [new JsonPatchChange<Entry>(entryId, new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null))];
        foreach (var old in before.Senses.Where(s => s.EntryId == entryId))
        {
            if (await device.Latest(old.Id) is not Sense sense) continue;
            if (sense.DeletedAt is null) changes.Add(new RepointChange<Sense>(sense.Id, sense.EntryId, entryId, old.Order));
            else if (sense.MergedIntoId is { } into)
            {
                changes.Add(new JsonPatchChange<Sense>(sense.Id,
                    new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null).Replace(s => s.EntryId, entryId)));
                changes.AddRange(old.Pictures.Select(p => new RemoveSensePictureChange(p.Id, into)));
            }
            else continue;
            foreach (var example in before.Examples.Where(e => e.SenseId == sense.Id))
            {
                if (now.Examples.SingleOrDefault(e => e.Id == example.Id) is { } current && current.SenseId != sense.Id)
                    changes.Add(new RepointChange<ExampleSentence>(example.Id, current.SenseId, sense.Id, example.Order));
            }
            AddLinksAndComments(sense.Id);
        }
        AddLinksAndComments(entryId);
        return [.. changes];

        void AddLinksAndComments(Guid id)
        {
            foreach (var old in before.Threads.Where(t => t.SubjectId == id))
            {
                if (now.Threads.SingleOrDefault(t => t.Id == old.Id) is { } current && current.SubjectId != id)
                    changes.Add(new RepointChange<CommentThread>(old.Id, current.SubjectId, id));
            }
            foreach (var old in before.Components)
            {
                if (old.ComplexFormEntryId != id && old.ComponentEntryId != id && old.ComponentSenseId != id) continue;
                if (now.Components.SingleOrDefault(c => c.Id == old.Id) is not { } current) changes.Add(new AddEntryComponentChange(old));
                else if (old.ComplexFormEntryId == id) changes.Add(new RepointChange<ComplexFormComponent>(old.Id, current.ComplexFormEntryId, id, old.Order));
                else if (old.ComponentSenseId == id) changes.Add(new RepointChange<ComplexFormComponent>(old.Id, current.ComponentSenseId!.Value, id));
                else changes.Add(new RepointChange<ComplexFormComponent>(old.Id, current.ComponentEntryId, id));
            }
            foreach (var old in before.Variants)
            {
                if (old.VariantEntryId != id && old.MainEntryId != id && old.MainSenseId != id) continue;
                if (now.Variants.SingleOrDefault(v => v.Id == old.Id) is not { } current) changes.Add(new AddVariantChange(old));
                else if (old.VariantEntryId == id) changes.Add(new RepointChange<Variant>(old.Id, current.VariantEntryId, id));
                else if (old.MainSenseId == id) changes.Add(new RepointChange<Variant>(old.Id, current.MainSenseId!.Value, id));
                else changes.Add(new RepointChange<Variant>(old.Id, current.MainEntryId, id));
            }
        }
    }
}
