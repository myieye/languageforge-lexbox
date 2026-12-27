using System.Text.Json;
using LcmCrdt;
using LcmCrdt.Changes;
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
/// Which one that is follows from the last merge that the author had seen, and from the text that was on their screen
/// (<see cref="LexemeFormEdit"/>). Apps from before that note don't say it. Then it's the lexeme form at the time of the change.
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

    private readonly LexemeFormPeriod[] _periods;
    private readonly Dictionary<Guid, Form> _forms;
    private readonly Guid _current;
    /// <summary>The paths whose value in Lite can be another one than the last that was meant for the current lexeme form</summary>
    private readonly HashSet<string> _overwritten = [];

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
            // The last merge that the author had seen. Ours never lacks it, but if it does, only the text can tell.
            var period = note is null ? PeriodAt(commit)
                : note.Value.Seen is not { } seen ? 0
                : commits.TryGetValue(seen, out var seenCommit) ? PeriodAt(seenCommit) : periods.Length - 1;
            switch (change)
            {
                // A merge that did nothing isn't told apart, but then nobody restores the word either
                case DeleteChange<Entry> or MergeChange<Entry>:
                    isDeleted = true;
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
                    history.Apply(patch.PatchDocument, period, note?.LexemeForm);
                    break;
            }
        }
        return history;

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
        Guid[] formIds = targets.Count == 0 ? [_periods[period].FormId] : [.. targets.Values.Distinct()];

        _overwritten.Clear();
        if (formIds is not [var only] || only != _current)
        {
            _overwritten.UnionWith([MorphTypePath, .. texts.Values.Keys.Concat(_forms[_current].Texts.Values.Keys).Select(ws => LexemeFormPath + ws.Code)]);
        }
        if (formIds is [var formId])
        {
            _forms[formId].Texts = texts.Copy();
            _forms[formId].MorphType = create.MorphType ?? MorphTypeKind.Stem;
        }
        // The device showed texts of several forms, so it doesn't say which texts a form lacks
        else
        {
            foreach (var (ws, target) in targets) _forms[target].Texts[ws] = texts[ws];
        }
        foreach (var id in formIds) _forms[id].Shown.Add(_forms[id].Texts.Copy());
    }

    private void Apply(JsonPatchDocument<Entry> patch, int period, MultiString? shown)
    {
        // Before any of the texts change
        var targets = OperationsOf(patch).Select(o =>
        {
            var ws = o.Path == MorphTypePath ? null : o.Path![LexemeFormPath.Length..];
            return (Operation: o, Ws: ws, FormId: shown is null ? _periods[period].FormId : FindForm(period, shown, ws));
        }).ToArray();
        foreach (var (operation, ws, target) in targets)
        {
            if (target == _current) _overwritten.Remove(operation.Path!);
            else _overwritten.Add(operation.Path!);
            var form = _forms[target];
            if (ws is not null) form.Texts[ws] = operation.OperationType == OperationType.Remove ? "" : TextOf(operation.Value);
            // A newer app can have types that this version doesn't know
            else if (Enum.TryParse<MorphTypeKind>(operation.Value?.ToString(), out var morphType) && Enum.IsDefined(morphType)) form.MorphType = morphType;
        }
        foreach (var target in targets.Select(t => t.FormId).Distinct()) _forms[target].Shown.Add(_forms[target].Texts.Copy());
    }

    private static IEnumerable<Operation<Entry>> OperationsOf(JsonPatchDocument<Entry> patch) =>
        patch.Operations.Where(o => o.Path == MorphTypePath || o.Path?.StartsWith(LexemeFormPath, StringComparison.Ordinal) is true);

    /// <param name="period">The one of the last merge that the author had seen</param>
    /// <param name="ws">What was changed, if that is one text</param>
    private Guid FindForm(int period, MultiString shown, string? ws)
    {
        // An editor that was open when the swap arrived still shows an earlier form. The author can't have seen a later one.
        var formIds = _periods.Take(period + 1).Reverse().Select(p => p.FormId).ToArray();
        return Find(s => AreEqual(s, shown))
            // Lite can show texts of several forms, until the next merge sorts out a late change of an earlier one
            ?? (ws is null ? null : Find(s => AreEqual(s[ws], shown[ws])))
            ?? formIds[0];

        Guid? Find(Func<MultiString, bool> matches) =>
            formIds.Where(id => _forms[id].Shown.Any(matches)).Select(id => (Guid?)id).FirstOrDefault();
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
