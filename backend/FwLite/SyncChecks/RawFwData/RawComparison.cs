using System.Xml.Linq;
using SyncChecks.Checks;

namespace SyncChecks.RawFwData;

/// <summary>
/// Judges a FLEx project that a change was synced onto, by comparing every property of every object in three projects:
/// the one before the change, the one in which FLEx made the change, and the sync's result.
/// </summary>
/// <remarks>
/// <list type="table">
/// <item><term>Result matches the target</term><description>Applied.</description></item>
/// <item><term>Result still matches the project before</term><description>
/// Left behind. That is a finding if <see cref="FwLiteSupport"/> says FwLite supports the property, otherwise it is counted.</description></item>
/// <item><term>Result matches neither</term><description><see cref="FindingKind.WrongValue"/></description></item>
/// <item><term>Result changed, though the other two agree</term><description><see cref="FindingKind.Damaged"/></description></item>
/// </list>
/// A change to a property that <see cref="FwLiteSupport"/> doesn't list is a finding even if it was applied, <see cref="FindingKind.UnlistedProperty"/>.
/// </remarks>
public class RawComparison
{
    private readonly RawProject _before;
    private readonly RawProject _target;
    private readonly IReadOnlyDictionary<string, RawObject> _resultObjects;
    public const string Created = "(created)";
    public const string Deleted = "(deleted)";
    /// <summary>Deleted by FLEx, but the sync only took out what was in it.</summary>
    public const string Emptied = "(deleted, but only emptied)";
    public const string Owner = "(owner)";
    private const string DateModified = "DateModified";
    private const string HomographNumber = "LexEntry.HomographNumber";

    /// <summary>FLEx itself had left a wrong number, and the sync put it right.</summary>
    public const string CorrectedHomographNumber = $"{HomographNumber} (corrected)";

    /// <summary>FLEx itself had left a wrong number, and the sync didn't bring it to a project with the right one.</summary>
    public const string RightHomographNumber = $"{HomographNumber} (right, and wrong in FLEx)";

    private readonly Dictionary<string, int> _applied = [];
    private readonly Dictionary<string, int> _leftBehind = [];
    private readonly Dictionary<(FindingKind Kind, string Subject), int> _findings = [];
    private readonly HashSet<string> _changedObjects = [];
    private readonly HashSet<string> _onlyDateModifiedChanged = [];
    private readonly Lazy<HashSet<string>> _usedGrammaticalInfo;
    private readonly HashSet<string> _corrected = [];
    private readonly Lazy<(HomographNumbers Before, HomographNumbers Target, HomographNumbers Result)> _homographs;

    private RawComparison(RawProject before, RawProject target, IReadOnlyDictionary<string, RawObject> resultObjects)
    {
        (_before, _target, _resultObjects) = (before, target, resultObjects);
        _homographs = new(() => (new(before.Objects), new(target.Objects), new(resultObjects)));
        _usedGrammaticalInfo = new(() => resultObjects.Values.Where(o => o.Class == "LexSense")
            .SelectMany(o => o.Parts.GetValueOrDefault(new("MorphoSyntaxAnalysis"))?.Elements("objsur") ?? [])
            .Select(reference => reference.Attribute("guid")!.Value).ToHashSet());
    }

    /// <summary>How many changes reached the result, by class and property.</summary>
    public IReadOnlyDictionary<string, int> Applied => _applied;

    /// <summary>How many changes FwLite doesn't support and left alone, by class and property. This is the backlog.</summary>
    public IReadOnlyDictionary<string, int> LeftBehind => _leftBehind;

    public IReadOnlyList<Finding> Findings => [.. _findings.Select(f => new Finding(f.Key.Kind, f.Key.Subject, f.Value))];

    /// <summary>Whether the result has nothing else that is new than corrected homograph numbers.</summary>
    public bool OnlyCorrectsHomographNumbers => _corrected.Count > 0 && _corrected.SetEquals(_changedObjects)
        && _onlyDateModifiedChanged.All(id => _corrected.Contains(id) || _resultObjects[id].Class == "LangProject");

    private readonly List<string> _details = [];

    /// <summary>For each finding the object it is about, and the ids or the number in the property before, in the target and in the result. No text.</summary>
    public IReadOnlyList<string> Details => _details;

    /// <summary>The same by object. A finding about the project as a whole has no object.</summary>
    public IReadOnlyList<(FindingKind Kind, string Subject, string Object)> ByObject => _byObject;

    private readonly List<(FindingKind, string, string)> _byObject = [];

    /// <summary>A reference that the sync left in FLEx, which FLEx has deleted or never had, and which links nothing</summary>
    public const string Empty = "(created, and empty)";

    /// <summary>Whether FLEx changed anything that FwLite should sync.</summary>
    public static bool HasSupportedChange(RawProject before, RawProject target) =>
        Compare(before, target, target).Applied.Keys.Any(subject => FwLiteSupport.Of(subject) == Support.Supported);

    /// <summary>Everything that differs between two versions of a project that should be the same.</summary>
    public static IReadOnlyList<Finding> FindDamage(RawProject before, RawProject result, List<string>? details = null) =>
        FindDamage(before, result, details, out _);

    public static IReadOnlyList<Finding> FindDamage(RawProject before, RawProject result, List<string>? details, out bool onlyCorrectsHomographNumbers)
    {
        onlyCorrectsHomographNumbers = false;
        if (ReferenceEquals(before, result)) return [];
        var comparison = Compare(before, before, result);
        details?.AddRange(comparison.Details);
        onlyCorrectsHomographNumbers = comparison.OnlyCorrectsHomographNumbers;
        return comparison.Findings;
    }

    public static RawComparison Compare(RawProject before, RawProject target, RawProject result)
    {
        var (resultObjects, ambiguous) = NewObjectMatcher.UseTargetIds(before, target, result);
        var comparison = new RawComparison(before, target, resultObjects);
        foreach (var className in ambiguous)
        {
            comparison.AddFinding(FindingKind.AmbiguousMatch, $"{className}.{Created}");
            comparison._byObject.Add((FindingKind.AmbiguousMatch, $"{className}.{Created}", ""));
        }
        foreach (var broken in Ownership.FindNewBreaks(before, result))
        {
            comparison.AddFinding(broken.Kind, broken.Subject);
            comparison._byObject.Add((broken.Kind, broken.Subject, ""));
        }
        foreach (var id in before.Objects.Keys.Union(target.Objects.Keys).Union(resultObjects.Keys))
        {
            comparison.CompareObject(
                before.Objects.GetValueOrDefault(id),
                target.Objects.GetValueOrDefault(id),
                resultObjects.GetValueOrDefault(id));
        }
        comparison.JudgeDateModified();
        return comparison;
    }

    private bool IsOwnedBy(string ownerId, XElement reference) =>
        _resultObjects.TryGetValue(reference.Attribute("guid")!.Value, out var owned) && owned.OwnerId == ownerId;

    private static bool IsOwningCollection(string className, XElement value, string property) =>
        PropertyValue.IsUnordered(className, property) && value.HasElements && value.Elements("objsur").All(o => o.Attribute("t")!.Value == "o");

    private XElement? WithoutDeleted(XElement? value)
    {
        if (value?.Elements("objsur").Any(IsDeleted) != true) return value;
        var copy = new XElement(value);
        copy.Elements("objsur").Where(IsDeleted).Remove();
        return copy.HasElements ? copy : null;

        bool IsDeleted(XElement reference) =>
            reference.Attribute("guid")!.Value is var id
            && _before.Objects.ContainsKey(id) && !_target.Objects.ContainsKey(id) && !_resultObjects.ContainsKey(id);
    }

    /// <summary>
    /// A complex form without a type, components or a comment, or a variant without a main entry.
    /// FwLite makes a link of each main entry or component, and shows a complex form without components by its type.
    /// </summary>
    private static bool LinksNothing(RawObject obj) => obj.Class switch
    {
        RawObject.VariantClass => obj.References("ComponentLexemes").Length == 0,
        "LexEntryRef" => obj.References("ComponentLexemes").Length == 0 && obj.References("ComplexEntryTypes").Length == 0 && !obj.Has("Summary"),
        _ => false,
    };

    private void CompareObject(RawObject? before, RawObject? target, RawObject? result)
    {
        var (id, className) = (result ?? target ?? before)! switch { var o => (o.Id, o.Class) };
        var isHidden = className == RawProject.SharedSettingsClass && (before is null || _before.IsOfHiddenWritingSystem(before)) && (target is null || _target.IsOfHiddenWritingSystem(target));
        // Neither can it know of a reference that links nothing. FLEx has such ones, and sync has to leave them as they are.
        var linksNothing = before is null != target is null && LinksNothing((target ?? before)!);
        isHidden |= linksNothing;
        // FwLite can't know of a change to these files, so the only right result is that they stay the same
        if (className == RawProject.OtherFileClass) target = before;

        // The reference of a complex form without components is gone in FwLite when its type is, and stays in FLEx without the type
        var isEmptied = className == "LexEntryRef" && before is not null && target is null && result is not null && !LinksNothing(before) && LinksNothing(result);
        // FLEx made none, so it's the sync that did. The list in the entry would say the same once more, so Value leaves it out there.
        var isNewAndEmpty = before is null && target is null && result is not null && LinksNothing(result);
        Judge(isNewAndEmpty ? Empty : before is null ? Created : isEmptied ? Emptied : Deleted, Text(before?.Class), Text(target?.Class), Text(result?.Class));
        // What is in one that FLEx deleted has to stay too
        if (linksNothing && before is not null) target = before;
        // When the object itself is missing or extra, a list of its properties would only repeat that
        if (result is null || target is null) return;

        // Creating an object under the right owner is one change, not two
        if (before is not null || target.OwnerId != result.OwnerId) Judge(Owner, Text(before?.OwnerId), Text(target.OwnerId), Text(result.OwnerId));
        var objects = new[] { before, target, result }.OfType<RawObject>().ToArray();
        foreach (var part in objects.SelectMany(o => o.Parts.Keys).Distinct())
        {
            // An empty property element says nothing beside the texts another version has in it
            if (part.WritingSystem is null && objects.Any(o => o.Parts.Keys.Any(p => p.Property == part.Property && p.WritingSystem is not null))) continue;
            var (b, t, r) = (Value(before), Value(target), Value(result));
            if (part.Property == DateModified)
            {
                if (PropertyValue.Compare(b, r) != Difference.None && PropertyValue.Compare(t, r) != Difference.None) _onlyDateModifiedChanged.Add(id);
                continue;
            }
            // The owned objects are judged themselves, and Ownership checks that both sides agree. A collection adds nothing to that.
            if (r is not null && IsOwningCollection(className, r, part.Property) && r.Elements().All(e => IsOwnedBy(id, e))) continue;
            // An object that was deleted takes the references to it along. Elsewhere FLEx may have put something new in its place.
            if (FwLiteSupport.Of($"{className}.{part.ReportedName}") == Support.Backlog && PropertyValue.Compare(b, t) != Difference.None)
            {
                var withoutDeleted = WithoutDeleted(b);
                // It did lose something, which is a reason for a new modified date
                if (!ReferenceEquals(withoutDeleted, b)) _changedObjects.Add(id);
                b = withoutDeleted;
            }
            Judge(part.ReportedName, b, t, r);

            XElement? Value(RawObject? obj)
            {
                var value = obj?.Parts.GetValueOrDefault(part);
                if (!ReferenceEquals(obj, result) || part.Property != "EntryRefs" || value?.Elements("objsur").Any(IsNewAndEmpty) != true) return value;
                value = new XElement(value);
                value.Elements("objsur").Where(IsNewAndEmpty).Remove();
                return value.HasElements ? value : null;
            }

            bool IsNewAndEmpty(XElement reference) => reference.Attribute("guid")!.Value is var guid && !_before.Objects.ContainsKey(guid) && !_target.Objects.ContainsKey(guid)
                && _resultObjects.TryGetValue(guid, out var entryRef) && LinksNothing(entryRef);
        }

        void Judge(string property, XElement? b, XElement? t, XElement? r)
        {
            var fromTarget = PropertyValue.Compare(t, r);
            var fromBefore = PropertyValue.Compare(b, r);
            if (fromTarget == Difference.None && fromBefore == Difference.None) return;
            _changedObjects.Add(id);

            var subject = $"{className}.{property}";
            if (subject == HomographNumber && fromTarget != Difference.None && target is not null && !ReferenceEquals(_before, _target)
                && HomographNumbers.IsCorrected(_homographs.Value.Target, _homographs.Value.Result, id))
            {
                AddFinding(FindingKind.WrongValue, RightHomographNumber);
                return;
            }
            var support = isHidden ? Support.Backlog : FwLiteSupport.Of(subject);
            if (fromTarget != Difference.None && IgnoredDifferences.IsIgnored(subject, fromTarget)) return;
            // There is no old value that could be harmed, so what FwLite doesn't know may be missing. What it does write has to be right.
            if (fromTarget != Difference.None && support == Support.Backlog && before is null)
            {
                if (r is null || (target is null ? IsUsedGrammaticalInfo(id) : FwLiteSupport.MayDifferInNewObject(subject))) Add(_leftBehind, subject);
                else AddFindingHere(target is null ? FindingKind.Damaged : FindingKind.WrongValue, Describe(subject, fromTarget));
                return;
            }
            if (PropertyValue.Compare(b, t) == Difference.None)
            {
                var isCorrected = subject == HomographNumber && HomographNumbers.IsCorrected(_homographs.Value.Before, _homographs.Value.Result, id);
                if (isCorrected) _corrected.Add(id);
                AddFindingHere(FindingKind.Damaged, isCorrected ? CorrectedHomographNumber : Describe(subject, fromTarget));
            }
            else if (fromTarget != Difference.None && fromBefore != Difference.None) AddFindingHere(FindingKind.WrongValue, Describe(subject, fromTarget));
            else if (support == Support.Unlisted) AddFindingHere(FindingKind.UnlistedProperty, subject);
            else if (fromTarget == Difference.None) Add(_applied, subject);
            else if (support == Support.Supported) AddFindingHere(FindingKind.NotApplied, Describe(subject, fromTarget));
            else Add(_leftBehind, subject);

            void AddFindingHere(FindingKind kind, string name)
            {
                AddFinding(kind, name);
                // What the sync made has another id each time
                _byObject.Add((kind, name, before is null && target is null && result!.OwnerId is { } owner ? $"in {owner}" : id));
                _details.Add($"{kind}: {name}, {id} of {(result ?? target ?? before)!.OwnerId}: {References(b)} | {References(t)} | {References(r)}");
            }
        }
    }

    // FwLite only knows the part of speech, so it can need another object than FLEx did
    private bool IsUsedGrammaticalInfo(string id) => _resultObjects[id].Class.EndsWith("Msa") && _usedGrammaticalInfo.Value.Contains(id);

    // liblcm deletes a lexical relation that has only one word left, and dates that word. The relation belongs to its type, not to the word
    private IEnumerable<string> LeftByDeletedRelations() => _before.Objects.Values
        .Where(o => o.Class == "LexReference" && !_resultObjects.ContainsKey(o.Id))
        .Select(o => o.Parts.GetValueOrDefault(new("Targets"))?.Elements("objsur").Select(t => t.Attribute("guid")!.Value).ToArray() ?? [])
        .Where(targets => targets.Any(id => !_resultObjects.ContainsKey(id)))
        .SelectMany(targets => targets.Where(_resultObjects.ContainsKey));

    // Sync sets it to the time of the sync, which is right only on an entry that did change, itself or in an object it owns
    private void JudgeDateModified()
    {
        var changed = new HashSet<string>();
        foreach (var changedId in _changedObjects.Concat(LeftByDeletedRelations()))
        {
            for (var id = changedId; id is not null && changed.Add(id); id = _resultObjects.GetValueOrDefault(id)?.OwnerId) { }
        }
        // liblcm also dates the project itself after any change, but not in 2 minutes of each hour (UndoStack.EndUndoTaskCommon).
        // So its date is only a finding when there is nothing else that it can come from.
        var projects = _onlyDateModifiedChanged.Where(id => _resultObjects[id].Class == "LangProject").ToArray();
        if (changed.Count > 0 || _onlyDateModifiedChanged.Count > projects.Length) changed.UnionWith(projects);
        foreach (var id in _onlyDateModifiedChanged.Except(changed))
        {
            AddFinding(FindingKind.Damaged, $"{_resultObjects[id].Class}.{DateModified} (nothing else changed)");
            _byObject.Add((FindingKind.Damaged, $"{_resultObjects[id].Class}.{DateModified} (nothing else changed)", id));
            _details.Add($"{FindingKind.Damaged}: {_resultObjects[id].Class}.{DateModified}, {id}");
        }
    }

    private static string References(XElement? value) => value switch
    {
        null => "none",
        { HasElements: true } when value.Elements("objsur").Any() => string.Join(' ', value.Elements("objsur").Select(o => o.Attribute("guid")!.Value)),
        // Codes of writing systems
        _ when value.Name.LocalName.EndsWith("Wss") => $"'{value.Value}'",
        // A number, a date or yes and no
        { HasElements: false } when value.Attribute("val") is { } plain => plain.Value,
        _ => "a value",
    };

    private static string Describe(string subject, Difference difference) =>
        difference == Difference.Value ? subject : $"{subject} ({difference})";

    private static XElement? Text(string? text) => text is null ? null : new XElement("Uni", text);

    private void AddFinding(FindingKind kind, string subject) => Add(_findings, (kind, subject));

    private static void Add<T>(Dictionary<T, int> counts, T key) where T : notnull =>
        counts[key] = counts.GetValueOrDefault(key) + 1;
}
