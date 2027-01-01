using MiniLcm.Models;
using SyncChecks.Checks;
using static SyncChecks.Checks.FindingKind;
using static SyncChecks.Twins.TwinObjects;

namespace SyncChecks.Twins;

/// <summary>What is still wrong. Each has a plan in <see cref="TwinPlans"/>, which says when it is fixed.</summary>
public static class TwinKnownFailures
{
    /// <param name="IsIt">Whether a random plan stopped at this fault. It looks for the cause, because other faults can give the same findings.</param>
    private sealed record Fault(string Plan, string Situation, Finding[] Findings, Func<TwinSituation, bool> IsIt);

    private static readonly Fault[] Faults =
    [
        new("Empty text after the last one", "A formatted text ends with a piece that has no text. FwLite stores that piece, FieldWorks leaves it out, so the next sync sees a difference.",
            [new(TwinsDiffer, "add e: Entries.Note")], s => s.Had("emptyspan")),
        new("Reference with an empty text", "ExampleSentenceValidator doesn't look at the reference, so FwLite stores an empty one. FieldWorks stores none.",
            [new(TwinsDiffer, "set reference: Entries.Senses.ExampleSentences.Reference")], s => s.Steps[^1].Contains("reference en") && s.Steps[^1].Contains("empty")),
        new("Non-breaking space at the end of a headword",
            "FwLite only trims spaces from the headword that a link shows (QueryLinkName), FieldWorks projects also non-breaking spaces and direction marks (LcmHelpers.WhitespaceChars).",
            [new(TwinsDiffer, "link e: Entries.ComplexForms.ComponentHeadword"), new(TwinsDiffer, "link e: Entries.Components.ComponentHeadword")], s => s.Had(" nbsp") || s.Had(" rtlmark")),
        new("Word without a morph type merged", "In FieldWorks a word without a morph type takes that of the word that is merged into it (MergeObject). In FwLite it stays without one until the next sync.",
            [new(TwinsDiffer, "merge e: Entries.MorphType")], s => s.Last is ["merge", _, "into", var target] && Word(s.Before, target)?.MorphType == MorphTypeKind.Unknown),
        new("Homographs, one without a morph type", "liblcm takes a word without a morph type for a homograph of an affix with the same form too. HomographGroup counts it as a stem, so it gives no numbers.",
            [new(TwinsDiffer, "add e: Entries.HomographNumber", 2)], IsHomographWithoutMorphType),
        new("Link that a merge dropped comes back",
            "A merge drops the link from a word to its own sense. FwLite only hides it (DroppedByMerge), and shows it again once the sense is in another word. In FieldWorks it is gone.",
            [new(TwinsDiffer, "move s: Entries.Components (count)"), new(TwinsDiffer, "move s: Entries.ComplexForms (count)")],
            s => s.Last is ["move", ['s', ..] sense, ..] && s.Had("merge ") && s.Had($"{sense} to e")),
        new("Semantic domain added twice", "AddSemanticDomainToSense stores a change even if the sense has the domain. What is shown stays right.",
            [new(WroteNothingNew, "put d alone: FwLite stores AddSemanticDomainChange")], s => s.Last is [TwinRun.Again]),
        new("Part of speech set twice", "SetSensePartOfSpeech stores a change even if the sense has it. What is shown stays right.",
            [new(WroteNothingNew, "set pos alone: FwLite stores SetPartOfSpeechChange")], s => s.Last is [TwinRun.Again]),
        new("Semantic domain taken off twice", "RemoveSemanticDomainFromSense stores a change even if the sense hasn't the domain. What is shown stays right.",
            [new(WroteNothingNew, "take d alone: FwLite stores RemoveSemanticDomainChange")], s => s.Last is [TwinRun.Again]),
        new("Caption with an empty text", "SenseValidator doesn't look at captions of pictures, so FwLite stores an empty one. FieldWorks stores none.",
            [new(TwinsDiffer, "add c: Entries.Senses.Pictures.Caption")], s => s.Steps[^1].Contains("caption") && s.Steps[^1].Contains("empty")),
        new("Name of only a space", "FwLite keeps the name of a list item that is only a space. FieldWorks loses it when the project is closed and opened.",
            [new(TwinsDiffer, "reopen: VariantTypes.Name"), new(TwinsDiffer, "reopen: PartsOfSpeech.Name")], s => s.Last is ["reopen"] && s.Had(" space")),
        new("Text of only a space", "FwLite and FieldWorks take a text that is only a space, and FieldWorks loses it when the project is closed and opened.",
            [new(LostOnSave, "reopen: e lexeme (missing)")], OnlySpacesLost),
        new("Custom texts merged", "Where both words have a text in a custom field, FieldWorks puts a space between the two, and FwLite a semicolon.",
            [new(TwinsDiffer, "merge e: Entries.CustomFields.Texts")], s => s.Last is ["merge", ..]),
        new("Complex form type added twice", "AddComplexFormType adds the type once more to FieldWorks's list (ComplexEntryTypesRS). The bridge shows it once, so nobody sees it in FwLite.",
            [new(BridgeDiffers, "put t alone: e types (changed)")], s => s.Last is [TwinRun.Again]),
        new("Complex form type taken off twice", "RemoveComplexFormType stores a change even if the word hasn't the type. What is shown stays right.",
            [new(WroteNothingNew, "take t alone: FwLite stores RemoveComplexFormTypeChange")], s => s.Last is [TwinRun.Again]),
        new("Word with an allomorph merged", "liblcm gives a word number 1 if an allomorph of the merged word has its form, without a number 2 anywhere. FwLite gives no number.",
            [new(TwinsDiffer, "merge e: Entries.HomographNumber")], s => s.Last is ["merge", ..] && s.Had("allomorph ")),
        new("Homographs after another default writing system", "When another vernacular writing system comes first, the words are numbered by other forms. The two sides don't do that at the same time.",
            [new(TwinsDiffer, "set morph: Entries.HomographNumber")], s => s.Had("ws ") && s.Had(" Vernacular")),
        new("Complex form type taken off and undone", "Types have no place to go back to, so it comes back as the last one. The word has all its types.",
            [new(NotUndone, "undo take t in FwLite: Entries.ComplexFormTypes (order)")], s => s.Last is [TwinRun.Undo]),
        new("Order of complex forms", "The complex forms of a sense, when one save links it to two. FwLite and FieldWorks show the same ones, in another order.",
            [new(TwinsDiffer, "together: Entries.ComplexForms.ComplexFormEntryId", 2), new(TwinsDiffer, "together: Entries.ComplexForms.ComplexFormHeadword", 2)], HaveSameComplexForms),
        new("Component twice after merges", "Two components of a word become one by merges, and FieldWorks then has it twice (ComponentLexemesRS). The bridge shows it once, so nobody sees it in FwLite.",
            [new(BridgeDiffers, "merge e: e components (changed)"), new(BridgeDiffers, "merge e: e types (changed)")], s => s.Last is ["merge", ..]),
        new("Former root undone", "A root becomes a stem with its first component. Saving it as it was sends the morph type before it takes the component away, so it is refused as a root with components.",
            [new(NotUndone, "undo link e: invalid")], s => s.Last is [TwinRun.Undo] && s.Before.Entries.Any(e => e.MorphType is MorphTypeKind.Root or MorphTypeKind.BoundRoot)),
        new("Writing system in both lists", "FieldWorks has one writing system for both lists, FwLite one for each, so a new abbreviation is only in one list until the next sync.",
            [new(TwinsDiffer, "ws rename: WritingSystems.Analysis.Abbreviation")], s => s.Last is ["ws", "rename", var ws, ..] && s.Flex.WritingSystems.Analysis.Any(w => w.WsId == ws) && s.Flex.WritingSystems.Vernacular.Any(w => w.WsId == ws)),
        new("Vernacular writing system in both lists", "The same, renamed in the other list.",
            [new(TwinsDiffer, "ws rename: WritingSystems.Vernacular.Abbreviation")], s => s.Last is ["ws", "rename", var ws, ..] && s.Flex.WritingSystems.Analysis.Any(w => w.WsId == ws) && s.Flex.WritingSystems.Vernacular.Any(w => w.WsId == ws)),
        new("Link placed twice", "A link that is there, sent again with its place behind another one, stores a new order although it is at that place.",
            [new(WroteNothingNew, "link s alone: FwLite stores SetOrderChange:ComplexFormComponent")], s => s.Steps[^2].Contains("with its place") && s.Before.Entries.Any(e => e.Components.Count > 1)),
        new("Order by relevance with a line break", "Not looked into: a word with a line break, or with a letter outside the first Unicode plane, has another rank on the two sides.",
            [new(TwinsDiffer, "find: the order, by relevance")], s => s.Steps[^1].Contains("by relevance") && (s.Had(" line") || s.Had(" astral"))),
        new("Homographs in another order after a merge", "A merge moves the word that stays to the end of its homographs in FieldWorks. In FwLite it keeps its number.",
            [new(TwinsDiffer, "merge e: Entries.HomographNumber", 2)], s => s.Last is ["merge", ..] && s.Flex.Entries.Select(e => e.HomographNumber).Order().SequenceEqual(s.FwLite.Entries.Select(e => e.HomographNumber).Order())),
        new("Link and its type undone", "Saving a word as it was before it became a complex form takes the type off first. RemoveComplexFormType puts \"unspecified\" in its place while there is a component, and that stays. The same happens when an earlier version is restored.",
            [new(NotUndone, "undo link e in FwLite: Entries.ComplexFormTypes (extra)")], s => s.Last is [TwinRun.Undo]),
        new("Homograph undone", "Saving a word as it was also sends its old homograph number. The other word with the form then gets none, so there is a 2 without a 1.",
            [new(NotUndone, "undo set lexeme in FwLite: Entries.HomographNumber")], s => s.Last is [TwinRun.Undo]),
        new("Homographs without text", "liblcm also numbers words without any text, if their text was taken away. FwLite doesn't.",
            [new(TwinsDiffer, "set lexeme patch: Entries.HomographNumber", 2)], HaveNoText),
        new("Publication added twice", "AddPublication stores a change even if the word has the publication. What is shown stays right.",
            [new(WroteNothingNew, "put b alone: FwLite stores AddPublicationChange")], s => s.Last is [TwinRun.Again]),
        new("Publication taken off twice", "RemovePublication stores a change even if the word hasn't the publication. What is shown stays right.",
            [new(WroteNothingNew, "take b alone: FwLite stores RemovePublicationChange")], s => s.Last is [TwinRun.Again]),
        new("Complex form types merged", "After a merge, LexEntryMerge puts the types of the word that is gone first, FwLite those of the one that stays. Both have all types.",
            [new(TwinsDiffer, "merge e: Entries.ComplexFormTypes (order)")], s => s.Last is ["merge", ..]),
    ];

    public static IReadOnlyList<KnownFailure> All { get; } =
    [
        .. Faults.SelectMany(fault => fault.Findings.Select(f =>
            new KnownFailure(f.Kind, f.Subject, KnownFailure.NoIssueFound, fault.Situation) { Scenarios = new Dictionary<string, int> { [fault.Plan] = f.Count } })),
    ];

    /// <summary>The fault that explains all findings of a random plan, which stops at the first difference</summary>
    public static string? Cause(IReadOnlyList<Finding> findings, TwinSituation situation) =>
        Faults.FirstOrDefault(fault => findings.All(f => fault.Findings.Any(known => IsSame(f, known, situation))) && fault.IsIt(situation))?.Plan;

    // What is stored without need is one fault for each kind of step. A difference can show up after another kind of step with the same cause, which IsIt looks for.
    private static bool IsSame(Finding finding, Finding known, TwinSituation situation) => finding.Kind == known.Kind
        && (finding.Kind == LostOnSave || (finding.Kind == WroteNothingNew ? finding.Subject == known.Subject : WithoutStep(finding.Subject) == WithoutStep(known.Subject)));

    private static string WithoutStep(string subject) => subject[(subject.IndexOf(": ", StringComparison.Ordinal) + 2)..];

    private static bool HaveNoText(TwinSituation s)
    {
        var others = s.FwLite.Entries.ToDictionary(e => e.Id, e => e.HomographNumber);
        return s.Flex.Entries.Where(e => others.GetValueOrDefault(e.Id) != e.HomographNumber)
            .All(e => string.IsNullOrWhiteSpace(e.LexemeForm["seh"]) && string.IsNullOrWhiteSpace(e.CitationForm["seh"]));
    }

    private static bool OnlySpacesLost(TwinSituation s)
    {
        var (before, after) = (TwinFacts.Of(s.Before.Entries, plain: true), TwinFacts.Of(s.Flex.Entries, plain: true));
        return s.Last is ["reopen"] && before.All(f => string.IsNullOrWhiteSpace(f.Value) || after.GetValueOrDefault(f.Key) == f.Value);
    }

    private static bool HaveSameComplexForms(TwinSituation s)
    {
        return Links(s.Flex).SetEquals(Links(s.FwLite));

        static HashSet<(Guid, Guid, Guid?, Guid)> Links(ProjectSnapshot shown) =>
            [.. shown.Entries.SelectMany(e => e.ComplexForms.Select(c => (e.Id, c.ComponentEntryId, c.ComponentSenseId, c.ComplexFormEntryId)))];
    }

    private static Entry? Word(ProjectSnapshot shown, string name) => shown.Entries.SingleOrDefault(e => e.Id == Id(name));

    /// <summary>Only words with the form of one without a morph type may have another number.</summary>
    private static bool IsHomographWithoutMorphType(TwinSituation s)
    {
        var others = s.FwLite.Entries.ToDictionary(e => e.Id, e => e.HomographNumber);
        var forms = s.Flex.Entries.Where(e => e.MorphType == MorphTypeKind.Unknown).Select(Form).ToHashSet();
        return s.Flex.Entries.Where(e => others.GetValueOrDefault(e.Id) != e.HomographNumber).All(e => forms.Contains(Form(e)));

        static string Form(Entry entry) => (entry.CitationForm["seh"] is { Length: > 0 } citation ? citation : entry.LexemeForm["seh"]).Trim();
    }
}
