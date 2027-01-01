using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Simulator;

/// <summary>Finds damage to anything in the files that nobody edited. The oracle only sees the values that <see cref="FinalState"/> reads.</summary>
public static class UntouchedData
{
    // Chorus also changes it in entries that it merges and nobody edited
    private const string DateModified = "DateModified";
    private const string GrammaticalInfo = "MorphoSyntaxAnalyses";

    // What FLEx Bridge splits the .fwdata file into for Mercurial. The .fwdata file made from them is compared, and conflict notes have tests of their own.
    private static readonly string[] SplitFwData = ["Anthropology/", "General/", "Linguistics/", "Other/", "Scripture/", "FLExProject."];

    /// <param name="copies">What Chorus made of a sense that is in two entries now, see <see cref="DoubledSenses"/></param>
    public static IReadOnlyList<Finding> FindDamage(RawProject before, RawProject result, EditLog log, IReadOnlySet<string> copies)
    {
        var edited = log.Edits.OfType<ValueEdit>().Select(edit => edit.Field).ToHashSet();
        var deleted = log.Edits.OfType<Deletion>().SelectMany(deletion => deletion.Contents.Append(deletion.Object)).ToHashSet();
        // A deleted object that is back has to be complete, so it is only skipped while it is gone
        var skipped = before.Objects.Values.Where(obj => deleted.Contains(NameOf(obj)) && !result.Objects.ContainsKey(obj.Id))
            .SelectMany(before.WithOwned).Select(obj => obj.Id).ToHashSet();
        // What was in a merged entry is in the other one now, for example its form as an allomorph. It has to be there, whole, and only the lists may differ.
        var mergedInto = log.Edits.OfType<Merge>().ToLookup(merge => merge.Into, merge => merge.Object);
        var movedAlong = before.Objects.Values.Where(obj => obj.OwnerId is not null && mergedInto.Any(m => m.Contains(NameOf(before.Objects[obj.OwnerId]))) && !obj.Class.EndsWith("Msa"))
            .Select(obj => obj.Id).ToHashSet();
        skipped.ExceptWith(movedAlong.SelectMany(id => before.WithOwned(before.Objects[id])).Select(obj => obj.Id));
        var withNewGrammaticalInfo = before.Objects.Values
            .Where(obj => obj.Class == "LexSense" && edited.Contains(new(NameOf(obj), FinalState.PartOfSpeech))).Select(obj => obj.OwnerId!).ToHashSet();
        // The oracle judges what was added. The entry's own list of senses then differs too.
        var created = log.Edits.OfType<Creation>().Select(creation => creation.Object).Concat(copies).ToHashSet();
        var added = result.Objects.Values.Where(obj => created.Contains(NameOf(obj))).ToArray();
        var withAddedSense = added.Select(obj => obj.OwnerId!).ToHashSet();
        // Nor does a list have what was deleted from it
        withAddedSense.UnionWith(before.Objects.Values.Where(obj => obj.OwnerId is not null && deleted.Contains(NameOf(obj))).Select(obj => obj.OwnerId!));
        var reordered = log.Edits.OfType<Reorder>().Select(reorder => reorder.List).ToHashSet();
        skipped.UnionWith(added.SelectMany(result.WithOwned).Select(obj => obj.Id));
        // The same goes for a sense that was moved, but not for what is in it
        var moved = edited.Where(field => field.Name == Field.Owner).Select(field => field.Object).Except(created).ToHashSet();
        withAddedSense.UnionWith(new[] { before, result }.SelectMany(project => project.Objects.Values).Where(obj => moved.Contains(NameOf(obj))).Select(obj => obj.OwnerId!));
        skipped.ExceptWith(result.Objects.Values.Where(obj => moved.Contains(NameOf(obj))).Select(obj => obj.Id));
        withNewGrammaticalInfo.UnionWith(withAddedSense);
        return RawComparison.FindDamage(WithoutEdits(before), WithoutEdits(result));

        RawProject WithoutEdits(RawProject project) => new(project.Objects.Values
            .Where(obj => !skipped.Contains(obj.Id) && !(obj.Class == RawProject.OtherFileClass && SplitFwData.Any(obj.Id.StartsWith)) && !(obj.Class.EndsWith("Msa") && withNewGrammaticalInfo.Contains(obj.OwnerId!)))
            .ToDictionary(obj => obj.Id, obj => obj with
            {
                // As an allomorph, the checks call a form something else than as the lexeme form
                Class = movedAlong.Contains(obj.Id) ? "(moved from a merged entry)" : obj.Class,
                OwnerId = moved.Contains(NameOf(obj)) || movedAlong.Contains(obj.Id) ? null : obj.OwnerId,
                Parts = obj.Parts.Where(part => !IsEdited(obj, part.Key)).ToDictionary(),
                OwnedObjects = obj.OwnedObjects.Where(owned => !(owned.Key is "Senses" or "Examples" && MayDiffer(obj)) && !(owned.Key == GrammaticalInfo && withNewGrammaticalInfo.Contains(obj.Id)) && !IsTakenOver(obj, owned.Key)).ToDictionary(),
            }));

        bool IsTakenOver(RawObject obj, string property) => property == "AlternateForms" && mergedInto.Contains(NameOf(obj));

        // The oracle judges the order of these too
        bool MayDiffer(RawObject owner) => withAddedSense.Contains(owner.Id) || reordered.Contains(NameOf(owner));

        bool IsEdited(RawObject obj, PropertyPart part) => part.Property switch
        {
            _ when IsTakenOver(obj, part.Property) => true,
            DateModified => true,
            GrammaticalInfo => withNewGrammaticalInfo.Contains(obj.Id),
            "Senses" or "Examples" when MayDiffer(obj) => true,
            FinalState.SemanticDomains => edited.Any(field => field.Object == NameOf(obj) && field.Name == FinalState.SemanticDomains),
            "MorphoSyntaxAnalysis" when moved.Contains(NameOf(obj)) => true,
            "MorphoSyntaxAnalysis" or "(part of speech)" => edited.Contains(new(NameOf(obj), FinalState.PartOfSpeech)),
            _ => edited.Contains(new(NameOf(obj), part.Property, part.WritingSystem)),
        };
    }

    private static string NameOf(RawObject obj) => Guid.TryParse(obj.Id, out var id) ? SimulatedProject.NameOf(obj.Class, id) : obj.Id;
}
