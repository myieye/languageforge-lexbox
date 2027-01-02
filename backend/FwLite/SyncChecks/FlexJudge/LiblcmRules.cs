using System.Collections.Concurrent;
using LcmCrdt.Data;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.DomainServices;
using SyncChecks.GeneratedProjects;

namespace SyncChecks.FlexJudge;

/// <summary>Rules that liblcm knows, but doesn't enforce on code that sets properties directly. FLEx's screens keep to them.</summary>
public class LiblcmRules(LcmCache cache)
{
    private static readonly ConcurrentDictionary<Type, ClassOwnershipStatus> OwnershipByClass = [];

    private readonly ProjectEditor _project = new(cache, "read-only");
    private readonly List<Complaint> _complaints = [];

    /// <param name="cache">Of a copy, because reassigning homograph numbers changes it</param>
    public static IReadOnlyList<Complaint> Judge(LcmCache cache, ProjectSnapshot fwLite)
    {
        var rules = new LiblcmRules(cache);
        foreach (var obj in cache.ServiceLocator.ObjectRepository.AllInstances().ToArray())
        {
            rules.JudgeOwner(obj);
            if (obj is ILexEntry or ILexEntryRef or ILexSense or ILexExampleSentence or ICmTranslation or ICmPicture or IMoForm or IMoMorphSynAnalysis)
                rules.JudgeReferences(obj);
        }
        rules.JudgeHeadwords(fwLite);
        rules.JudgeHomographNumbers();
        return rules._complaints;
    }

    private void Add(string rule, ICmObject about, string? details = null) => _complaints.Add(new($"liblcm: {rule}", $"{about.Guid} {details}".Trim()));

    private void JudgeOwner(ICmObject obj)
    {
        // Every class says whether its objects need an owner, but no public interface has it
        var status = OwnershipByClass.GetOrAdd(obj.GetType(), type => (ClassOwnershipStatus)type.GetProperty("OwnershipStatus")!.GetValue(obj)!);
        if (status == ClassOwnershipStatus.kOwnerRequired && obj.Owner is null) Add($"{obj.ClassName} without an owner", obj);
        if (status == ClassOwnershipStatus.kOwnerProhibited && obj.Owner is not null) Add($"{obj.ClassName} with an owner", obj);
    }

    /// <summary>Whether every reference is to something that FLEx would let the user choose there.</summary>
    private void JudgeReferences(ICmObject obj)
    {
        foreach (var property in _project.Model.GetFields(obj.ClassID, true, (int)CellarPropertyTypeFilter.AllReference))
        {
            if (_project.Model.get_IsVirtual(property)) continue;
            var targets = _project.TypeOf(property) == CellarPropertyType.ReferenceAtomic
                ? _project.Data.get_ObjectProp(obj.Hvo, property) is var target and not 0 ? [target] : []
                : _project.Data.VecProp(obj.Hvo, property);
            // FLEx never makes such a form, and much of its code reads the type without checking
            if (targets.Length == 0 && property == MoFormTags.kflidMorphType) Add($"{obj.ClassName} without a morph type", obj);
            if (targets.Length == 0) continue;
            // For these two, belonging to the right list or class isn't enough
            var isAllowed = property is MoFormTags.kflidMorphType or LexSenseTags.kflidMorphoSyntaxAnalysis
                ? obj.ReferenceTargetCandidates(property).Select(c => c.Hvo).ToHashSet().Contains
                : obj.ReferenceTargetOwner(property) is ICmPossibilityList list
                    ? hvo => (cache.ServiceLocator.GetObject(hvo) as ICmPossibility)?.OwningList == list
                    : (Func<int, bool>)(_ => true);
            foreach (var hvo in targets.Where(t => !isAllowed(t)))
                Add($"{obj.ClassName}.{_project.Model.GetFieldName(property)} refers to something FLEx doesn't offer", obj, cache.ServiceLocator.GetObject(hvo).Guid.ToString());
        }
    }

    /// <summary>Whether both sides show the same headword. FLEx also shows a homograph number, which <see cref="JudgeHomographNumbers"/> is about.</summary>
    private void JudgeHeadwords(ProjectSnapshot fwLite)
    {
        var morphTypes = fwLite.MorphTypes.ToDictionary(m => m.Kind);
        var entries = cache.ServiceLocator.GetInstance<ILexEntryRepository>();
        foreach (var entry in fwLite.Entries)
        {
            if (!entries.TryGetObject(entry.Id, out var lexEntry)) continue;
            foreach (var ws in fwLite.WritingSystems.Vernacular.Where(ws => !ws.IsAudio).Select(ws => ws.WsId))
            {
                var shown = entry.HeadwordWithTokens(ws, morphTypes.GetValueOrDefault(entry.MorphType));
                var inFlex = StringServices.HeadWordForWsAndHn(lexEntry, _project.Ws(ws.Code), 0, "").Text ?? "";
                if (shown.Normalize() != inFlex.Trim().Normalize()) Add("another headword than in FwLite", lexEntry, $"{ws.Code}: '{inFlex}', '{shown}'");
            }
        }
    }

    /// <summary>What "Reassign homograph numbers" in FLEx would change.</summary>
    private void JudgeHomographNumbers()
    {
        var repository = cache.ServiceLocator.GetInstance<ILexEntryRepository>();
        var before = repository.AllInstances().ToDictionary(e => e, e => e.HomographNumber);
        repository.ResetHomographs(null);
        foreach (var (entry, _) in before.Where(e => e.Key.HomographNumber != e.Value)) Add("wrong homograph number", entry);
    }
}
