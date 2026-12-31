using System.Text;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;

namespace SyncChecks.Simulator.BothSides;

/// <summary>What an edit needs to know about the project</summary>
public record EditContext(Guid[] PartsOfSpeech, SemanticDomain[] Domains, Guid[] VariantTypes, Guid[] ComplexFormTypes, Guid[] Publications);

/// <summary>One thing that somebody does to a word: in FieldWorks as its screens do it with liblcm, and in FwLite as the app does it.</summary>
/// <param name="Changes">What it changes, as <see cref="WordState"/> names it: a value, or a whole object with "-", "+", or an order with "order"</param>
/// <param name="InFlex">Null for what only FwLite can do. The last argument is who edits, so that no two people enter the same.</param>
/// <param name="InFwLite">Null for what only FieldWorks can do</param>
public record WordEdit(string Name, string Changes, Action<LcmCache, SharedWord, EditContext, string>? InFlex, Func<IMiniLcmApi, SharedWord, EditContext, Task>? InFwLite)
{
    /// <summary>For a command of liblcm that makes its own undo step</summary>
    public bool HasOwnTask { get; init; }

    /// <summary>
    /// The change that the sync makes in FieldWorks' data for this, made with liblcm. Only for the comparison with two FieldWorks users, and only where it differs from
    /// what FieldWorks' own command does. It tells what Chorus does with such a change from what the sync does.
    /// </summary>
    public Action<LcmCache, SharedWord, EditContext, string>? InFlexForComparison { get; init; }

    /// <summary>Whether it takes something from where it was: a delete, a move to another parent, a merge or a cleared value</summary>
    public bool Takes => SharedWordEdits.ThoseThatTake.Contains(Name);
}

public static class SharedWordEdits
{
    private const string L = "l";

    public static readonly HashSet<string> ThoseThatTake =
    [
        "gloss-cleared", "part-of-speech-cleared", "domain-removed",
        "sense-deleted", "sense-with-subsenses-deleted", "subsense-deleted", "sense-to-other-word", "sense-to-new-word",
        "subsense-to-other-sense", "subsense-promoted", "sense-made-subsense", "sense-merged",
        "example-deleted", "example-to-other-sense", "component-removed", "variant-removed",
        "word-deleted", "other-word-deleted", "component-word-deleted", "word-merged-into-other", "other-merged-into-word", "reversal-deleted",
        "picture-removed", "picture-removed-with-file", "recording-removed",
    ];

    public static readonly WordEdit[] All =
    [
        // Texts
        new("gloss", "S0.gloss.en", (c, w, _, by) => c.SenseOf(w, Part.S0).Gloss.set_String(c.Ws("en"), $"gloss by {by}"), (a, w, _) => EditSense(a, w, Part.S0, s => s.Gloss["en"] = $"gloss by {L}")),
        new("gloss-pt", "S0.gloss.pt", (c, w, _, by) => c.SenseOf(w, Part.S0).Gloss.set_String(c.Ws("pt"), $"glosa by {by}"), (a, w, _) => EditSense(a, w, Part.S0, s => s.Gloss["pt"] = $"glosa by {L}")),
        new("gloss-cleared", "S0.gloss.en", (c, w, _, _) => c.SenseOf(w, Part.S0).Gloss.set_String(c.Ws("en"), ""), (a, w, _) => EditSense(a, w, Part.S0, s => s.Gloss.Values.Remove("en"))),
        new("definition", "S0.definition.en", (c, w, _, by) => c.SenseOf(w, Part.S0).Definition.set_String(c.Ws("en"), TsStringUtils.MakeString($"definition by {by}", c.Ws("en"))),
            (a, w, _) => EditSense(a, w, Part.S0, s => s.Definition["en"] = Text($"definition by {L}"))),
        new("lexeme-form", "M.lexeme.seh", (c, w, _, by) => c.WordOf(w, Part.M).LexemeFormOA.Form.set_String(c.Ws("seh"), $"{w.Case} main by {by}"), (a, w, _) => EditWord(a, w, Part.M, e => e.LexemeForm["seh"] = $"{w.Case} main by {L}")),
        new("citation-form", "M.citation.seh", (c, w, _, by) => c.WordOf(w, Part.M).CitationForm.set_String(c.Ws("seh"), $"{w.Case} citation by {by}"), (a, w, _) => EditWord(a, w, Part.M, e => e.CitationForm["seh"] = $"{w.Case} citation by {L}")),
        new("note", "M.note.en", (c, w, _, by) => c.WordOf(w, Part.M).Comment.set_String(c.Ws("en"), TsStringUtils.MakeString($"note by {by}", c.Ws("en"))), (a, w, _) => EditWord(a, w, Part.M, e => e.Note["en"] = Text($"note by {L}"))),
        new("literal-meaning-pt", "M.literal.pt", (c, w, _, by) => c.WordOf(w, Part.M).LiteralMeaning.set_String(c.Ws("pt"), TsStringUtils.MakeString($"literal by {by}", c.Ws("pt"))), (a, w, _) => EditWord(a, w, Part.M, e => e.LiteralMeaning["pt"] = new RichString($"literal by {L}", "pt"))),
        new("custom-text", "M.custom", (c, w, _, by) => c.SetCustomText(c.WordOf(w, Part.M), $"custom by {by}"), (a, w, _) => a.SetCustomFieldTexts<Entry>(w[Part.M], w[Part.M], [new(FinalState.CustomFieldId, "en", Text($"custom by {L}"))])),
        new("subsense-gloss", "S1a.gloss.en", (c, w, _, by) => c.SenseOf(w, Part.S1a).Gloss.set_String(c.Ws("en"), $"subgloss by {by}"), (a, w, _) => EditSense(a, w, Part.S1a, s => s.Gloss["en"] = $"subgloss by {L}")),

        // Grammatical info and lists
        new("part-of-speech", "S0.pos", (c, w, p, by) => c.SetPartOfSpeech(c.SenseOf(w, Part.S0), p.PartsOfSpeech[Number(by)]), (a, w, p) => a.SetSensePartOfSpeech(w[Part.S0], p.PartsOfSpeech[3])) { InFlexForComparison = (c, w, p, _) => c.ChangePartOfSpeechInPlace(c.SenseOf(w, Part.S0), p.PartsOfSpeech[3]) },
        new("part-of-speech-same", "S0.pos", (c, w, p, _) => c.SetPartOfSpeech(c.SenseOf(w, Part.S0), p.PartsOfSpeech[1]), (a, w, p) => a.SetSensePartOfSpeech(w[Part.S0], p.PartsOfSpeech[1])) { InFlexForComparison = (c, w, p, _) => c.ChangePartOfSpeechInPlace(c.SenseOf(w, Part.S0), p.PartsOfSpeech[1]) },
        new("part-of-speech-cleared", "S0.pos", (c, w, _, _) => c.SetPartOfSpeech(c.SenseOf(w, Part.S0), null), (a, w, _) => a.SetSensePartOfSpeech(w[Part.S0], null)) { InFlexForComparison = (c, w, _, _) => c.ChangePartOfSpeechInPlace(c.SenseOf(w, Part.S0), null) },
        new("part-of-speech-S1", "S1.pos", (c, w, p, _) => c.SetPartOfSpeech(c.SenseOf(w, Part.S1), p.PartsOfSpeech[0]), (a, w, p) => a.SetSensePartOfSpeech(w[Part.S1], p.PartsOfSpeech[0])),
        new("domain-added", "S0.domain+", (c, w, p, by) => c.SenseOf(w, Part.S0).SemanticDomainsRC.Add((ICmSemanticDomain)c.ServiceLocator.GetObject(p.Domains[by == "y" ? 2 : 1].Id)), (a, w, p) => a.AddSemanticDomainToSense(w[Part.S0], p.Domains[1])),
        new("domain-removed", "S0.domain-", (c, w, p, _) => c.SenseOf(w, Part.S0).SemanticDomainsRC.Remove((ICmSemanticDomain)c.ServiceLocator.GetObject(p.Domains[0].Id)), (a, w, p) => a.RemoveSemanticDomainFromSense(w[Part.S0], p.Domains[0].Id)),
        new("publication-removed", "M.publication-", (c, w, p, _) => c.WordOf(w, Part.M).DoNotPublishInRC.Add((ICmPossibility)c.ServiceLocator.GetObject(p.Publications[0])), (a, w, p) => a.RemovePublication(w[Part.M], p.Publications[0])),

        // Meanings
        new("sense-added", "S+", (c, w, _, by) => AddSense(c, w, NewSense(by), c.WordOf(w, Part.M), $"new gloss by {by}"), (a, w, _) => a.CreateSense(w[Part.M], new Sense { Id = w[Part.NewSenseL], Gloss = { ["en"] = $"new gloss by {L}" } })),
        new("sense-added-first", "S+", (c, w, _, by) =>
        {
            AddSense(c, w, NewSense(by), c.WordOf(w, Part.M), $"new gloss by {by}");
            c.WordOf(w, Part.M).SensesOS.Insert(0, c.SenseOf(w, NewSense(by)));
        }, (a, w, _) => a.CreateSense(w[Part.M], new Sense { Id = w[Part.NewSenseL], Gloss = { ["en"] = $"new gloss by {L}" } }, new BetweenPosition(null, w[Part.S0]))),
        new("last-sense-first", "M.order", (c, w, _, _) => c.WordOf(w, Part.M).SensesOS.Insert(0, c.SenseOf(w, Part.S2)), (a, w, _) => a.MoveSense(w[Part.M], w[Part.S2], new BetweenPosition(null, w[Part.S0]))),
        new("first-sense-last", "M.order", (c, w, _, _) => c.WordOf(w, Part.M).SensesOS.Add(c.SenseOf(w, Part.S0)), (a, w, _) => a.MoveSense(w[Part.M], w[Part.S0], new BetweenPosition(w[Part.S2], null))),
        new("sense-deleted", "S0-", (c, w, _, _) => c.SenseOf(w, Part.S0).Delete(), (a, w, _) => a.DeleteSense(w[Part.M], w[Part.S0])),
        new("sense-with-subsenses-deleted", "S1-", (c, w, _, _) => c.SenseOf(w, Part.S1).Delete(), (a, w, _) => a.DeleteSense(w[Part.M], w[Part.S1])) { InFlexForComparison = (c, w, _, _) => c.DeleteOnlyTheSense(c.SenseOf(w, Part.S1)) },
        new("subsense-deleted", "S1a-", (c, w, _, _) => c.SenseOf(w, Part.S1a).Delete(), (a, w, _) => a.DeleteSense(w[Part.M], w[Part.S1a])),
        new("subsenses-swapped", "M.order", (c, w, _, _) => c.SenseOf(w, Part.S1).SensesOS.Insert(0, c.SenseOf(w, Part.S1b)), (a, w, _) => a.MoveSense(w[Part.M], w[Part.S1b], new BetweenPosition(w[Part.S1], w[Part.S1a]))),
        // FieldWorks has no command for this, but for the next one
        new("sense-to-other-word", "S0@", null, (a, w, _) => a.MoveSense(w[Part.O], w[Part.S0], new BetweenPosition(w[Part.O0], null), MoveKind.Reparent))
        {
            InFlexForComparison = (c, w, p, _) =>
            {
                c.WordOf(w, Part.O).SensesOS.Add(c.SenseOf(w, Part.S0));
                // Its grammatical info was in the old word
                c.SetPartOfSpeech(c.SenseOf(w, Part.S0), p.PartsOfSpeech[0]);
            },
        },
        new("sense-to-new-word", "S0@", (c, w, _, _) => c.WordOf(w, Part.M).MoveSenseToCopy(c.SenseOf(w, Part.S0)), null) { HasOwnTask = true },
        new("subsense-added", "S+", (c, w, _, by) => AddSense(c, w, by == "x" ? Part.NewSubsenseX : Part.NewSubsenseY, c.SenseOf(w, Part.S0), $"new subgloss by {by}"), null),
        new("subsense-to-other-sense", "S1a^", (c, w, _, _) => c.SenseOf(w, Part.S0).SensesOS.Add(c.SenseOf(w, Part.S1a)), null),
        new("subsense-promoted", "S1a^", (c, w, _, _) => c.WordOf(w, Part.M).SensesOS.Add(c.SenseOf(w, Part.S1a)), null),
        new("sense-made-subsense", "S2^", (c, w, _, _) => c.SenseOf(w, Part.S0).SensesOS.Add(c.SenseOf(w, Part.S2)), null),
        new("sense-merged", "S0-merge", (c, w, _, _) => c.SenseOf(w, Part.S2).MergeObject(c.SenseOf(w, Part.S0), true), null),

        // Examples
        new("example", "X0.sentence.seh", (c, w, _, by) => c.Get<ILexExampleSentence>(w, Part.X0).Example.set_String(c.Ws("seh"), TsStringUtils.MakeString($"example by {by}", c.Ws("seh"))), (a, w, _) => EditExample(a, w, x => x.Sentence["seh"] = new RichString($"example by {L}", "seh"))),
        new("translation", "X0.T0.en", (c, w, _, by) => c.Get<ICmTranslation>(w, Part.T0).Translation.set_String(c.Ws("en"), TsStringUtils.MakeString($"translation by {by}", c.Ws("en"))),
            (a, w, _) => a.UpdateTranslation(w[Part.M], w[Part.S0], w[Part.X0], w[Part.T0], new UpdateObjectInput<Translation>().Set(t => t.Text["en"], Text($"translation by {L}")))),
        new("example-added", "X+", (c, w, _, by) => c.ServiceLocator.GetInstance<ILexExampleSentenceFactory>().Create(w[NewExample(by)], c.SenseOf(w, Part.S0)).Example.set_String(c.Ws("seh"), TsStringUtils.MakeString($"new example by {by}", c.Ws("seh"))),
            (a, w, _) => a.CreateExampleSentence(w[Part.M], w[Part.S0], new ExampleSentence { Id = w[Part.NewExampleL], Sentence = { ["seh"] = new RichString($"new example by {L}", "seh") } })),
        new("example-deleted", "X0-", (c, w, _, _) => c.Get<ILexExampleSentence>(w, Part.X0).Delete(), (a, w, _) => a.DeleteExampleSentence(w[Part.M], w[Part.S0], w[Part.X0])),
        new("examples-swapped", "S0.order", (c, w, _, _) => c.SenseOf(w, Part.S0).ExamplesOS.Insert(0, c.Get<ILexExampleSentence>(w, Part.X1)), (a, w, _) => a.MoveExampleSentence(w[Part.M], w[Part.S0], w[Part.X1], new BetweenPosition(null, w[Part.X0]))),
        new("example-to-other-sense", "X0@", (c, w, _, _) => c.SenseOf(w, Part.S1).ExamplesOS.Add(c.Get<ILexExampleSentence>(w, Part.X0)), (a, w, _) => a.MoveExampleSentence(w[Part.M], w[Part.S1], w[Part.X0], new BetweenPosition(null, null), MoveKind.Reparent)),

        // Pictures. When a picture gets another file, FieldWorks changes the path of what all pictures with the old file share.
        new("picture-added", "P+", (c, w, _, by) => AddPicture(c, w, by), (a, w, _) => AddPicture(a, w, new BetweenPosition(w[Part.P1], null))),
        new("picture-added-first", "P+", (c, w, _, by) =>
        {
            AddPicture(c, w, by);
            c.SenseOf(w, Part.S0).PicturesOS.Insert(0, c.Get<ICmPicture>(w, NewPicture(by)));
        }, (a, w, _) => AddPicture(a, w, new BetweenPosition(null, w[Part.P0]))),
        new("picture-replaced", "P0.file", (c, w, _, by) => c.Get<ICmPicture>(w, Part.P0).UpdatePicture(NewPictureFile(c, w, by), null, CmFolderTags.LocalPictures, 0),
            (a, w, _) => EditPicture(a, w, Part.P0, async p => p.MediaUri = await SavePicture(a, w))),
        new("shared-picture-replaced", "P1.file", (c, w, _, by) => c.Get<ICmPicture>(w, Part.P1).UpdatePicture(NewPictureFile(c, w, by), null, CmFolderTags.LocalPictures, 0),
            (a, w, _) => EditPicture(a, w, Part.P1, async p => p.MediaUri = await SavePicture(a, w)))
        {
            // Only for this picture, so it gets a file object of its own
            InFlexForComparison = (c, w, _, by) =>
            {
                var picture = c.Get<ICmPicture>(w, Part.P1);
                picture.PictureFileRA = DomainObjectServices.FindOrCreateFile((ICmFolder)picture.PictureFileRA.Owner, NewPictureFile(c, w, by));
            },
        },
        new("picture-file-used-again", "P+", (c, w, _, by) => c.AddPicture(w, NewPicture(by), Part.S2, c.Get<ICmPicture>(w, Part.P0).PictureFileRA.AbsoluteInternalPath, $"P0 again by {by}"), null),
        new("picture-caption", "P0.caption", (c, w, _, by) => c.Get<ICmPicture>(w, Part.P0).Caption.set_String(c.Ws("en"), $"caption by {by}"), (a, w, _) => EditPicture(a, w, Part.P0, p =>
        {
            p.Caption["en"] = Text($"caption by {L}");
            return Task.CompletedTask;
        })),
        new("picture-removed", "P0-", (c, w, _, _) => c.Get<ICmPicture>(w, Part.P0).Delete(), (a, w, _) => a.DeletePicture(w[Part.M], w[Part.S0], w[Part.P0])),
        new("picture-removed-with-file", "P0-", (c, w, _, _) =>
        {
            File.Delete(c.Get<ICmPicture>(w, Part.P0).PictureFileRA.AbsoluteInternalPath);
            c.Get<ICmPicture>(w, Part.P0).Delete();
        }, null),
        new("pictures-swapped", "S0 pictures", (c, w, _, _) => c.SenseOf(w, Part.S0).PicturesOS.Insert(0, c.Get<ICmPicture>(w, Part.P1)), (a, w, _) => a.MovePicture(w[Part.M], w[Part.S0], w[Part.P1], new BetweenPosition(null, w[Part.P0]))),

        // Recordings. FieldWorks deletes the file of one that is removed or replaced.
        new("recording-added", "M.citation.audio", (c, w, _, by) => c.WordOf(w, Part.M).CitationForm.set_String(c.Ws(SharedWord.Audio), NewRecording(c, w, by)), (a, w, _) => EditWord(a, w, Part.M, async e => e.CitationForm[SharedWord.Audio] = await SaveRecording(a, w))),
        new("recording-replaced", "M.lexeme.audio", (c, w, _, by) =>
        {
            File.Delete(c.PathOf(SharedWord.Recordings, w.FileName("M.wav")));
            c.WordOf(w, Part.M).LexemeFormOA.Form.set_String(c.Ws(SharedWord.Audio), NewRecording(c, w, by));
        }, (a, w, _) => EditWord(a, w, Part.M, async e => e.LexemeForm[SharedWord.Audio] = await SaveRecording(a, w))),
        new("recording-removed", "M.lexeme.audio", (c, w, _, _) =>
        {
            File.Delete(c.PathOf(SharedWord.Recordings, w.FileName("M.wav")));
            c.WordOf(w, Part.M).LexemeFormOA.Form.set_String(c.Ws(SharedWord.Audio), "");
        }, (a, w, _) => EditWord(a, w, Part.M, e => e.LexemeForm.Values.Remove(SharedWord.Audio))),
        new("example-recording", "X0.sentence.audio", (c, w, _, by) =>
        {
            File.Delete(c.PathOf(SharedWord.Recordings, w.FileName("X0.wav")));
            c.Get<ILexExampleSentence>(w, Part.X0).Example.set_String(c.Ws(SharedWord.Audio), TsStringUtils.MakeString(NewRecording(c, w, by), c.Ws(SharedWord.Audio)));
        }, async (a, w, _) =>
        {
            var recording = await SaveRecording(a, w);
            await EditExample(a, w, x => x.Sentence[SharedWord.Audio] = new RichString(recording, SharedWord.Audio));
        }),

        // Links
        new("component-added", "M<O+", (c, w, _, _) => c.WordOf(w, Part.M).AddComponent(c.WordOf(w, Part.O)), (a, w, _) => a.CreateComplexFormComponent(new() { Id = Guid.NewGuid(), ComplexFormEntryId = w[Part.M], ComponentEntryId = w[Part.O] })),
        new("component-removed", "M<K-", (c, w, _, _) => c.WordOf(w, Part.M).EntryRefsOS.Single().ComponentLexemesRS.Remove(c.WordOf(w, Part.K)), async (a, w, _) => await a.DeleteComplexFormComponent((await Word(a, w, Part.M)).Components.Single())),
        new("complex-form-type", "M.type", (c, w, p, by) => c.WordOf(w, Part.M).EntryRefsOS.Single().ComplexEntryTypesRS.Add((ILexEntryType)c.ServiceLocator.GetObject(p.ComplexFormTypes[Number(by)])), (a, w, p) => a.AddComplexFormType(w[Part.M], p.ComplexFormTypes[3])),
        new("variant-added", "M~O+", (c, w, p, by) => c.WordOf(w, Part.M).MakeVariantOf(c.WordOf(w, Part.O), (ILexEntryType)c.ServiceLocator.GetObject(p.VariantTypes[Number(by) - 1])),
            async (a, w, p) => await a.CreateVariant(new() { Id = Guid.NewGuid(), VariantEntryId = w[Part.M], MainEntryId = w[Part.O], Types = [(await a.GetVariantType(p.VariantTypes[2]))!.ToRef()] })),
        new("variant-removed", "K~V-", (c, w, _, _) => c.WordOf(w, Part.K).EntryRefsOS.Single().Delete(), async (a, w, _) => await a.DeleteVariant((await Word(a, w, Part.K)).VariantOf.Single())),
        new("variant-comment", "K~V.comment", (c, w, _, by) => c.WordOf(w, Part.K).EntryRefsOS.Single().Summary.set_String(c.Ws("en"), TsStringUtils.MakeString($"comment by {by}", c.Ws("en"))), async (a, w, _) =>
        {
            var before = (await Word(a, w, Part.K)).VariantOf.Single();
            var after = before.Copy();
            after.Comment["en"] = Text($"comment by {L}");
            await a.UpdateVariant(before, after);
        }),

        // Whole words
        new("word-deleted", "M-", (c, w, _, _) => c.WordOf(w, Part.M).Delete(), (a, w, _) => a.DeleteEntry(w[Part.M])),
        new("other-word-deleted", "O-", (c, w, _, _) => c.WordOf(w, Part.O).Delete(), (a, w, _) => a.DeleteEntry(w[Part.O])),
        new("component-word-deleted", "K-", (c, w, _, _) => c.WordOf(w, Part.K).Delete(), (a, w, _) => a.DeleteEntry(w[Part.K])),
        new("word-merged-into-other", "M-merge", (c, w, _, _) => c.WordOf(w, Part.O).MergeObject(c.WordOf(w, Part.M), true), (a, w, _) => Merge(a, w, Part.M, Part.O)),
        new("other-merged-into-word", "O-merge", (c, w, _, _) => c.WordOf(w, Part.M).MergeObject(c.WordOf(w, Part.O), true), (a, w, _) => Merge(a, w, Part.O, Part.M)),
        new("lexeme-form-swapped", "M.lexeme.seh", (c, w, _, _) =>
        {
            var word = c.WordOf(w, Part.M);
            var (old, other) = (word.LexemeFormOA, word.AlternateFormsOS[0]);
            word.AlternateFormsOS.Add(old);
            word.LexemeFormOA = other;
        }, null),

        // Only FieldWorks can edit these
        new("reversal-renamed", "R.form", (c, w, _, by) => c.ReversalEntryOf(w).ReversalForm.set_String(c.Ws("en"), $"{w.Case} reversal by {by}"), null),
        new("reversal-added", "R+", (c, w, _, by) => w.AddReversalEntry(c, $"new reversal by {by}", Part.S0), null),
        new("reversal-deleted", "R-", (c, w, _, _) => c.ReversalEntryOf(w).Delete(), null),
        new("reversal-to-other-sense", "R.senses", (c, w, _, _) =>
        {
            var senses = c.ReversalEntryOf(w).SensesRS;
            senses.RemoveAt(0);
            senses.Add(c.SenseOf(w, Part.S2));
        }, null),
    ];

    // "l" is somebody who does in FieldWorks what the FwLite user does, for comparison
    private static int Number(string by) => by switch { "x" => 1, "y" => 2, _ => 3 };

    private static Part NewSense(string by) => by switch { "x" => Part.NewSenseX, "y" => Part.NewSenseY, _ => Part.NewSenseL };

    private static Part NewExample(string by) => by switch { "x" => Part.NewExampleX, "y" => Part.NewExampleY, _ => Part.NewExampleL };

    private static Part NewPicture(string by) => by switch { "x" => Part.NewPictureX, "y" => Part.NewPictureY, _ => Part.NewPictureL };

    private static string NewPictureFile(LcmCache cache, SharedWord word, string by) => cache.AddFile(word, CmFolderTags.LocalPictures, $"new by {by}.png", $"picture by {by}");

    private static void AddPicture(LcmCache cache, SharedWord word, string by) =>
        cache.AddPicture(word, NewPicture(by), Part.S0, NewPictureFile(cache, word, by), $"new caption by {by}");

    /// <summary>Whether the text or recording that <paramref name="by"/> gave the main form is in the lexeme form or an allomorph</summary>
    public static bool IsInAForm(LcmCache cache, SharedWord word, string by)
    {
        var entry = cache.WordOf(word, Part.M);
        return entry.AlternateFormsOS.Prepend(entry.LexemeFormOA).Any(form =>
        {
            if (form.Form.get_String(cache.Ws("seh")).Text == $"{word.Case} main by {by}") return true;
            var recording = form.Form.get_String(cache.Ws(SharedWord.Audio)).Text;
            var path = string.IsNullOrEmpty(recording) ? null : cache.PathOf(SharedWord.Recordings, recording);
            return File.Exists(path) && File.ReadAllText(path) == $"recording by {by}";
        });
    }

    private static string NewRecording(LcmCache cache, SharedWord word, string by) =>
        Path.GetFileName(cache.AddFile(word, SharedWord.Recordings, $"new by {by}.wav", $"recording by {by}"));

    // Its name is that of the FieldWorks user's
    private static Task<MediaUri> SavePicture(IMiniLcmApi api, SharedWord word) => Save(api, word, "new by x.png", $"picture by {L}", "image/png");

    private static async Task<string> SaveRecording(IMiniLcmApi api, SharedWord word) => (await Save(api, word, "new by x.wav", $"recording by {L}", "audio/wav")).ToString();

    private static async Task<MediaUri> Save(IMiniLcmApi api, SharedWord word, string name, string content, string type)
    {
        var saved = await api.SaveFile(new MemoryStream(Encoding.UTF8.GetBytes(content)), new LcmFileMetadata(word.FileName(name), type));
        return saved.MediaUri ?? throw new InvalidOperationException($"{name} wasn't saved: {saved.ErrorMessage}");
    }

    private static async Task AddPicture(IMiniLcmApi api, SharedWord word, BetweenPosition between) => await api.CreatePicture(word[Part.M], word[Part.S0],
        new Picture { Id = word[Part.NewPictureL], MediaUri = await SavePicture(api, word), Caption = { ["en"] = Text($"new caption by {L}") } }, between);

    private static async Task EditPicture(IMiniLcmApi api, SharedWord word, Part part, Func<Picture, Task> edit)
    {
        var before = (await Word(api, word, Part.M)).Senses.Single(s => s.Id == word[Part.S0]).Pictures.Single(p => p.Id == word[part]);
        var after = before.Copy();
        await edit(after);
        await api.UpdatePicture(word[Part.M], word[Part.S0], before, after);
    }

    private static void AddSense(LcmCache cache, SharedWord word, Part part, ICmObject owner, string gloss)
    {
        var factory = cache.ServiceLocator.GetInstance<ILexSenseFactory>();
        var sense = owner is ILexEntry entry ? factory.Create(word[part], entry) : factory.Create(word[part], (ILexSense)owner);
        sense.Gloss.set_String(cache.Ws("en"), gloss);
    }

    private static RichString Text(string text) => new(text, "en");

    private static async Task<Entry> Word(IMiniLcmApi api, SharedWord word, Part part) => (await api.GetEntry(word[part]))!;

    private static Task EditWord(IMiniLcmApi api, SharedWord word, Part part, Action<Entry> edit) => EditWord(api, word, part, entry =>
    {
        edit(entry);
        return Task.CompletedTask;
    });

    private static async Task EditWord(IMiniLcmApi api, SharedWord word, Part part, Func<Entry, Task> edit)
    {
        var before = await Word(api, word, part);
        var after = before.Copy();
        await edit(after);
        await api.UpdateEntry(before, after);
    }

    private static Task EditSense(IMiniLcmApi api, SharedWord word, Part part, Action<Sense> edit) => EditWord(api, word, Part.M, e => edit(e.Senses.Single(s => s.Id == word[part])));

    private static Task EditExample(IMiniLcmApi api, SharedWord word, Action<ExampleSentence> edit) => EditSense(api, word, Part.S0, s => edit(s.ExampleSentences.Single(x => x.Id == word[Part.X0])));

    private static async Task Merge(IMiniLcmApi api, SharedWord word, Part source, Part target)
    {
        var into = await Word(api, word, target);
        await api.MergeEntries(await Word(api, word, source), into, into.Copy());
    }
}
