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

    private sealed class Form
    {
        public MultiString Texts { get; set; } = new();
        public MorphTypeKind MorphType { get; set; } = MorphTypeKind.Stem;
        /// <summary>All that anyone can have seen</summary>
        public List<MultiString> Shown { get; } = [];
    }

    private readonly Dictionary<Guid, Form> _forms;
    private readonly Guid _current;
    /// <summary>The paths whose value in Lite can be another one than the last that was meant for the current lexeme form</summary>
    private readonly HashSet<string> _overwritten = [];

    private LexemeFormHistory(LexemeFormPeriod[] periods)
    {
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
            var byTime = PeriodAt(commit);
            // The last merge that the author had seen. Ours never lacks it, but if it does, the time has to do.
            var bySeen = note is null ? byTime
                : note.Value.Seen is not { } seen ? periods[0]
                : commits.TryGetValue(seen, out var seenCommit) ? PeriodAt(seenCommit) : byTime;
            switch (change)
            {
                case DeleteChange<Entry>:
                    isDeleted = true;
                    break;
                // Also restores a deleted word, with the form that the device had
                case CreateEntryChange create when isDeleted:
                    isDeleted = false;
                    history.Create(create, bySeen.FormId);
                    break;
                case JsonPatchChange<Entry> patch when swapped.Restored.Contains(commit.Id):
                    history._overwritten.UnionWith(OperationsOf(patch.PatchDocument).Select(o => o.Path!));
                    break;
                case JsonPatchChange<Entry> patch:
                    history.Apply(patch.PatchDocument, bySeen.FormId, note?.LexemeForm);
                    break;
            }
        }
        return history;

        LexemeFormPeriod PeriodAt(Commit commit) => periods.Last(p => p.FirstCommit is not { } id || commit >= commits[id]);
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

    private void Create(CreateEntryChange create, Guid formId)
    {
        var texts = create.LexemeForm ?? new();
        formId = FindForm(formId, texts, null);
        _overwritten.Clear();
        if (formId != _current)
        {
            _overwritten.UnionWith([MorphTypePath, .. texts.Values.Keys.Concat(_forms[_current].Texts.Values.Keys).Select(ws => LexemeFormPath + ws.Code)]);
        }

        var form = _forms[formId];
        form.Texts = texts.Copy();
        form.MorphType = create.MorphType ?? MorphTypeKind.Stem;
        form.Shown.Add(form.Texts.Copy());
    }

    private void Apply(JsonPatchDocument<Entry> patch, Guid formId, MultiString? shown)
    {
        // Before any of the texts change
        var targets = OperationsOf(patch).Select(o =>
        {
            var ws = o.Path == MorphTypePath ? null : o.Path![LexemeFormPath.Length..];
            return (Operation: o, Ws: ws, FormId: shown is null ? formId : FindForm(formId, shown, ws));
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

    /// <param name="formId">The lexeme form according to the last merge that the author had seen</param>
    /// <param name="ws">What was changed, if that is one text</param>
    private Guid FindForm(Guid formId, MultiString shown, string? ws)
    {
        // An editor that was open when the swap arrived still shows the old form
        return Find(s => AreEqual(s, shown))
            // Lite can show texts of both forms, until the next merge sorts out a late change of the old one
            ?? (ws is null ? null : Find(s => s[ws] == shown[ws]))
            ?? formId;

        Guid? Find(Func<MultiString, bool> matches)
        {
            if (_forms[formId].Shown.Any(matches)) return formId;
            var others = _forms.Where(f => f.Value.Shown.Any(matches)).Select(f => f.Key).ToArray();
            return others is [var only] ? only : null;
        }
    }

    private static string TextOf(object? value) => value switch
    {
        JsonElement { ValueKind: JsonValueKind.String } json => json.GetString()!,
        string text => text,
        _ => ""
    };

    // An empty text and none are the same
    public static bool AreEqual(MultiString a, MultiString b) => a.Values.Keys.Union(b.Values.Keys).All(ws => a[ws] == b[ws]);
}
