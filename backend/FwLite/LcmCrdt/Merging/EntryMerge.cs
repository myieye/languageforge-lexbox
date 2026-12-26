using System.Globalization;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Objects;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;

namespace LcmCrdt.Merging;

/// <summary>Entries with all that points at them or their senses, also the links that the app hides</summary>
public record EntryContents(
    Entry[] Entries,
    Sense[] Senses,
    ExampleSentence[] Examples,
    ComplexFormComponent[] Components,
    Variant[] Variants,
    CommentThread[] Threads);

/// <summary>
/// The changes that merge entries or senses, for one commit: <see cref="TakeMergedChange{T}"/> only works in the commit of its merge.
/// They move everything their author knows, because <see cref="MergeChange{T}"/> does nothing while something still points at the merged one.
/// A link between the two goes, except a variant link to a sense that comes: it stays and isn't shown, as when a sense moves there.
/// </summary>
public class EntryMerge
{
    private readonly EntryContents _contents;
    private readonly List<IChange> _changes = [];
    private readonly Dictionary<Guid, Guid> _entryOfSense;
    /// <summary>as they are after the changes so far, without those that were dropped</summary>
    private readonly List<Variant> _variants;

    private EntryMerge(EntryContents contents)
    {
        _contents = contents;
        _entryOfSense = contents.Senses.ToDictionary(s => s.Id, s => s.EntryId);
        _variants = [.. contents.Variants.Select(v => v.Copy())];
    }

    /// <param name="combinedSenses">senses of the two entries, and the sense each becomes part of</param>
    public static IChange[] MergeEntries(EntryContents contents, Guid sourceId, Guid targetId, IReadOnlyDictionary<Guid, Guid>? combinedSenses = null)
    {
        var merge = new EntryMerge(contents);
        // All are moved, so that a sense is with the target also when somebody's later addition keeps it from being combined
        var order = MaxOrder(contents.Senses.Where(s => s.EntryId == targetId));
        foreach (var sense in contents.Senses.Where(s => s.EntryId == sourceId).OrderBy(s => s.Order).ThenBy(s => s.Id))
        {
            merge._changes.Add(new RepointChange<Sense>(sense.Id, sourceId, targetId, ++order));
            merge._entryOfSense[sense.Id] = targetId;
        }
        foreach (var sense in InOrder(contents.Senses, sourceId))
        {
            if (combinedSenses?.TryGetValue(sense.Id, out var intoId) is true) merge.Combine(sense.Id, intoId);
        }
        merge.RepointLinksAndComments(sourceId, targetId);
        merge._changes.AddRange([new MergeChange<Entry>(sourceId, targetId), new TakeMergedChange<Entry>(targetId, sourceId)]);
        return [.. merge._changes];
    }

    /// <summary>Those of the target first</summary>
    internal static IEnumerable<Sense> InOrder(IEnumerable<Sense> senses, Guid sourceId) =>
        senses.OrderBy(s => s.EntryId == sourceId).ThenBy(s => s.Order).ThenBy(s => s.Id);

    public static IChange[] CombineSenses(EntryContents contents, Guid senseId, Guid intoId)
    {
        var merge = new EntryMerge(contents);
        merge.Combine(senseId, intoId);
        return [.. merge._changes];
    }

    private void Combine(Guid senseId, Guid intoId)
    {
        var order = MaxOrder(_contents.Examples.Where(e => e.SenseId == intoId));
        // Another sense may have been combined into the same one before
        order = Math.Max(order, MaxOrder(_changes.OfType<RepointChange<ExampleSentence>>().Where(c => c.IntoId == intoId).Select(c => c.Order ?? 0)));
        foreach (var example in _contents.Examples.Where(e => e.SenseId == senseId).OrderBy(e => e.Order).ThenBy(e => e.Id))
            _changes.Add(new RepointChange<ExampleSentence>(example.Id, senseId, intoId, ++order));
        RepointLinksAndComments(senseId, intoId);
        _changes.AddRange([new MergeChange<Sense>(senseId, intoId), new TakeMergedChange<Sense>(intoId, senseId)]);
    }

    private void RepointLinksAndComments(Guid fromId, Guid intoId)
    {
        var order = MaxOrder(_contents.Components.Where(c => c.ComplexFormEntryId == intoId));
        foreach (var component in _contents.Components.OrderBy(c => c.Order).ThenBy(c => c.Id))
        {
            if (component.ComplexFormEntryId == fromId) _changes.Add(new RepointChange<ComplexFormComponent>(component.Id, fromId, intoId, ++order));
            else if (component.ComponentEntryId == fromId || component.ComponentSenseId == fromId)
                _changes.Add(new RepointChange<ComplexFormComponent>(component.Id, fromId, intoId));
        }
        foreach (var variant in _variants.Where(v => v.VariantEntryId == fromId || v.Ends().TargetId == fromId).OrderBy(v => v.Id).ToArray())
            RepointVariant(variant, fromId, intoId);
        foreach (var thread in _contents.Threads.Where(t => t.SubjectId == fromId))
            _changes.Add(new RepointChange<CommentThread>(thread.Id, fromId, intoId));
    }

    /// <summary>The change drops a link that would repeat another one. That one gets its types and comment.</summary>
    private void RepointVariant(Variant variant, Guid fromId, Guid intoId)
    {
        _changes.Add(new RepointChange<Variant>(variant.Id, fromId, intoId));
        _variants.Remove(variant);
        variant.Repoint(fromId, intoId);
        var mainEntryId = variant.MainSenseId is { } senseId ? _entryOfSense.GetValueOrDefault(senseId) : variant.MainEntryId;
        if (mainEntryId == variant.VariantEntryId) return;
        if (_variants.FirstOrDefault(v => v.Ends() == variant.Ends()) is not { } other)
        {
            _variants.Add(variant);
            return;
        }
        var before = other.Copy();
        foreach (var type in variant.Types.Where(type => other.Types.All(t => t.Id != type.Id)))
        {
            other.Types.Add(type);
            _changes.Add(new AddVariantTypeChange(other.Id, type.Id));
        }
        other.Comment = Join(other.Comment, variant.Comment);
        if (VariantSync.VariantDiffToUpdate(before, other) is { } update) _changes.Add(new JsonPatchChange<Variant>(other.Id, update.Patch));
    }

    public static IEnumerable<IChange> Edits(Entry before, Entry after) =>
        EntrySync.EntryDiffToUpdate(before, after)?.Patch.ToChanges(before.Id) ?? [];

    public static IEnumerable<IChange> Edits(Sense before, Sense after)
    {
        foreach (var change in SenseSync.SenseDiffToUpdate(before, after)?.Patch.ToChanges(before.Id) ?? []) yield return change;
        if (before.PartOfSpeechId != after.PartOfSpeechId) yield return new SetPartOfSpeechChange(before.Id, after.PartOfSpeechId);
    }

    private const string Separator = "; ";

    /// <summary>Of two recordings the own one stays, because the text is the name of the file</summary>
    public static RichMultiString Join(RichMultiString own, RichMultiString other)
    {
        var joined = own.Copy();
        foreach (var (ws, text) in other)
        {
            if (text.IsEmpty) continue;
            if (!joined.TryGetValue(ws, out var ownText) || ownText.IsEmpty) joined[ws] = text;
            else if (!ws.IsAudio && !IsRecording(text) && !HasPart(ownText.GetPlainText(), text.GetPlainText()))
                joined[ws] = new RichString([.. ownText.Spans, new RichSpan { Text = Separator, Ws = ownText.Spans[^1].Ws }, .. text.Spans]);
        }
        return joined;
    }

    /// <summary>With more spans it is a text about one, see UnresolvedMedia</summary>
    public static bool IsRecording(RichString text) => text.Spans is [{ Ws.IsAudio: true }];

    private static bool HasPart(string text, string part) => $"{Separator}{text}{Separator}".Contains($"{Separator}{part}{Separator}");

    /// <summary>However the user joined them. "cat" isn't in "cats"</summary>
    public static bool HasWords(string text, string words)
    {
        for (var i = text.IndexOf(words, StringComparison.Ordinal); i >= 0; i = text.IndexOf(words, i + 1, StringComparison.Ordinal))
        {
            var end = i + words.Length;
            if ((i == 0 || !IsInWord(text[i - 1])) && (end == text.Length || !IsInWord(text[end]))) return true;
        }
        return false;

        static bool IsInWord(char c) => char.IsLetterOrDigit(c) || char.IsSurrogate(c)
            || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
    }

    private static double MaxOrder(IEnumerable<IOrderableNoId> items) => MaxOrder(items.Select(i => i.Order));
    private static double MaxOrder(IEnumerable<double> orders) => orders.DefaultIfEmpty().Max();
}
