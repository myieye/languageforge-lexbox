using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SyncChecks.Twins;

namespace SyncChecks.RandomFlex;

/// <summary>
/// Chooses steps at random, the same ones for the same seed. Each plan uses only some kinds of steps, a few of them very often,
/// because with all kinds at once hardly any would meet another on the same word.
/// </summary>
public class FlexGenerator
{
    /// <summary>FieldWorks' screens don't change these one by one, or LibLCM does it by itself.</summary>
    private static readonly HashSet<string> NotByHand =
    [
        "LexEntry.HomographNumber", "LexEntry.EntryRefs", "LexEntry.LexemeForm", "LexEntry.MorphoSyntaxAnalyses", "LexEntry.DateCreated", "LexEntryRef.RefType",
        "LexEntry.LiftResidue", "LexSense.LiftResidue", "LexExampleSentence.LiftResidue", "LexSense.Pictures", "CmPicture.PictureFile", "LexRefType.Members", "LexRefType.MappingType",
        // FieldWorks doesn't let users add morph types
        "MoMorphType.SubPossibilities",
        "MoStemAllomorph.MorphType", "MoAffixAllomorph.MorphType", "MoAffixProcess.MorphType", "CmTranslation.Status",
        "ReversalIndex.WritingSystem", "CmFile.InternalPath", "CmFile.OriginalPath", "CmFile.Copyright", "CmMedia.MediaFile",
    ];

    private static readonly string[] WholeEdits =
        ["word", "word", "complex", "complex", "variant", "variant", "relation", "pos", "pos", "morphtype", "swap", "split", "picture", "merge LexEntry", "merge LexEntry", "merge LexSense", "merge item", "delete LexEntry", "delete LexSense", "delete any", "undo", "ws"];

    private static readonly string[] Common =
        ["LexEntry", "LexSense", "LexExampleSentence", "CmTranslation", "LexEntryRef", "MoStemAllomorph", "MoAffixAllomorph", "CmPicture", "PartOfSpeech", "CmPossibility", "LexEntryType", "CmSemanticDomain", "MoMorphType"];

    private readonly Random _random;
    private readonly List<(string Kind, int Weight)> _kinds = [];
    private readonly int _edits;
    private readonly int _editsPerSync;
    private readonly bool _isNasty;
    private readonly int _fwLite;
    private readonly bool _inSameWords;
    private readonly List<string> _recent = [];
    private bool _isPrepared;
    private int _created;
    private int _given;
    private bool _justSynced = true;

    public string Project { get; }

    /// <param name="kinds">only these, each such as <c>merge LexEntry</c> or <c>field LexSense.Gloss</c></param>
    /// <param name="fwLite">how many percent of the steps are made in FwLite</param>
    public FlexGenerator(int seed, IReadOnlyList<string>? kinds = null, int? fwLite = null)
    {
        _kinds.AddRange(kinds?.Select(kind => (kind, 1)) ?? []);
        _random = new Random(seed);
        Project = Chance(70) ? "full" : "untidy";
        _edits = _random.Next(8, 40);
        _editsPerSync = _random.Next(2, 12);
        _isNasty = Chance(30);
        // None, in other words than FieldWorks, or in the same ones
        _fwLite = _random.Next(4) switch { 0 => 15, 1 => 30, _ => 0 };
        _fwLite = fwLite ?? _fwLite;
        _inSameWords = Chance(60);
    }

    public string? Next(FlexObjects objects, LcmCache cache, int _)
    {
        if (!_isPrepared) Prepare(objects);
        if (_given >= _edits) return null;
        if (!_justSynced && _random.Next(_editsPerSync) == 0)
        {
            _justSynced = true;
            return FlexRun.Sync;
        }
        for (var i = 0; i < 200; i++)
        {
            var isInFwLite = Chance(_fwLite);
            if ((isInFwLite ? InFwLite(objects) : Choose(objects)) is not { } step) continue;
            _given++;
            _justSynced = false;
            if (isInFwLite && !_inSameWords) return step;
            foreach (var word in step.Split(' ').Skip(1).Select(w => w.Split('.')[0]).Where(w => objects.Find(w) is not null)) Remember(word);
            return step;
        }
        return null;
    }

    private void Prepare(FlexObjects objects)
    {
        _isPrepared = true;
        if (_kinds.Count > 0) return;
        var fields = objects.Fields.All.Where(f => !NotByHand.Contains($"{f.Class}.{f.Name}")).ToArray();
        var common = fields.Where(f => Common.Contains(f.Class) && FlexFields.RawNames(f).Any(name => FlexFields.MarkOf(name) is Mark.Synced or Mark.KnownGap)).ToArray();
        foreach (var _ in Enumerable.Range(0, _random.Next(3, 9)))
        {
            var kind = _random.Next(10) switch
            {
                < 4 => Pick(WholeEdits),
                < 8 => $"field {Pick(common)}",
                _ => $"field {Pick(fields)}",
            };
            _kinds.Add((kind, Pick([1, 1, 2, 8])));
        }
    }

    private string? Choose(FlexObjects objects)
    {
        var at = _random.Next(_kinds.Sum(k => k.Weight));
        var kind = _kinds.First(k => (at -= k.Weight) < 0).Kind;
        return kind.Split(' ', 2) switch
        {
            ["field", var name] => EditField(objects, name),
            ["word"] => $"word {New("e")} {One<IMoMorphType>(objects)} {Ws(objects, "Form")} {Text(false)} {Text(false)}",
            ["complex"] => $"complex {One<ILexEntry>(objects)} of {WordOrSense(objects)}",
            ["variant"] => $"variant {One<ILexEntry>(objects)} of {WordOrSense(objects)} {(Chance(30) ? "none" : One<ILexEntryType>(objects, type => type.OwningList?.OwningFlid == LexDbTags.kflidVariantEntryTypes))}",
            ["relation"] => $"relation {New("r")} {One<ILexRefType>(objects)} {WordOrSense(objects)} {WordOrSense(objects)}",
            // LibLCM damages the word when it changes that of a derivation step, see FlexKnownFailures
            ["pos"] => $"pos {One<ILexSense>(objects, sense => sense.MorphoSyntaxAnalysisRA is not IMoDerivStepMsa)} {(Chance(15) ? "none" : One<IPartOfSpeech>(objects))}",
            ["morphtype"] => $"morphtype {One<ILexEntry>(objects)} {One<IMoMorphType>(objects)}",
            ["swap"] => One<IMoForm>(objects, form => form.Owner is ILexEntry entry && entry.LexemeFormOA != form) is { } form ? $"swap {objects.NameOf(objects.Get<IMoForm>(form).Owner)} {form}" : null,
            ["split"] => $"split {One<ILexSense>(objects)} {New("e")}",
            ["picture"] => $"picture {New("i")} to {One<ILexSense>(objects)} {Pick(["picture1", "picture2"])}",
            ["merge", "LexEntry"] => $"merge {One<ILexEntry>(objects)} into {One<ILexEntry>(objects)}",
            ["merge", "LexSense"] => One<ILexSense>(objects) is { } gone ? $"merge {gone} into {One<ILexSense>(objects, other => other.Entry == objects.Get<ILexSense>(gone).Entry && other.Guid != objects.Get<ILexSense>(gone).Guid)}" : null,
            ["merge", _] => One<ICmPossibility>(objects) is { } item ? $"merge {item} into {One<ICmPossibility>(objects, other => other.ClassID == objects.Get<ICmPossibility>(item).ClassID && other.OwningList == objects.Get<ICmPossibility>(item).OwningList)}" : null,
            ["delete", "LexEntry"] => $"delete {One<ILexEntry>(objects)}",
            ["delete", "LexSense"] => $"delete {One<ILexSense>(objects)}",
            ["delete", _] => $"delete {One<ICmObject>(objects)}",
            ["undo"] => Chance(75) ? "undo" : "redo",
            ["ws"] => $"ws {Pick(["hide", "show", "first", "abbreviate"])} {Pick(["en", "fr", "pt", "qaa-x-alpha", "qaa-x-beta", "es"])} {(Chance(50) ? "vernacular" : "analysis")} {Pick(["ab", "cd"])}",
            _ => throw new ArgumentException($"No such kind: {kind}"),
        } is { } step && !step.Contains("  ") && !step.EndsWith(' ') ? step : null;
    }

    private string? InFwLite(FlexObjects objects)
    {
        var step = _random.Next(20) switch
        {
            < 5 => $"text {Entry()}.{Pick(["LiteralMeaning", "Comment"])} {Ws(objects, "Comment")} {(Chance(20) ? TwinTexts.None : Text(false))}",
            < 7 => $"text {Entry()}.CitationForm {Ws(objects, "Form")} {(Chance(20) ? TwinTexts.None : Text(false))}",
            < 12 => $"text {Sense()}.{Pick(["Gloss", "Definition"])} {Ws(objects, "Gloss")} {(Chance(20) ? TwinTexts.None : Text(false))}",
            < 14 => $"pos {Sense()} {(Chance(15) ? "none" : One<IPartOfSpeech>(objects))}",
            14 => $"word {New("w")} {Text(false)}",
            < 17 => $"sense {New("m")} to {Entry()} {Text(false)}",
            17 => $"move {Sense()} to {Entry()}",
            _ => $"delete {(Chance(50) ? Entry() : Sense())}",
        };
        return step.Contains("  ") || step.EndsWith(' ') ? null : $"lite {step}";

        // For edits in other words, never one that FieldWorks just edited
        string? Entry() => Elsewhere<ILexEntry>();
        string? Sense() => Elsewhere<ILexSense>();
        string? Elsewhere<T>() where T : class, ICmObject
        {
            if (_inSameWords) return One<T>(objects);
            var roots = _recent.Select(objects.Find).OfType<ICmObject>().Select(FlexObjects.Root).ToHashSet();
            var others = objects.Living().Where(o => o.Object is T && !roots.Contains(FlexObjects.Root(o.Object))).ToArray();
            return others.Length > 0 ? Pick(others).Name : null;
        }
    }

    private string? EditField(FlexObjects objects, string name)
    {
        var className = name.Split('.')[0];
        if (One<ICmObject>(objects, o => o.ClassName == className) is not { } obj) return null;
        var target = objects.Get<ICmObject>(obj);
        var fields = objects.Fields.Of(target.ClassID).Where(f => f.ToString() == name).ToArray();
        if (fields.Length == 0) return null;
        var field = Pick(fields);
        var path = $"{obj}.{field.Name.Replace(' ', '_')}";
        if (FlexObjects.IsText(field.Type))
            return $"text {path} {Ws(objects, field.Name)} {(Chance(20) ? TwinTexts.None : Text(field.Type != CellarPropertyType.MultiUnicode))}";
        if (FlexObjects.IsOwning(field.Type)) return Own(objects, target, field, path);
        if (field.Type is CellarPropertyType.ReferenceAtomic or CellarPropertyType.ReferenceCollection or CellarPropertyType.ReferenceSequence)
        {
            var offered = objects.Targets(target, field).Select(objects.NameOf).OfType<string>().ToArray();
            if (field.Type == CellarPropertyType.ReferenceAtomic) return Chance(25) || offered.Length == 0 ? $"point {path} to none" : $"point {path} to {Pick(offered)}";
            var there = objects.Editor.Data.VecProp(target.Hvo, field.Id).Select(hvo => objects.NameOf(objects.Editor.Cache.ServiceLocator.GetObject(hvo))).OfType<string>().ToArray();
            if (there.Length > 0 && Chance(35)) return $"take {Pick(there)} from {path}";
            if (offered.Length == 0) return null;
            return $"put {Pick(Chance(30) && there.Length > 0 ? there : offered)} in {path}{(there.Length > 0 && field.Type == CellarPropertyType.ReferenceSequence && Chance(50) ? $" before {Pick(there)}" : "")}";
        }
        return field.Type is CellarPropertyType.Boolean or CellarPropertyType.Integer or CellarPropertyType.Time or CellarPropertyType.GenDate or CellarPropertyType.Unicode
            ? $"value {path} {_random.Next(4)}" : null;
    }

    private string? Own(FlexObjects objects, ICmObject owner, FlexField field, string path)
    {
        var model = objects.Editor.Model;
        var owned = field.Type == CellarPropertyType.OwningAtomic
            ? new[] { objects.Editor.Data.get_ObjectProp(owner.Hvo, field.Id) }.Where(hvo => hvo != 0).ToArray()
            : objects.Editor.Data.VecProp(owner.Hvo, field.Id);
        var there = owned.Select(hvo => objects.NameOf(objects.Editor.Cache.ServiceLocator.GetObject(hvo))).OfType<string>().ToArray();
        var place = field.Type == CellarPropertyType.OwningSequence && there.Length > 0 && Chance(50) ? $" before {Pick(there)}" : "";
        var how = _random.Next(10);
        if (how < 2 && there.Length > 0) return $"delete {Pick(there)}";
        if (how < 6 && field.Type == CellarPropertyType.OwningSequence)
        {
            // From anywhere where the same kind of object is, or to another place in the list
            var target = model.GetDstClsId(field.Id);
            var moved = Chance(50) && there.Length > 1 ? Pick(there) : One<ICmObject>(objects, o => o.Owner is not null && o.ClassID == target && (o is not ICmPossibility item || (owner as ICmPossibility)?.OwningList == item.OwningList));
            return moved is null ? null : $"move {moved} to {path}{place}";
        }
        if (model.GetDstClsId(field.Id) == CmObjectTags.kClassId) return null;
        int[] classes = owner is ICmPossibilityList list && field.Name == "Possibilities" ? [list.ItemClsid] : owner is ICmPossibility && field.Name == "SubPossibilities" ? [owner.ClassID] : [.. new GeneratedProjects.LexiconModel(model).ConcreteClassesOf(model.GetDstClsId(field.Id)).Where(c => objects.Fields.Of(c).Count > 0)];
        return classes.Length == 0 ? null : $"add {model.GetClassName(Pick(classes))} {New("o")} to {path}{place}";
    }

    private string New(string prefix) => $"{prefix}{++_created}";

    private string? WordOrSense(FlexObjects objects) => Chance(65) ? One<ILexEntry>(objects) : One<ILexSense>(objects);

    // Half of the time something that was just edited, or edits would hardly ever meet
    private string? One<T>(FlexObjects objects, Func<T, bool>? fits = null) where T : class, ICmObject
    {
        if (_recent.Count > 0 && Chance(55))
        {
            var recent = _recent.Where(Fits).ToArray();
            if (recent.Length > 0) return Pick(recent);
            // Or something in the same word
            var roots = _recent.Select(objects.Find).OfType<ICmObject>().Select(FlexObjects.Root).ToHashSet();
            var near = objects.Living().Where(o => o.Object is T t && roots.Contains(FlexObjects.Root(o.Object)) && fits?.Invoke(t) != false).ToArray();
            if (near.Length > 0) return Pick(near).Name;
        }
        var all = objects.Names.Where(Fits).ToArray();
        return all.Length > 0 ? Pick(all) : null;

        bool Fits(string name) => objects.Find(name) is T obj && fits?.Invoke(obj) != false;
    }

    private void Remember(string name)
    {
        _recent.Remove(name);
        _recent.Add(name);
        if (_recent.Count > 6) _recent.RemoveAt(0);
    }

    private static readonly string[] Vernacular = ["Form", "CitationForm", "Example", "Caption"];
    private string Ws(FlexObjects objects, string field)
    {
        var all = objects.Editor.Cache.ServiceLocator.WritingSystems;
        return Pick((Vernacular.Contains(field) ? all.CurrentVernacularWritingSystems : all.CurrentAnalysisWritingSystems).Select(ws => ws.Id).ToArray());
    }

    private string Text(bool rich) => !_isNasty || Chance(50) ? Pick(TwinTexts.Common) : rich && Chance(50) ? Pick(TwinTexts.NastyRich) : Pick(TwinTexts.Nasty);
    private bool Chance(int percent) => _random.Next(100) < percent;
    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

}
