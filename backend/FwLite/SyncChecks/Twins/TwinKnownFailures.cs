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
        new("Homographs, one without a morph type", "liblcm takes a word without a morph type for a homograph of an affix with the same form too. HomographGroup counts it as a stem, so it gives no numbers.",
            [new(TwinsDiffer, "add e: Entries.HomographNumber", 2)], IsHomographWithoutMorphType),
        new("Link that a merge dropped comes back",
            "A merge drops the link from a word to its own sense. FwLite only hides it (DroppedByMerge), and shows it again once the sense is in another word. In FieldWorks it is gone.",
            [new(TwinsDiffer, "move s: Entries.Components (count)"), new(TwinsDiffer, "move s: Entries.ComplexForms (count)")],
            s => s.Last is ["move", ['s', ..] sense, ..] && s.Had("merge ") && s.Had($"{sense} to e")),
        new("Variant link that a merge dropped comes back", "The same for a variant of a sense that became part of an own one.",
            [new(TwinsDiffer, "move s: Entries.VariantOf (count)"), new(TwinsDiffer, "move s: Entries.Variants (count)")],
            s => s.Last is ["move", ['s', ..], ..] && s.Had("merge ") && s.Had("variant ")),
        new("Examples of three combined senses", "Only the order. FieldWorks has the examples in the order in which the senses were combined, FwLite has those of the second one first. The cause isn't known, and MergeChange can't be changed without a model version.",
            [new(TwinsDiffer, "merge e combined: Entries.Senses.ExampleSentences (order)")], s => s.Steps[^1].Split(", combine ").Length > 2),
        new("Semantic domain added twice", "AddSemanticDomainToSense stores a change even if the sense has the domain. What is shown stays right.",
            [new(WroteNothingNew, "put d alone: FwLite stores AddSemanticDomainChange")], s => s.Last is [TwinRun.Again]),
        new("Part of speech set twice", "SetSensePartOfSpeech stores a change even if the sense has it. What is shown stays right.",
            [new(WroteNothingNew, "set pos alone: FwLite stores SetPartOfSpeechChange")], s => s.Last is [TwinRun.Again]),
        new("Semantic domain taken off twice", "RemoveSemanticDomainFromSense stores a change even if the sense hasn't the domain. What is shown stays right.",
            [new(WroteNothingNew, "take d alone: FwLite stores RemoveSemanticDomainChange")], s => s.Last is [TwinRun.Again]),
        new("Complex form type added twice", "AddComplexFormType stores a change even if the word has the type. What is shown stays right.",
            [new(WroteNothingNew, "put t alone: FwLite stores AddComplexFormTypeChange")], s => s.Last is [TwinRun.Again]),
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
        new("Writing system in both lists", "FieldWorks has one writing system for both lists, FwLite one for each, so a new abbreviation is only in one list until the next sync.",
            [new(TwinsDiffer, "ws rename: WritingSystems.Analysis.Abbreviation")], s => s.Last is ["ws", "rename", var ws, ..] && s.Flex.WritingSystems.Analysis.Any(w => w.WsId == ws) && s.Flex.WritingSystems.Vernacular.Any(w => w.WsId == ws)),
        new("Vernacular writing system in both lists", "The same, renamed in the other list.",
            [new(TwinsDiffer, "ws rename: WritingSystems.Vernacular.Abbreviation")], s => s.Last is ["ws", "rename", var ws, ..] && s.Flex.WritingSystems.Analysis.Any(w => w.WsId == ws) && s.Flex.WritingSystems.Vernacular.Any(w => w.WsId == ws)),
        new("Link placed twice", "A link that is there, sent again with its place behind another one, stores a new order although it is at that place.",
            [new(WroteNothingNew, "link s alone: FwLite stores SetOrderChange:ComplexFormComponent")], s => s.Steps[^2].Contains("with its place") && s.Before.Entries.Any(e => e.Components.Count > 1)),
        new("First homograph undone", "A word that gets its old headword back is the last of its homographs, and the other one is the first by now. FieldWorks corrects the numbers of both when one is written.",
            [new(NotUndone, "undo set lexeme in FwLite: Entries.HomographNumber", 2)],
            s => s.Last is [TwinRun.Undo] && s.Before.Entries.Select(e => e.HomographNumber).Order().SequenceEqual(s.FwLite.Entries.Select(e => e.HomographNumber).Order())),
        new("Type beside unspecified undone", "Meant. The first real type takes the place of \"unspecified\", which only stood beside another one because of a merge.",
            [new(NotUndone, "undo take t in FwLite: Entries.ComplexFormTypes (missing)")],
            s => s.Last is [TwinRun.Undo] && s.Had("merge ") && s.Before.Entries.Any(e => e.ComplexFormTypes.Count > 1 && e.ComplexFormTypes.Any(t => t.Id == MiniLcm.Wrappers.MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId))),
        new("Type without components merged", "Small. MergeObject deletes the list of the word that stays if it has no components, and LexEntryMerge adds its types again, after those of the other word. Both have all types.",
            [new(TwinsDiffer, "merge e: Entries.ComplexFormTypes (order)")],
            s => s.Last is ["merge", _, "into", var target] && s.Before.Entries.Any(e => e.Id == Id(target) && e is { Components: [], ComplexFormTypes.Count: > 0 })),
        new("Component after a merge of two complex forms", "Small. In FieldWorks the components of the two words stay in two lists, and one that is added without a place goes to the end of the first. Here it is the last of all.",
            [new(TwinsDiffer, "link e alone: Entries.Components.ComponentEntryId", 2)],
            s => s.Had("merge ") && s.Last is ["link", ..] && Components(s.Flex).SetEquals(Components(s.FwLite))),
        new("Homograph merged into a word without text", "Small. The word that stays gets its first headword. It is then the last of its homographs, but in FieldWorks the first if the other word had an allomorph of another order of morph types, such as a bound stem. The sync takes over FieldWorks' numbers.",
            [new(TwinsDiffer, "merge e: Entries.HomographNumber", 2)],
            // A merge makes allomorphs too
            s => s.Last is ["merge", _, "into", var target] && (s.Had("allomorph ") || s.Steps.Count(step => step.StartsWith("merge ")) > 1)
                && s.Before.Entries.Any(e => e.Id == Id(target) && e.LexemeForm["seh"] + e.CitationForm["seh"] == "")
                && s.Flex.Entries.Select(e => e.HomographNumber).Order().SequenceEqual(s.FwLite.Entries.Select(e => e.HomographNumber).Order())),
        new("Undo of a merge after another default writing system", "As in \"Homographs after another default writing system\": the word that comes back has no text in the new one, so it gets no number again.",
            [new(NotUndone, "undo merge e in FwLite: Entries.HomographNumber")], s => s.Last is [TwinRun.Undo] && s.Had("ws ") && s.Had(" Vernacular")),
        new("Homograph through an allomorph", "liblcm compares the morph types of a word's allomorphs too (LexEntryRepository.CollectHomographs), and FwLite doesn't have those. So a stem and a bound stem with a stem as an allomorph are homographs there. The sync takes over FieldWorks' numbers.",
            [new(TwinsDiffer, "add e: Entries.HomographNumber", 2)], s => (s.Had("allomorph ") || s.Had("merge ")) && IsHomographOfOtherMorphType(s, _ => true)),
        new("Homograph of a circumfix", "The same: the two parts of a circumfix are its allomorphs, a prefix and a suffix.",
            [new(TwinsDiffer, "add e: Entries.HomographNumber", 2)], s => IsHomographOfOtherMorphType(s, type => type is MorphTypeKind.Circumfix)),
        new("Word with an allomorph from a merge, merged", "As in \"Word with an allomorph merged\": a merge keeps the other lexeme form as an allomorph.",
            [new(TwinsDiffer, "merge e: Entries.HomographNumber")], s => s.Last is ["merge", ..] && s.Steps.Count(step => step.StartsWith("merge ")) > 1),
        new("Link without a type undone", "Meant. A link that is made again makes an unspecified complex form, as FLEx does. Only an old project or an import has one without a type.",
            [new(NotUndone, "undo unlink e in FwLite: Entries.ComplexFormTypes (extra)")],
            s => s.Last is [TwinRun.Undo] && s.FwLite.Entries.Any(e => e.ComplexFormTypes is [var only] && only.Id == MiniLcm.Wrappers.MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId)),
        new("Reversal entry of a combined sense", "Meant. Reversal entries only go from FieldWorks to FwLite, which doesn't follow a merge of senses there. FieldWorks links the entry to the sense that stays, and the next sync brings that.",
            [new(TwinsDiffer, "merge e combined: ReversalEntries.SenseIds (count)")], s => s.Last is ["merge", ..] && s.Steps[^1].Contains(", combine ") && s.Had("reversal ")),
        new("Homographs without text", "liblcm also numbers words without any text, if their text was taken away. FwLite doesn't.",
            [new(TwinsDiffer, "set lexeme patch: Entries.HomographNumber", 2)], HaveNoText),
        new("Publication added twice", "AddPublication stores a change even if the word has the publication. What is shown stays right.",
            [new(WroteNothingNew, "put b alone: FwLite stores AddPublicationChange")], s => s.Last is [TwinRun.Again]),
        new("Publication taken off twice", "RemovePublication stores a change even if the word hasn't the publication. What is shown stays right.",
            [new(WroteNothingNew, "take b alone: FwLite stores RemovePublicationChange")], s => s.Last is [TwinRun.Again]),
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
        && (finding.Kind == WroteNothingNew ? finding.Subject == known.Subject : WithoutStep(finding.Subject) == WithoutStep(known.Subject));

    private static string WithoutStep(string subject) => subject[(subject.IndexOf(": ", StringComparison.Ordinal) + 2)..];

    private static bool HaveNoText(TwinSituation s)
    {
        var others = s.FwLite.Entries.ToDictionary(e => e.Id, e => e.HomographNumber);
        return s.Flex.Entries.Where(e => others.GetValueOrDefault(e.Id) != e.HomographNumber)
            .All(e => string.IsNullOrWhiteSpace(e.LexemeForm["seh"]) && string.IsNullOrWhiteSpace(e.CitationForm["seh"]));
    }

    private static HashSet<(Guid, Guid, Guid?)> Components(ProjectSnapshot shown) =>
        [.. shown.Entries.SelectMany(e => e.Components.Select(c => (e.Id, c.ComponentEntryId, c.ComponentSenseId)))];

    private static bool HaveSameComplexForms(TwinSituation s)
    {
        return Links(s.Flex).SetEquals(Links(s.FwLite));

        static HashSet<(Guid, Guid, Guid?, Guid)> Links(ProjectSnapshot shown) =>
            [.. shown.Entries.SelectMany(e => e.ComplexForms.Select(c => (e.Id, c.ComponentEntryId, c.ComponentSenseId, c.ComplexFormEntryId)))];
    }

    /// <summary>All words with another number have the same headword, and not all the same morph type</summary>
    private static bool IsHomographOfOtherMorphType(TwinSituation s, Func<MorphTypeKind, bool> isOneOfThem)
    {
        var others = s.FwLite.Entries.ToDictionary(e => e.Id, e => e.HomographNumber);
        var different = s.Flex.Entries.Where(e => others.GetValueOrDefault(e.Id) != e.HomographNumber).ToArray();
        return different.Select(Form).Distinct().Count() == 1 && different.Select(e => e.MorphType).Distinct().Count() > 1 && different.Any(e => isOneOfThem(e.MorphType));
    }

    private static string Form(Entry entry) => (entry.CitationForm["seh"] is { Length: > 0 } citation ? citation : entry.LexemeForm["seh"]).Trim();

    /// <summary>Only words with the form of one without a morph type may have another number.</summary>
    private static bool IsHomographWithoutMorphType(TwinSituation s)
    {
        var others = s.FwLite.Entries.ToDictionary(e => e.Id, e => e.HomographNumber);
        var forms = s.Flex.Entries.Where(e => e.MorphType == MorphTypeKind.Unknown).Select(Form).ToHashSet();
        return s.Flex.Entries.Where(e => others.GetValueOrDefault(e.Id) != e.HomographNumber).All(e => forms.Contains(Form(e)));
    }
}
