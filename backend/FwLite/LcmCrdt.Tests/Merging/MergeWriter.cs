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
            var other = words.Senses.Single(s => s.Id == into);
            changes.AddRange([
                .. words.Examples.Where(e => e.SenseId == sense.Id).Select(e => new RepointChange<ExampleSentence>(e.Id, sense.Id, into, ++exampleOrder)),
                .. PointingAt(words, sense.Id, into),
                .. sense.Pictures.Where(p => !other.HasPicture(p)).Select(p => new CreateSensePictureChange(CopyOf(p, into), into)),
                .. sense.SemanticDomains.ExceptBy(other.SemanticDomains.Select(d => d.Id), d => d.Id).Select(d => new AddSemanticDomainChange(d, into)),
                new MergeChange<Sense>(sense.Id, into)
            ]);
        }
        var (merged, remaining) = (words.Entries.Single(e => e.Id == source), words.Entries.Single(e => e.Id == target));
        return
        [
            .. changes,
            .. PointingAt(words, source, target),
            .. merged.PublishIn.ExceptBy(remaining.PublishIn.Select(p => p.Id), p => p.Id).Select(p => new AddPublicationChange(target, p)),
            .. merged.ComplexFormTypes.ExceptBy(remaining.ComplexFormTypes.Select(t => t.Id), t => t.Id).Select(t => new AddComplexFormTypeChange(target, t)),
            new MergeChange<Entry>(source, target)
        ];
    }

    /// <summary>
    /// A picture is part of its sense, so the other sense gets a copy. Its id is new, because FieldWorks refuses the same id in two senses,
    /// and derived, so that two people who merge the same two make the same copy.
    /// </summary>
    public static Picture CopyOf(Picture picture, Guid senseId)
    {
        var copy = picture.Copy();
        copy.Id = new Guid(System.Security.Cryptography.MD5.HashData([.. picture.Id.ToByteArray(), .. senseId.ToByteArray()]));
        return copy;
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
        var entryId = merge.OfType<MergeChange<Entry>>().Single().EntityId;
        if (await device.Latest(entryId) is not Entry { DeletedAt: not null, MergedIntoId: { } entryInto } merged) return [];
        var now = await device.Words();
        List<IChange> changes = [new JsonPatchChange<Entry>(entryId, new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null))];
        if (now.Entries.SingleOrDefault(e => e.Id == entryInto) is { } remaining)
        {
            var had = before.Entries.Single(e => e.Id == entryInto);
            changes.AddRange(merged.PublishIn.IntersectBy(remaining.PublishIn.Select(p => p.Id), p => p.Id).ExceptBy(had.PublishIn.Select(p => p.Id), p => p.Id)
                .Select(p => new RemovePublicationChange(entryInto, p.Id)));
            changes.AddRange(merged.ComplexFormTypes.IntersectBy(remaining.ComplexFormTypes.Select(t => t.Id), t => t.Id).ExceptBy(had.ComplexFormTypes.Select(t => t.Id), t => t.Id)
                .Select(t => new RemoveComplexFormTypeChange(entryInto, t.Id)));
        }
        foreach (var old in before.Senses.Where(s => s.EntryId == entryId))
        {
            if (await device.Latest(old.Id) is not Sense sense) continue;
            if (sense.DeletedAt is null) changes.Add(new RepointChange<Sense>(sense.Id, sense.EntryId, entryId, old.Order));
            else if (sense.MergedIntoId is { } into)
            {
                while (await device.Latest(into) is Sense { MergedIntoId: { } next }) into = next;
                var other = now.Senses.SingleOrDefault(s => s.Id == into);
                var hadPictures = before.Senses.SingleOrDefault(s => s.Id == into)?.Pictures ?? [];
                var copies = other?.Pictures.Where(p => sense.HasPicture(p)).ExceptBy(hadPictures.Select(p => p.Id), p => p.Id) ?? [];
                var had = before.Senses.SingleOrDefault(s => s.Id == into)?.SemanticDomains ?? [];
                changes.AddRange([
                    // Not created again: that would replace what the undoing person doesn't know, a picture for example
                    new JsonPatchChange<Sense>(sense.Id, new JsonPatchDocument<Sense>().Replace(s => s.DeletedAt, null)),
                    new RepointChange<Sense>(sense.Id, sense.EntryId, entryId, old.Order),
                    .. copies.Select(p => new RemoveSensePictureChange(p.Id, into)),
                    .. sense.SemanticDomains.ExceptBy(had.Select(d => d.Id), d => d.Id).Select(d => new RemoveSemanticDomainChange(d.Id, into))
                ]);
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
