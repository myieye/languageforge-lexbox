using MiniLcm.Models;
using SystemTextJsonPatch;

namespace MiniLcm.SyncHelpers;

public static class ExampleSentenceSync
{
    public static async Task<int> Sync(Guid entryId,
        Guid senseId,
        IList<ExampleSentence> beforeExampleSentences,
        IList<ExampleSentence> afterExampleSentences,
        IMiniLcmApi api,
        SyncContext context)
    {
        return await DiffCollection.DiffOrderable(
            beforeExampleSentences,
            afterExampleSentences,
            new ExampleSentencesDiffApi(api, entryId, senseId, context));
    }

    public static async Task<int> Sync(Guid entryId,
        Guid senseId,
        ExampleSentence beforeExampleSentence,
        ExampleSentence afterExampleSentence,
        IMiniLcmApi api,
        SyncContext? context = null)
    {
        var updateObjectInput = DiffToUpdate(beforeExampleSentence, afterExampleSentence);
        if (updateObjectInput is not null)
            await api.SubmitUpdateExampleSentence(entryId, senseId, beforeExampleSentence.Id, updateObjectInput);
        GiveNewTranslationsIds(beforeExampleSentence.Translations, afterExampleSentence.Translations);
        var translationChanges = await DiffCollection.Diff(beforeExampleSentence.Translations,
            afterExampleSentence.Translations,
            new TranslationDiffApi(api, entryId, senseId, beforeExampleSentence.Id, context));
        var customFieldChanges = await CustomFieldValuesSync.Sync(entryId, beforeExampleSentence.Id, beforeExampleSentence, afterExampleSentence, api);
        return (updateObjectInput is not null ? 1 : 0) + translationChanges + customFieldChanges;
    }

    /// <summary>
    /// New translations may come without an id. Older versions stored some that way too, and then the empty id only says which one
    /// is meant if there's a single one on both sides, or one with an unchanged text. Any other gets an id, so it's added as a new one.
    /// </summary>
    private static void GiveNewTranslationsIds(IList<Translation> before, IList<Translation> after)
    {
        var stored = before.Where(t => t.Id == Guid.Empty).ToArray();
        var submitted = after.Where(t => t.Id == Guid.Empty).ToArray();
        var known = stored.Length != 1 ? null
            : submitted.Length == 1 ? submitted[0]
            : submitted.FirstOrDefault(t => HaveSameText(stored[0], t));
        foreach (var translation in submitted)
        {
            if (translation != known) translation.Id = Guid.NewGuid();
        }
    }

    public static bool HaveSameText(Translation a, Translation b) => DiffToUpdate(a, b) is null;

    public static UpdateObjectInput<ExampleSentence>? DiffToUpdate(ExampleSentence beforeExampleSentence,
        ExampleSentence afterExampleSentence)
    {
        JsonPatchDocument<ExampleSentence> patchDocument = new();
        patchDocument.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<ExampleSentence>(
            nameof(ExampleSentence.Sentence),
            beforeExampleSentence.Sentence,
            afterExampleSentence.Sentence));
        if (MultiStringDiff.HasChanged(beforeExampleSentence.Reference, afterExampleSentence.Reference, out var newReference))
        {
            patchDocument.Replace(exampleSentence => exampleSentence.Reference, newReference);
        }

        if (patchDocument.Operations.Count == 0) return null;
        return new UpdateObjectInput<ExampleSentence>(patchDocument);
    }

    public static UpdateObjectInput<Translation>? DiffToUpdate(Translation before, Translation after)
    {
        JsonPatchDocument<Translation> patchDocument = new();
        patchDocument.Operations.AddRange(MultiStringDiff.GetMultiStringDiff<Translation>(
            nameof(Translation.Text),
            before.Text,
            after.Text));
        if (patchDocument.Operations.Count == 0) return null;
        return new UpdateObjectInput<Translation>(patchDocument);
    }

    private class TranslationDiffApi(IMiniLcmApi api, Guid entryId, Guid senseId, Guid exampleId, SyncContext? context): CollectionDiffApi<Translation, Guid>
    {
        public override async Task<int> Add(Translation value)
        {
            await api.AddTranslation(entryId, senseId, exampleId, value);
            return 1;
        }

        public override Task<int> Remove(Translation value)
        {
            // FieldWorks deletes the object, so one that was moved has to be in its new example first. Then it isn't here to be deleted
            return context?.StillExists(value) == true ? context.HandleDelete(Delete) : Delete();

            async Task<int> Delete()
            {
                await api.RemoveTranslation(entryId, senseId, exampleId, value.Id);
                return 1;
            }
        }

        public override async Task<int> Replace(Translation before, Translation after)
        {
            var update = DiffToUpdate(before, after);
            if (update is null) return 0;
            await api.UpdateTranslation(entryId, senseId, exampleId, before.Id, update);
            return 1;
        }

        public override Guid GetId(Translation value)
        {
            return value.Id;
        }
    }

    internal class ExampleSentencesDiffApi(IMiniLcmApi api, Guid entryId, Guid senseId, SyncContext context) : IOrderableCollectionDiffApi<ExampleSentence, Guid>
    {
        public Guid GetId(ExampleSentence value)
        {
            return value.Id;
        }

        public async Task<int> Add(ExampleSentence example, BetweenPosition<ExampleSentence> between)
        {
            var position = new BetweenPosition(between.Previous?.Id, between.Next?.Id) { MoreToCome = between.MoreToCome };
            // a known id arriving here is a move; its new parent's Add owns it, then a three-way sync applies edits
            if (context.ExistedBefore(example) is { } before)
            {
                await api.SubmitMoveExampleSentence(entryId, senseId, example.Id, position, MoveKind.Reparent);
                return 1 + await Sync(entryId, senseId, before, example, api, context);
            }
            await api.SubmitCreateExampleSentence(entryId, senseId, example, position);
            return 1;
        }

        public async Task<int> Move(ExampleSentence example, BetweenPosition<ExampleSentence> between)
        {
            // tolerant: the example may have been deleted on the side we're applying to, making the reorder moot
            await api.SubmitMoveExampleSentence(entryId, senseId, example.Id, new BetweenPosition(between.Previous?.Id, between.Next?.Id) { MoreToCome = between.MoreToCome });
            return 1;
        }

        public async Task<int> Remove(ExampleSentence example)
        {
            // it was moved. Add will handle it.
            if (context.StillExists(example)) return 0;
            // it would take along a translation that is still to be moved out of it
            return example.Translations.Any(context.StillExists) ? await context.HandleDelete(Delete) : await Delete();

            async Task<int> Delete()
            {
                await api.DeleteExampleSentence(entryId, senseId, example.Id);
                return 1;
            }
        }

        public Task<int> Replace(ExampleSentence beforeExampleSentence, ExampleSentence afterExampleSentence)
        {
            return Sync(entryId, senseId, beforeExampleSentence, afterExampleSentence, api, context);
        }
    }
}
