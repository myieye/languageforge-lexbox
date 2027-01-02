using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt.Changes.Entries;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Keeps data that one entity copies from another in step with its source. When a source changes, each reaction finds
/// the entities whose copy no longer matches and emits a dynamic change that refreshes the copy from current state. When a
/// deleted entry or sense is restored, it refreshes its own copies.
/// </summary>
/// <remarks>
/// A reaction runs on every change of its entity type, its own emits included, so each one returns early unless the
/// copied data actually changed, and emits only for copies that differ: every applied change writes a snapshot.
/// Adding, removing or changing a reaction needs a new model version, see <c>DataModelSnapshotTests.VerifyReactions</c>.
/// </remarks>
public static class CopiedDataReactions
{
    public static void Register(ReactionBuilder reactions)
    {
        reactions
            .On<SemanticDomain>("sense-semantic-domain-copies", order: 10, SemanticDomainChanged)
            .On<PartOfSpeech>("sense-part-of-speech-copy", order: 10, PartOfSpeechChanged)
            .On<Publication>("entry-publication-copies", order: 10, PublicationChanged)
            .On<ComplexFormType>("entry-complex-form-type-copies", order: 10, ComplexFormTypeChanged)
            .On<Entry>("link-headwords", order: 10, EntryChanged)
            .On<Sense>("link-entry-of-moved-sense", order: 10, SenseChanged);
    }

    private static async ValueTask SemanticDomainChanged(SemanticDomain? before, SemanticDomain after, IChangeContext context)
    {
        if (!CopiedDataChanged(before?.ToReference(), after.ToReference())) return;
        var reference = after.ToReference();
        await foreach (var referrer in context.GetObjectsReferencing(after.Id))
        {
            if (referrer is not Sense sense) continue;
            var copy = sense.SemanticDomains.FirstOrDefault(sd => sd.Id == after.Id);
            if (copy is not null && !SameData(copy, reference)) context.Emit(new RefreshSenseCopiesChange(sense.Id));
        }
    }

    private static async ValueTask PartOfSpeechChanged(PartOfSpeech? before, PartOfSpeech after, IChangeContext context)
    {
        if (!CopiedDataChanged(before, after)) return;
        await foreach (var referrer in context.GetObjectsReferencing(after.Id))
        {
            if (referrer is not Sense sense) continue;
            if (sense.PartOfSpeechId != after.Id) continue;
            if (sense.PartOfSpeech is null || !SameData(sense.PartOfSpeech, after))
                context.Emit(new RefreshSenseCopiesChange(sense.Id));
        }
    }

    private static async ValueTask PublicationChanged(Publication? before, Publication after, IChangeContext context)
    {
        if (!CopiedDataChanged(before, after)) return;
        await foreach (var referrer in context.GetObjectsReferencing(after.Id))
        {
            if (referrer is not Entry entry) continue;
            var copy = entry.PublishIn.FirstOrDefault(p => p.Id == after.Id);
            if (copy is not null && !SameData(copy, after)) context.Emit(new RefreshEntryCopiesChange(entry.Id));
        }
    }

    private static async ValueTask ComplexFormTypeChanged(ComplexFormType? before, ComplexFormType after, IChangeContext context)
    {
        if (!CopiedDataChanged(before, after)) return;
        await foreach (var referrer in context.GetObjectsReferencing(after.Id))
        {
            if (referrer is not Entry entry) continue;
            var copy = entry.ComplexFormTypes.FirstOrDefault(t => t.Id == after.Id);
            if (copy is not null && !SameData(copy, after)) context.Emit(new RefreshEntryCopiesChange(entry.Id));
        }
    }

    /// <summary>complex form components and variants copy the headwords of the entries they link</summary>
    private static async ValueTask EntryChanged(Entry? before, Entry after, IChangeContext context)
    {
        if (IsRestored(before, after)) context.Emit(new RefreshEntryCopiesChange(after.Id));
        if (before is null || before.DeletedAt is not null || after.DeletedAt is not null) return;
        var headword = after.Headword();
        if (before.Headword() == headword) return;
        await foreach (var referrer in context.GetLinksReferencing(after.Id))
        {
            if (referrer is ComplexFormComponent component
                && ((component.ComponentEntryId == after.Id && component.ComponentHeadword != headword)
                    || (component.ComplexFormEntryId == after.Id && component.ComplexFormHeadword != headword)))
                context.Emit(new RefreshComplexFormComponentChange(component.Id));
            if (referrer is Variant variant
                && ((variant.MainEntryId == after.Id && variant.MainHeadword != headword)
                    || (variant.VariantEntryId == after.Id && variant.VariantHeadword != headword)))
                context.Emit(new RefreshVariantChange(variant.Id));
        }
    }

    /// <summary>a component or variant that links a sense copies the id of the sense's entry, which a move changes</summary>
    private static async ValueTask SenseChanged(Sense? before, Sense after, IChangeContext context)
    {
        if (IsRestored(before, after)) context.Emit(new RefreshSenseCopiesChange(after.Id));
        if (before is null || before.EntryId == after.EntryId || after.DeletedAt is not null) return;
        await foreach (var referrer in context.GetLinksReferencing(after.Id))
        {
            if (referrer is ComplexFormComponent component && component.ComponentSenseId == after.Id && component.ComponentEntryId != after.EntryId)
                context.Emit(new RefreshComplexFormComponentChange(component.Id));
            if (referrer is Variant variant && variant.MainSenseId == after.Id && variant.MainEntryId != after.EntryId)
                context.Emit(new RefreshVariantChange(variant.Id));
        }
    }

    /// <summary>nothing refreshes the copies of a deleted entity, so they can be stale when it comes back</summary>
    private static bool IsRestored(IObjectWithId? before, IObjectWithId after) =>
        before?.DeletedAt is not null && after.DeletedAt is null;

    /// <summary>
    /// Whether a change to a source entity can leave copies of it stale. A new entity has no copies yet. A delete is
    /// Harmony's delete cascade's job: it calls RemoveReference on every referrer, which drops the copy.
    /// </summary>
    private static bool CopiedDataChanged<T>(T? before, T after) where T : class, IObjectWithId
    {
        if (before is null || before.DeletedAt is not null || after.DeletedAt is not null) return false;
        return !SameData(before, after);
    }

    /// <summary>
    /// Compares the serialized form, which covers every copied property. Property order doesn't matter, so a
    /// multi-string whose writing systems were added in another order still counts as the same.
    /// </summary>
    internal static bool SameData<T>(T a, T b) where T : class
    {
        return JsonNode.DeepEquals(JsonSerializer.SerializeToNode(a), JsonSerializer.SerializeToNode(b));
    }
}
