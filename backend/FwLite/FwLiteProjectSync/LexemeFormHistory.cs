using System.Text.Json;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Harmony;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;
using SystemTextJsonPatch.Operations;

namespace FwLiteProjectSync;

/// <summary>
/// Applies the changes of an entry's lexeme form again, each one to the form that it was meant for.
/// Which one that is follows from the last merge that the author had seen, and from the texts that were on their screen
/// (<see cref="LexemeFormEdit"/>). If more than one form is possible, the change counts for none and is only in the history.
/// Apps from before that note don't say it. Then it's the lexeme form at the time of the change.
/// </summary>
internal class LexemeFormHistory
{
    private const string LexemeFormPath = $"/{nameof(Entry.LexemeForm)}/";
    private const string MorphTypePath = $"/{nameof(Entry.MorphType)}";
    private const string DeletedAtPath = $"/{nameof(Entry.DeletedAt)}";

    private sealed class Form
    {
        public MultiString Texts { get; set; } = new();
        public MorphTypeKind MorphType { get; set; } = MorphTypeKind.Stem;
        /// <summary>All that anyone can have seen</summary>
        public List<MultiString> Shown { get; } = [];
    }

    private sealed record Replaced(string Path, Guid FormId, string Before, string After);

    private readonly LexemeFormPeriod[] _periods;
    private readonly Dictionary<Guid, Form> _forms;
    private readonly Guid _current;
    /// <summary>The paths whose value in Lite can be another one than the last that was meant for the current lexeme form</summary>
    private readonly HashSet<string> _overwritten = [];
    /// <summary>By merged entry: what its merge into this one changed here</summary>
    private readonly Dictionary<Guid, Replaced[]> _merged = [];

    private LexemeFormHistory(LexemeFormPeriod[] periods)
    {
        _periods = periods;
        _forms = periods.Select(p => p.FormId).Distinct().ToDictionary(id => id, _ => new Form());
        _current = periods[^1].FormId;
    }

    /// <returns>Null if a commit that a period starts with is missing</returns>
    public static async Task<LexemeFormHistory?> Read(CrdtMiniLcmApi crdt, Guid entryId, SwappedLexemeForm swapped, IEnumerable<(Commit Commit, IChange Change)> changes)
    {
        var periods = swapped.Periods;
        var all = changes.Select(c => (c.Commit, c.Change, Note: LexemeFormEdit.ReadFrom(c.Commit.Metadata, entryId))).ToArray();
        var commits = await crdt.GetCommits(periods.Select(p => p.FirstCommit).Concat(all.Select(c => c.Note?.Seen)).OfType<Guid>());
        if (periods.Any(p => p.FirstCommit is { } id && !commits.ContainsKey(id))) return null;

        var history = new LexemeFormHistory(periods);
        var isDeleted = true;
        foreach (var (commit, change, note) in all)
        {
            // The last merge that the author had seen. We never lack it, but if we do, it was before the change.
            var period = note is { Seen: null } ? 0 : PeriodAt(note is { Seen: { } seen } && commits.TryGetValue(seen, out var merge) ? merge : commit);
            switch (change)
            {
                case MergeChange<Entry> { EntityId: var mergedId, Edits: var edits } when mergedId != entryId:
                    history._merged[mergedId] = [.. EditsOf(edits).SelectMany(e => history.Apply(OperationsOf(e), period, note?.LexemeForm))];
                    break;
                case UndoMergeChange<Entry> undo when undo.EntityId != entryId:
                    history.UndoMerge(undo, EditsOf(undo.Edits).SelectMany(OperationsOf), period, note?.LexemeForm);
                    break;
                // A merge that did nothing isn't told apart, but then nobody restores the word either
                case DeleteChange<Entry> or MergeChange<Entry>:
                    isDeleted = true;
                    break;
                case UndoMergeChange<Entry>:
                    isDeleted = false;
                    break;
                // Also restores a deleted word, with the form that the device had
                case CreateEntryChange create when isDeleted:
                    isDeleted = false;
                    history.Create(create, period);
                    break;
                case JsonPatchChange<Entry> patch when patch.PatchDocument.Operations.Any(o => o.Path == DeletedAtPath):
                    isDeleted = false;
                    break;
                case JsonPatchChange<Entry> patch when swapped.Restored.Contains(commit.Id):
                    history._overwritten.UnionWith(OperationsOf(patch.PatchDocument).Select(o => o.Path!));
                    break;
                case JsonPatchChange<Entry> patch:
                    history.Apply(OperationsOf(patch.PatchDocument), period, note?.LexemeForm);
                    break;
            }
        }
        return history;

        IEnumerable<JsonPatchDocument<Entry>> EditsOf(IChange[]? edits) => (edits ?? []).OfType<JsonPatchChange<Entry>>().Where(e => e.EntityId == entryId).Select(e => e.PatchDocument);

        int PeriodAt(Commit commit) => Array.FindLastIndex(periods, p => p.FirstCommit is not { } id || commit >= commits[id]);
    }

    public MultiString LexemeForm(Guid formId) => _forms[formId].Texts;
    public MorphTypeKind MorphType(Guid formId) => _forms[formId].MorphType;

    /// <returns>Null if that is what Lite has</returns>
    public (MultiString, MorphTypeKind)? WithoutChangesOfOtherForms(Entry lite)
    {
        var form = _forms[_current];
        var lexemeForm = lite.LexemeForm.Copy();
        foreach (var path in _overwritten.Where(o => o != MorphTypePath))
        {
            var ws = path[LexemeFormPath.Length..];
            if (form.Texts[ws] == "") lexemeForm.Values.Remove(ws);
            else lexemeForm[ws] = form.Texts[ws];
        }
        var morphType = _overwritten.Contains(MorphTypePath) ? form.MorphType : lite.MorphType;
        return morphType == lite.MorphType && AreEqual(lexemeForm, lite.LexemeForm) ? null : (lexemeForm, morphType);
    }

    private void Create(CreateEntryChange create, int period)
    {
        var texts = create.LexemeForm ?? new();
        var targets = texts.Values.Where(t => t.Value != "").ToDictionary(t => t.Key, t => FindForm(period, texts, t.Key.Code));
        Guid?[] formIds = targets.Count == 0 ? [_periods[period].FormId] : [.. targets.Values.Distinct()];

        _overwritten.Clear();
        if (formIds is not [var only] || only != _current)
        {
            _overwritten.UnionWith([MorphTypePath, .. texts.Values.Keys.Concat(_forms[_current].Texts.Values.Keys).Select(ws => LexemeFormPath + ws.Code)]);
        }
        if (formIds is [{ } formId])
        {
            _forms[formId].Texts = texts.Copy();
            _forms[formId].MorphType = create.MorphType ?? MorphTypeKind.Stem;
        }
        // The device showed texts of several forms, so it doesn't say which texts a form lacks
        else
        {
            foreach (var (ws, target) in targets)
            {
                if (target is { } id) _forms[id].Texts[ws] = texts[ws];
            }
        }
        AddShown(formIds);
    }

    /// <returns>What it replaced in which form</returns>
    private Replaced[] Apply(IEnumerable<Operation<Entry>> operations, int period, MultiString? shown)
    {
        List<Replaced> replaced = [];
        // Before any of the texts change
        var targets = operations.Select(o =>
        {
            var ws = o.Path == MorphTypePath ? null : o.Path![LexemeFormPath.Length..];
            return (Operation: o, Ws: ws, FormId: shown is null ? _periods[period].FormId : FindForm(period, shown, ws));
        }).ToArray();
        foreach (var (operation, ws, target) in targets)
        {
            if (target == _current) _overwritten.Remove(operation.Path!);
            else _overwritten.Add(operation.Path!);
            if (target is not { } formId) continue;
            var form = _forms[formId];
            var before = ValueOf(form, operation.Path!);
            if (ws is not null) form.Texts[ws] = operation.OperationType == OperationType.Remove ? "" : TextOf(operation.Value);
            // A newer app can have types that this version doesn't know
            else if (Enum.TryParse<MorphTypeKind>(operation.Value?.ToString(), out var morphType) && Enum.IsDefined(morphType)) form.MorphType = morphType;
            replaced.Add(new(operation.Path!, formId, before, ValueOf(form, operation.Path!)));
        }
        AddShown(targets.Select(t => t.FormId).Distinct());
        return [.. replaced];
    }

    /// <summary>
    /// The undo has what Lite showed before the merge, which can be another form than the one the merge changed: a swap that the author of the merge hadn't seen
    /// can be from before it, or one can have come since. So each form gets back what the merge took from it, also when the undo changes nothing in Lite.
    /// </summary>
    private void UndoMerge(UndoMergeChange<Entry> undo, IEnumerable<Operation<Entry>> operations, int period, MultiString? shown)
    {
        _merged.Remove(undo.EntityId, out var merged);
        merged ??= [];
        var others = operations.ToList();
        foreach (var (path, formId, before, after) in merged)
        {
            var form = _forms[formId];
            // Somebody can have changed it since
            var isReverted = AreEqual(ValueOf(form, path), after);
            if (isReverted && path == MorphTypePath) form.MorphType = Enum.Parse<MorphTypeKind>(before);
            else if (isReverted) form.Texts[path[LexemeFormPath.Length..]] = before;
            var changesLite = others.RemoveAll(o => o.Path == path) > 0;
            if (changesLite || (isReverted && formId == _current)) _overwritten.Add(path);
        }
        AddShown(merged.Select(m => (Guid?)m.FormId).Distinct());
        Apply(others, period, shown);
    }

    private static string ValueOf(Form form, string path) => path == MorphTypePath ? form.MorphType.ToString() : form.Texts[path[LexemeFormPath.Length..]];

    private void AddShown(IEnumerable<Guid?> formIds)
    {
        foreach (var form in formIds.OfType<Guid>().Select(id => _forms[id])) form.Shown.Add(form.Texts.Copy());
    }

    private static IEnumerable<Operation<Entry>> OperationsOf(JsonPatchDocument<Entry> patch) =>
        patch.Operations.Where(o => o.Path == MorphTypePath || o.Path?.StartsWith(LexemeFormPath, StringComparison.Ordinal) is true);

    /// <param name="period">The one of the last merge that the author had seen</param>
    /// <param name="ws">What was changed, null if that is the morph type</param>
    /// <returns>Null if that isn't certain</returns>
    private Guid? FindForm(int period, MultiString shown, string? ws)
    {
        // The author can't have seen a later form
        var formIds = _periods.Take(period + 1).Select(p => p.FormId).Distinct().ToArray();
        var newest = _periods[period].FormId;
        if (formIds.Length == 1 || shown.Values.Keys.Union(_forms[newest].Shown.SelectMany(s => s.Values.Keys)).All(key => HasShown(newest, key))) return newest;

        // An editor that was open when the swap arrived still shows an earlier form. And until the next merge sorts out
        // a late change of an earlier form, Lite shows it beside texts of another one.
        // An empty text can be from any form, so then the others tell, but it must fit the form.
        var isEmpty = ws is null || shown[ws] == "";
        WritingSystemId[] known = isEmpty ? [.. shown.Values.Where(t => t.Value != "").Select(t => t.Key)] : [ws!];
        return formIds.Where(id => known.All(key => HasShown(id, key))).ToArray() is [var only]
            && (ws is null || !isEmpty || _forms[only].Texts[ws] == "") ? only : null;

        bool HasShown(Guid formId, WritingSystemId key) => _forms[formId].Shown.Any(s => AreEqual(s[key], shown[key]));
    }

    private static string TextOf(object? value) => value switch
    {
        JsonElement { ValueKind: JsonValueKind.String } json => json.GetString()!,
        string text => text,
        _ => ""
    };

    // An empty text and none are the same
    public static bool AreEqual(MultiString a, MultiString b) => a.Values.Keys.Union(b.Values.Keys).All(ws => AreEqual(a[ws], b[ws]));

    // FieldWorks stores accents decomposed, but FW Lite has some that are composed
    public static bool AreEqual(string a, string b) => a == b || a.Normalize() == b.Normalize();
}
