using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Api;

public static class MorphoSyntaxExtensions
{
    /// <summary>
    /// Changes the part of speech of this sense only, keeping all other grammatical info that is valid for it.
    /// Senses with equal grammatical info share one MSA, so a shared MSA is copied first.
    /// liblcm's SandboxMSA also leaves other senses alone, but it only keeps some of the fields.
    /// </summary>
    public static void SetPartOfSpeech(this ILexSense sense, IPartOfSpeech? pos)
    {
        var msa = sense.MorphoSyntaxAnalysisRA;
        if (msa is null)
        {
            if (pos is not null) sense.SandboxMSA = SandboxGenericMSA.Create(sense.GetDesiredMsaType(), pos);
            return;
        }
        if (msa.GetPartOfSpeech() == pos) return;

        var entry = sense.Entry;
        if (entry.AllSenses.Any(other => other != sense && other.MorphoSyntaxAnalysisRA == msa))
        {
            msa = CopyMsa(msa, entry);
            // the setter moves the text analyses of this sense to the copy
            sense.MorphoSyntaxAnalysisRA = msa;
        }

        SetMsaPartOfSpeech(msa, pos);
        RemoveInvalidGrammaticalInfo(msa, pos);

        var equalMsa = entry.MorphoSyntaxAnalysesOC.FirstOrDefault(other => other != msa && HasEqualGrammaticalInfo(msa, other));
        if (equalMsa is not null) ReplaceMsa(msa, equalMsa);
    }

    private static IMoMorphSynAnalysis CopyMsa(IMoMorphSynAnalysis source, ILexEntry entry)
    {
        var services = source.Cache.ServiceLocator;
        IMoMorphSynAnalysis copy = source.ClassID switch
        {
            MoDerivAffMsaTags.kClassId => services.GetInstance<IMoDerivAffMsaFactory>().Create(),
            MoDerivStepMsaTags.kClassId => services.GetInstance<IMoDerivStepMsaFactory>().Create(),
            MoInflAffMsaTags.kClassId => services.GetInstance<IMoInflAffMsaFactory>().Create(),
            MoStemMsaTags.kClassId => services.GetInstance<IMoStemMsaFactory>().Create(),
            MoUnclassifiedAffixMsaTags.kClassId => services.GetInstance<IMoUnclassifiedAffixMsaFactory>().Create(),
            _ => throw new NotSupportedException($"Cannot copy MSA of unknown type: {source.ClassID}")
        };
        entry.MorphoSyntaxAnalysesOC.Add(copy);

        var data = source.Cache.DomainDataByFlid;
        foreach (var field in GetReferenceFields(source))
        {
            var targets = GetReferences(source, field);
            if (IsAtomic(source, field)) data.SetObjProp(copy.Hvo, field, targets.SingleOrDefault());
            else data.Replace(copy.Hvo, field, 0, 0, targets, targets.Length);
        }
        foreach (var (features, setFeatures) in GetFeatures(source, copy))
        {
            if (features is null) continue;
            var copiedFeatures = services.GetInstance<IFsFeatStrucFactory>().Create();
            setFeatures(copiedFeatures);
            features.SetCloneProperties(copiedFeatures);
        }
        copy.GlossString = source.GlossString;
        copy.LiftResidue = source.LiftResidue;
        return copy;
    }

    private static IEnumerable<(IFsFeatStruc? Features, Action<IFsFeatStruc?> SetOnTarget)> GetFeatures(
        IMoMorphSynAnalysis source, IMoMorphSynAnalysis target)
    {
        return (source, target) switch
        {
            (IMoStemMsa from, IMoStemMsa to) => [(from.MsFeaturesOA, f => to.MsFeaturesOA = f)],
            (IMoInflAffMsa from, IMoInflAffMsa to) => [(from.InflFeatsOA, f => to.InflFeatsOA = f)],
            (IMoDerivAffMsa from, IMoDerivAffMsa to) =>
            [
                (from.FromMsFeaturesOA, f => to.FromMsFeaturesOA = f),
                (from.ToMsFeaturesOA, f => to.ToMsFeaturesOA = f)
            ],
            (IMoDerivStepMsa from, IMoDerivStepMsa to) =>
            [
                (from.MsFeaturesOA, f => to.MsFeaturesOA = f),
                (from.InflFeatsOA, f => to.InflFeatsOA = f)
            ],
            _ => []
        };
    }

    private static int[] GetReferenceFields(IMoMorphSynAnalysis msa)
    {
        var metaData = msa.Cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        return [.. metaData.GetFields(msa.ClassID, true, (int)CellarPropertyTypeFilter.AllReference)
            .Where(field => !metaData.get_IsVirtual(field))];
    }

    private static bool IsAtomic(IMoMorphSynAnalysis msa, int field) =>
        msa.Cache.MetaDataCacheAccessor.GetFieldType(field) == (int)CellarPropertyType.ReferenceAtomic;

    private static int[] GetReferences(IMoMorphSynAnalysis msa, int field)
    {
        var data = msa.Cache.DomainDataByFlid;
        if (IsAtomic(msa, field))
        {
            var target = data.get_ObjectProp(msa.Hvo, field);
            return target == 0 ? [] : [target];
        }
        return [.. Enumerable.Range(0, data.get_VecSize(msa.Hvo, field)).Select(i => data.get_VecItem(msa.Hvo, field, i))];
    }

    /// <summary>
    /// liblcm already removed the inflection class, stem name and features that belong to the old part of speech,
    /// but not the slots, nor features left over from a part of speech that was cleared earlier.
    /// </summary>
    private static void RemoveInvalidGrammaticalInfo(IMoMorphSynAnalysis msa, IPartOfSpeech? pos)
    {
        switch (msa)
        {
            case IMoInflAffMsa inflectional:
                var validSlots = pos?.AllAffixSlots.ToHashSet() ?? [];
                foreach (var slot in inflectional.SlotsRC.Where(slot => !validSlots.Contains(slot)).ToArray())
                    inflectional.SlotsRC.Remove(slot);
                if (!KeepValidFeatures(inflectional.InflFeatsOA, pos)) inflectional.InflFeatsOA = null;
                break;
            case IMoStemMsa stem:
                if (!KeepValidFeatures(stem.MsFeaturesOA, pos)) stem.MsFeaturesOA = null;
                break;
            case IMoDerivAffMsa derivational:
                if (!KeepValidFeatures(derivational.FromMsFeaturesOA, pos)) derivational.FromMsFeaturesOA = null;
                break;
        }
    }

    /// <returns>false if nothing is left</returns>
    private static bool KeepValidFeatures(IFsFeatStruc? features, IPartOfSpeech? pos)
    {
        if (features is null) return false;
        // like liblcm: without a part of speech there is nothing to check against
        if (pos is null) return true;
        var validFeatures = new HashSet<IFsFeatDefn>();
        for (var current = pos; current is not null; current = current.Owner as IPartOfSpeech)
            validFeatures.UnionWith(current.InflectableFeatsRC);
        foreach (var spec in features.FeatureSpecsOC.Where(spec => !validFeatures.Contains(spec.FeatureRA)).ToArray())
            features.FeatureSpecsOC.Remove(spec);
        return features.FeatureSpecsOC.Count > 0 || features.FeatureDisjunctionsOC.Count > 0;
    }

    private static bool HasEqualGrammaticalInfo(IMoMorphSynAnalysis msa, IMoMorphSynAnalysis other)
    {
        return msa.ClassID == other.ClassID
            // liblcm can't compare these
            && msa is not IMoDerivStepMsa
            && msa.EqualsMsa(other)
            // EqualsMsa ignores some fields, e.g. the stratum
            && (msa.GlossString ?? "") == (other.GlossString ?? "")
            && GetReferenceFields(msa).All(field => GetReferences(msa, field).ToHashSet().SetEquals(GetReferences(other, field)));
    }

    private static void ReplaceMsa(IMoMorphSynAnalysis msa, IMoMorphSynAnalysis replacement)
    {
        // Text analyses go first: liblcm deletes the MSA once no sense or ad hoc rule uses it.
        foreach (var bundle in msa.ReferringObjects.OfType<IWfiMorphBundle>()) bundle.MsaRA = replacement;
        DomainObjectServices.ReplaceReferences(msa, replacement);
        if (msa.IsValidObject) msa.Delete();
    }

    private static void SetMsaPartOfSpeech(IMoMorphSynAnalysis msa, IPartOfSpeech? pos)
    {
        switch (msa.ClassID)
        {
            case MoDerivAffMsaTags.kClassId:
                ((IMoDerivAffMsa)msa).FromPartOfSpeechRA = pos;
                break;
            case MoDerivStepMsaTags.kClassId:
                ((IMoDerivStepMsa)msa).PartOfSpeechRA = pos;
                break;
            case MoInflAffMsaTags.kClassId:
                ((IMoInflAffMsa)msa).PartOfSpeechRA = pos;
                break;
            case MoStemMsaTags.kClassId:
                ((IMoStemMsa)msa).PartOfSpeechRA = pos;
                break;
            case MoUnclassifiedAffixMsaTags.kClassId:
                ((IMoUnclassifiedAffixMsa)msa).PartOfSpeechRA = pos;
                break;
            default:
                throw new NotSupportedException($"Cannot set part of speech for MSA of unknown type: {msa.ClassID}");
        }
    }

    public static IPartOfSpeech? GetPartOfSpeech(this IMoMorphSynAnalysis msa)
    {
        ArgumentNullException.ThrowIfNull(msa);
        switch (msa.ClassID)
        {
            case MoDerivAffMsaTags.kClassId:
                return ((IMoDerivAffMsa)msa).FromPartOfSpeechRA;
            case MoDerivStepMsaTags.kClassId:
                return ((IMoDerivStepMsa)msa).PartOfSpeechRA;
            case MoInflAffMsaTags.kClassId:
                return ((IMoInflAffMsa)msa).PartOfSpeechRA;
            case MoStemMsaTags.kClassId:
                return ((IMoStemMsa)msa).PartOfSpeechRA;
            case MoUnclassifiedAffixMsaTags.kClassId:
                return ((IMoUnclassifiedAffixMsa)msa).PartOfSpeechRA;
            default:
                return null;
        }
    }
    public static Guid? GetPartOfSpeechId(this IMoMorphSynAnalysis msa)
    {
        return msa.GetPartOfSpeech()?.Guid;
    }
}
