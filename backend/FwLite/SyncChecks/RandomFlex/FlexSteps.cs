using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;
using SyncChecks.Twins;

namespace SyncChecks.RandomFlex;

/// <param name="Subject">Such as <c>LexSense.Gloss</c></param>
/// <param name="How">Such as <c>changed</c></param>
/// <param name="Root">The entry or list item that it was done in</param>
public record DoneEdit(string Subject, string How, Guid Root)
{
    public string Kind => $"{Subject} {How}";
}

/// <summary>One edit by a user of FieldWorks, made with LibLCM alone. Where LibLCM has a method for what a screen does, it is used.</summary>
public class FlexSteps(FlexObjects objects, LcmCache cache)
{
    private ISilDataAccessManaged Data => objects.Editor.Data;
    private ILexDb LexDb => cache.LangProject.LexDbOA;
    private readonly List<DoneEdit> _done = [];

    /// <summary>What was typed in FieldWorks since the last sync</summary>
    public List<Typed> Texts { get; } = [];
    public HashSet<(Guid, string, string?)> Unsure { get; } = [];
    public HashSet<Guid> MergedInto { get; } = [];

    public IReadOnlyList<DoneEdit> Do(string step)
    {
        _done.Clear();
        var words = step.Split(' ');
        // These take typed texts away or join them, and then nobody can say which text has to be there
        if (words[0] is "undo" or "redo" or "merge" or "morphtype")
        {
            Unsure.UnionWith(Texts.Select(t => (t.Id, t.Property, t.Ws)));
            Texts.Clear();
        }
        var actions = cache.ActionHandlerAccessor;
        if (words[0] == "undo")
        {
            if (!actions.CanUndo() || actions.Undo() != UndoResult.kuresSuccess) throw new StepNotPossible("nothing to undo");
            return [new("undo", "done", default)];
        }
        if (words[0] == "redo")
        {
            if (!actions.CanRedo() || actions.Redo() != UndoResult.kuresSuccess) throw new StepNotPossible("nothing to redo");
            return [new("redo", "done", default)];
        }
        // FieldWorks can't undo these either
        if (words[0] == "ws") NonUndoableUnitOfWorkHelper.Do(actions, () => WritingSystem(words));
        else UndoableUnitOfWorkHelper.Do(step, step, actions, () => Edit(words));
        return [.. _done];
    }

    private void Edit(string[] words)
    {
        switch (words)
        {
            case ["text", var path, var ws, var text]: Text(path, ws, text); break;
            case ["value", var path, var value]: Value(path, int.Parse(value)); break;
            case ["add", var className, var name, "to", var path, .. var place]: Add(className, name, path, place); break;
            case ["put", var target, "in", var path, .. var place]: Put(target, path, place); break;
            case ["take", var target, "from", var path]: Take(target, path); break;
            case ["point", var path, "to", var target]: Point(path, target); break;
            case ["move", var name, "to", var path, .. var place]: Move(name, path, place); break;
            case ["delete", var name]: Delete(objects.Get<ICmObject>(name)); break;
            case ["merge", var gone, "into", var stays]: Merge(objects.Get<ICmObject>(gone), objects.Get<ICmObject>(stays)); break;
            case ["word", var name, var type, var ws, var form, var gloss]: Word(name, type, ws, form, gloss); break;
            case ["complex", var name, "of", var component]: Complex(objects.Get<ILexEntry>(name), objects.Get<ICmObject>(component)); break;
            case ["variant", var name, "of", var main, var type]: Variant(objects.Get<ILexEntry>(name), objects.Get<ICmObject>(main), type); break;
            case ["relation", var name, var type, var first, var second]: Relation(name, objects.Get<ILexRefType>(type), objects.Get<ICmObject>(first), objects.Get<ICmObject>(second)); break;
            case ["pos", var name, var partOfSpeech]: PartOfSpeech(objects.Get<ILexSense>(name), partOfSpeech); break;
            case ["morphtype", var name, var type]: MorphType(objects.Get<ILexEntry>(name), objects.Get<IMoMorphType>(type)); break;
            case ["swap", var name, var allomorph]: Swap(objects.Get<ILexEntry>(name), objects.Get<IMoForm>(allomorph)); break;
            case ["split", var sense, var name]: Split(objects.Get<ILexSense>(sense), name); break;
            case ["picture", var name, "to", var sense, var file]: Picture(name, objects.Get<ILexSense>(sense), file); break;
            default: throw new ArgumentException($"No such step: {string.Join(' ', words)}");
        }
    }

    private void Done(ICmObject obj, string property, string how) => _done.Add(new($"{RawClass(obj)}.{property}", how, FlexObjects.Root(obj).Guid));
    private void Done(ICmObject obj, FlexField field, string how) => Done(obj, field.IsCustom ? "(custom field)" : field.Name, how);
    private void Done(ICmObject obj, string how) => _done.Add(new(RawClass(obj), how, FlexObjects.Root(obj).Guid));

    private static string RawClass(ICmObject obj) => obj switch
    {
        ILexEntryRef { RefType: LexEntryRefTags.krtVariant } => "LexEntryRef(variant)",
        IMoForm { Owner: ILexEntry entry } form when entry.LexemeFormOA != form => "MoForm(not the lexeme form)",
        ICmPossibility { ClassID: CmPossibilityTags.kClassId } item when item.OwningList?.OwningFlid == LexDbTags.kflidPublicationTypes => "CmPossibility(publication)",
        _ => obj.ClassName,
    };

    private void Text(string path, string ws, string name)
    {
        var (obj, field) = objects.Field(path);
        var handle = objects.Editor.Ws(ws);
        var multi = field.Type is CellarPropertyType.MultiString or CellarPropertyType.MultiUnicode;
        var before = multi ? Data.get_MultiStringAlt(obj.Hvo, field.Id, handle) : Data.get_StringProp(obj.Hvo, field.Id);
        var after = name == TwinTexts.None ? TsStringUtils.EmptyString(handle)
            : field.Type == CellarPropertyType.MultiUnicode ? TsStringUtils.MakeString(TwinTexts.Text(name), handle)
            : FlexTexts.Make(name, ws, objects.Editor.Ws);
        if (after.Equals(before) || (after.Length == 0 && (before?.Length ?? 0) == 0)) throw new StepNotPossible("no change");
        if (multi) Data.SetMultiStringAlt(obj.Hvo, field.Id, handle, after);
        else Data.SetString(obj.Hvo, field.Id, after);
        Texts.Add(new(obj.Guid, field.IsCustom ? $"{RawFwData.PropertyPart.CustomFieldPrefix}{field.Name}" : field.Name, multi ? ws : null, after.Text ?? ""));
        Done(obj, field, after.Length == 0 ? "cleared" : before?.Length > 0 ? "changed" : "set");
    }

    private void Value(string path, int value)
    {
        var (obj, field) = objects.Field(path);
        switch (field.Type)
        {
            case CellarPropertyType.Boolean: Data.SetBoolean(obj.Hvo, field.Id, value % 2 == 1); break;
            case CellarPropertyType.Integer: Data.SetInt(obj.Hvo, field.Id, value); break;
            case CellarPropertyType.Time: Data.SetDateTime(obj.Hvo, field.Id, new DateTime(2000 + value, 2, 3, 4, 5, 6)); break;
            case CellarPropertyType.GenDate: Data.SetGenDate(obj.Hvo, field.Id, value == 0 ? new GenDate() : new GenDate(GenDate.PrecisionType.Exact, 2, 3, 1950 + value, true)); break;
            case CellarPropertyType.Unicode: Data.SetUnicode(obj.Hvo, field.Id, value == 0 ? null : $"text {value}", value == 0 ? 0 : $"text {value}".Length); break;
            default: throw new StepNotPossible($"{path} has no plain value");
        }
        Done(obj, field, value == 0 ? "cleared" : "changed");
    }

    private void Add(string className, string name, string path, string[] place)
    {
        var (owner, field) = objects.Field(path);
        if (field.Type == CellarPropertyType.OwningAtomic && Data.get_ObjectProp(owner.Hvo, field.Id) != 0) throw new StepNotPossible("has one");
        if (owner is ICmPossibilityList list && field.Name == "Possibilities" && list.ItemClsid != objects.Editor.Model.GetClassId(className)) throw new StepNotPossible("another kind of list");
        var obj = objects.Editor.Create(owner, field.Id, objects.Editor.Model.GetClassId(className));
        objects.Name(obj, name);
        if (obj is ICmTranslation translation) translation.TypeRA = cache.ServiceLocator.GetInstance<ICmPossibilityRepository>().GetObject(CmPossibilityTags.kguidTranFreeTranslation);
        Done(obj, "created");
        if (place.Length > 0) Move(name, path, place);
    }

    private int Position(ICmObject owner, FlexField field, string[] place)
    {
        var hvos = Data.VecProp(owner.Hvo, field.Id);
        if (place is not ["before", var next]) return hvos.Length;
        var at = Array.IndexOf(hvos, objects.Get<ICmObject>(next).Hvo);
        return at >= 0 ? at : throw new StepNotPossible($"{next} isn't there");
    }

    private void Put(string name, string path, string[] place)
    {
        var ((obj, field), target) = (objects.Field(path), objects.Get<ICmObject>(name));
        if (!objects.Targets(obj, field).Contains(target)) throw new StepNotPossible("not offered");
        var hvos = Data.VecProp(obj.Hvo, field.Id).ToList();
        var wasThere = hvos.Remove(target.Hvo);
        if (wasThere && place.Length == 0) throw new StepNotPossible("is there");
        var at = place is ["before", var next] ? hvos.IndexOf(objects.Get<ICmObject>(next).Hvo) : hvos.Count;
        if (at < 0) throw new StepNotPossible("no such place");
        hvos.Insert(at, target.Hvo);
        Data.Replace(obj.Hvo, field.Id, 0, Data.get_VecSize(obj.Hvo, field.Id), [.. hvos], hvos.Count);
        Done(obj, field, wasThere ? "reordered" : "changed");
    }

    private void Take(string name, string path)
    {
        var ((obj, field), target) = (objects.Field(path), objects.Get<ICmObject>(name));
        var at = Array.IndexOf(Data.VecProp(obj.Hvo, field.Id), target.Hvo);
        if (at < 0) throw new StepNotPossible("isn't there");
        Done(obj, field, Data.get_VecSize(obj.Hvo, field.Id) == 1 ? "cleared" : "changed");
        Data.Replace(obj.Hvo, field.Id, at, at + 1, [], 0);
        // FieldWorks deletes a relation that is down to one word, and a reference to nothing stays
        if (obj is ILexReference { TargetsRS.Count: < 2 } relation && relation.IsValidObject) relation.Delete();
    }

    private void Point(string path, string name)
    {
        var (obj, field) = objects.Field(path);
        var target = name == "none" ? null : objects.Get<ICmObject>(name);
        if (target is not null && !objects.Targets(obj, field).Contains(target)) throw new StepNotPossible("not offered");
        if (Data.get_ObjectProp(obj.Hvo, field.Id) == (target?.Hvo ?? 0)) throw new StepNotPossible("no change");
        Data.SetObjProp(obj.Hvo, field.Id, target?.Hvo ?? 0);
        Done(obj, field, target is null ? "cleared" : "changed");
    }

    private void Move(string name, string path, string[] place)
    {
        var (obj, (owner, field)) = (objects.Get<ICmObject>(name), objects.Field(path));
        for (var above = owner; above is not null; above = above.Owner) if (above == obj) throw new StepNotPossible("into itself");
        if (place is ["before", var next] && next == name) throw new StepNotPossible("before itself");
        var to = Position(owner, field, place);
        var (from, fromProperty) = (obj.Owner, obj.OwningFlid);
        if (from == owner && fromProperty == field.Id && (to == obj.IndexInOwner || to == obj.IndexInOwner + 1)) throw new StepNotPossible("no change");
        Done(obj, from == owner && fromProperty == field.Id ? "reordered" : from.ClassID == owner.ClassID ? "moved to another owner" : "moved to another kind of owner");
        Done(from, objects.Editor.Model.GetFieldName(fromProperty), "changed");
        // A meaning takes its grammatical info along only this way
        if (obj is ILexSense sense && field.Name == "Senses") (owner is ILexEntry entry ? entry.SensesOS : ((ILexSense)owner).SensesOS).Insert(to, sense);
        else Data.MoveOwn(from.Hvo, fromProperty, obj.Hvo, owner.Hvo, field.Id, to);
    }

    private void Delete(ICmObject obj)
    {
        if (!obj.CanDelete || obj is ICmPossibility { IsProtected: true } or ICmPossibilityList or IMoMorphType or IReversalIndex) throw new StepNotPossible("FieldWorks doesn't offer it");
        Done(obj, "deleted");
        obj.Delete();
    }

    private void Merge(ICmObject gone, ICmObject stays)
    {
        if (gone == stays || gone.ClassID != stays.ClassID) throw new StepNotPossible("not alike");
        if (gone is ICmPossibility { IsProtected: true } or IMoMorphType) throw new StepNotPossible("FieldWorks doesn't offer it");
        for (var above = stays; above is not null; above = above.Owner) if (above == gone) throw new StepNotPossible("into what is in it");
        if (gone is ILexSense or IMoForm && gone.OwnerOfClass<ILexEntry>() != stays.OwnerOfClass<ILexEntry>()) throw new StepNotPossible("not in one word");
        Done(gone, "merged");
        Done(stays, "merged into");
        MergedInto.Add(stays.Guid);
        stays.MergeObject(gone, true);
        if (gone.IsValidObject) gone.Delete();
    }

    private void Word(string name, string type, string ws, string form, string gloss)
    {
        var morphType = objects.Get<IMoMorphType>(type);
        var info = new SandboxGenericMSA { MsaType = morphType.IsStemType ? MsaType.kStem : MsaType.kUnclassified };
        var text = TsStringUtils.MakeString(TwinTexts.Text(form), objects.Editor.Ws(ws));
        var entry = cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(morphType, text, TsStringUtils.MakeString(TwinTexts.Text(gloss), cache.DefaultAnalWs), info);
        objects.Name(entry, name);
        objects.Name(entry.SensesOS[0], $"{name}s");
        Done(entry, "created");
        Done(entry.SensesOS[0], "created");
    }

    private void Complex(ILexEntry entry, ICmObject component)
    {
        if (component == entry || component.OwnerOfClass<ILexEntry>() == entry) throw new StepNotPossible("of itself");
        var isNew = entry.EntryRefsOS.All(r => r.RefType != LexEntryRefTags.krtComplexForm);
        entry.AddComponent(component);
        var reference = entry.EntryRefsOS.First(r => r.RefType == LexEntryRefTags.krtComplexForm);
        if (isNew) objects.Name(reference, $"{objects.NameOf(entry)}c");
        Done(reference, isNew ? "created" : "changed");
    }

    private void Variant(ILexEntry entry, ICmObject main, string type)
    {
        if (main is not IVariantComponentLexeme lexeme || main == entry || main.OwnerOfClass<ILexEntry>() == entry) throw new StepNotPossible("of itself");
        var reference = entry.MakeVariantOf(lexeme, type == "none" ? null : objects.Get<ILexEntryType>(type));
        objects.Name(reference, $"{objects.NameOf(entry)}v{reference.IndexInOwner}");
        Done(reference, "created");
    }

    private void Relation(string name, ILexRefType type, ICmObject first, ICmObject second)
    {
        var relation = cache.ServiceLocator.GetInstance<ILexReferenceFactory>().Create();
        type.MembersOC.Add(relation);
        foreach (var target in new[] { first, second })
        {
            if (!objects.Targets(relation, objects.Fields.Of(relation.ClassID).Single(f => f.Name == "Targets")).Contains(target)) throw new StepNotPossible("not offered");
            relation.TargetsRS.Add(target);
        }
        if (first == second) throw new StepNotPossible("with itself");
        objects.Name(relation, name);
        Done(relation, "created");
    }

    private void PartOfSpeech(ILexSense sense, string name)
    {
        var type = sense.GetDesiredMsaType();
        sense.SandboxMSA = new SandboxGenericMSA { MsaType = type, MainPOS = name == "none" ? null : objects.Get<IPartOfSpeech>(name) };
        Done(sense, "(part of speech)", name == "none" ? "cleared" : "changed");
    }

    /// <summary>As FieldWorks' chooser does: a stem that becomes an affix needs a form of the other class.</summary>
    private void MorphType(ILexEntry entry, IMoMorphType type)
    {
        if (entry.LexemeFormOA is not { } old || old.MorphTypeRA == type) throw new StepNotPossible("no change");
        if (type.IsStemType == old is IMoStemAllomorph) old.MorphTypeRA = type;
        else
        {
            IMoForm form = type.IsStemType ? cache.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create() : cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create();
            entry.ReplaceMoForm(old, form);
            form.MorphTypeRA = type;
            objects.Name(form, $"{objects.NameOf(entry)}f");
        }
        Done(entry.LexemeFormOA!, "MorphType", "changed");
    }

    private void Swap(ILexEntry entry, IMoForm allomorph)
    {
        if (allomorph.Owner != entry || entry.LexemeFormOA is not { } old || old == allomorph) throw new StepNotPossible("not its own");
        Done(old, "swapped");
        entry.AlternateFormsOS.Insert(allomorph.IndexInOwner, old);
        entry.LexemeFormOA = allomorph;
    }

    private void Split(ILexSense sense, string name)
    {
        Done(sense, "split off");
        sense.Entry.MoveSenseToCopy(sense);
        objects.Name(sense.Entry, name);
    }

    private void Picture(string name, ILexSense sense, string file)
    {
        var path = Path.Combine(Path.GetTempPath(), "SyncChecks", $"{file}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path)) File.WriteAllBytes(path, [.. "picture "u8, (byte)file[^1]]);
        var picture = cache.ServiceLocator.GetInstance<ICmPictureFactory>().Create();
        sense.PicturesOS.Add(picture);
        picture.UpdatePicture(path, TsStringUtils.MakeString("caption", cache.DefaultVernWs), CmFolderTags.LocalPictures, cache.DefaultVernWs);
        objects.Name(picture, name);
        Done(picture, "created");
    }

    private void WritingSystem(string[] words)
    {
        var (how, tag, vernacular) = (words[1], words[2], words[3] == "vernacular");
        var all = cache.ServiceLocator.WritingSystems;
        cache.ServiceLocator.WritingSystemManager.GetOrSet(tag, out CoreWritingSystemDefinition ws);
        var current = vernacular ? all.CurrentVernacularWritingSystems : all.CurrentAnalysisWritingSystems;
        switch (how)
        {
            case "hide":
                if (current.Count < 2 || !current.Remove(ws)) throw new StepNotPossible("is the only one, or isn't shown");
                break;
            case "show" when !current.Contains(ws):
                if (vernacular) all.AddToCurrentVernacularWritingSystems(ws); else all.AddToCurrentAnalysisWritingSystems(ws);
                break;
            case "first" when current.Contains(ws) && current[0] != ws:
                current.Remove(ws);
                current.Insert(0, ws);
                break;
            case "abbreviate" when current.Contains(ws):
                ws.Abbreviation = words[4];
                break;
            default: throw new StepNotPossible("no change");
        }
        _done.Add(new("writing system", how, default));
    }
}
