using SIL.LCModel;
using SIL.LCModel.Application;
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
        KeepMsaWithinItsEntry(msa);
        msa = sense.MorphoSyntaxAnalysisRA;

        if (entry.AllSenses.Any(other => other != sense && other.MorphoSyntaxAnalysisRA == msa))
        {
            msa = CopyMsa(msa, entry);
            sense.SetCopy(msa);
        }

        SetMsaPartOfSpeech(msa, pos);
        RemoveInvalidGrammaticalInfo(msa, pos);

        MergeIntoEqualMsa(sense);
    }

    /// <summary>
    /// Gives a new sense what FLEx's "&lt;Not Sure&gt;" stands for. FLEx's parser only knows entries with an MSA.
    /// Not for old senses without one: the next sync would then change all of them.
    /// </summary>
    public static void AddEmptyGrammaticalInfo(this ILexSense sense)
    {
        // SandboxMSA throws for these (LIFT imports can create them)
        if (sense.Entry.MorphoSyntaxAnalysesOC.Any(msa => msa is IMoDerivStepMsa)) return;
        var isAffix = sense.Entry.PrimaryMorphType?.IsAffixType == true;
        sense.SandboxMSA = new SandboxGenericMSA { MsaType = isAffix ? MsaType.kUnclassified : MsaType.kStem };
    }

    /// <summary>
    /// Moves the sense to another entry and gives it and its subsenses MSAs there.
    /// liblcm only does that when a top level sense stays one, and then a subsense that shares the MSA loses it.
    /// </summary>
    public static void MoveToEntry(this ILexSense sense, ILexEntry newEntry, Action move)
    {
        var senses = sense.AllSenses.Where(s => s.MorphoSyntaxAnalysisRA is not null).ToArray();
        var textAnalyses = senses.SelectMany(s => s.MorphoSyntaxAnalysisRA.ReferringObjects.OfType<IWfiMorphBundle>()
            .Select(bundle => (bundle, s))).ToArray();

        // before the move, because liblcm deletes an unused MSA through the entry of the sense that used it last
        foreach (var user in senses) KeepMsaWithinItsEntry(user.MorphoSyntaxAnalysisRA);
        KeepMsasThatOnlyTextsName(senses);
        var copies = new List<(ILexSense User, IMoMorphSynAnalysis Msa)>();
        foreach (var users in senses.GroupBy(s => s.MorphoSyntaxAnalysisRA).ToArray())
        {
            // liblcm may replace the first by one of the new entry that it takes for equal, and deletes it then
            var (copy, spare) = (CopyMsa(users.Key, newEntry), CopyMsa(users.Key, newEntry));
            foreach (var user in users)
            {
                user.MorphoSyntaxAnalysisRA = copy;
                copies.Add((user, spare));
            }
        }

        move();

        foreach (var (user, msa) in copies)
        {
            KeepForOtherTextAnalyses(user.MorphoSyntaxAnalysisRA, user);
            user.MorphoSyntaxAnalysisRA = msa;
        }
        foreach (var moved in senses) MergeIntoEqualMsa(moved);
        // liblcm clears the MSA of text analyses without a sense when it deletes an unused one
        foreach (var (bundle, user) in textAnalyses) bundle.MsaRA ??= user.MorphoSyntaxAnalysisRA;
    }

    /// <summary>
    /// Text analyses of a sense that moves get its MSA. liblcm deletes an MSA that no sense uses as soon as one analysis gets another,
    /// and clears it in all others. Those of other senses, or without one, get a copy.
    /// </summary>
    private static void KeepMsasThatOnlyTextsName(ILexSense[] senses)
    {
        var msas = senses.SelectMany(sense => sense.ReferringObjects.OfType<IWfiMorphBundle>()).Select(bundle => bundle.MsaRA).OfType<IMoMorphSynAnalysis>().Distinct().ToArray();
        foreach (var msa in msas) KeepMsaWithinItsEntry(msa);
        foreach (var msa in msas.Where(msa => msa.Owner is ILexEntry && msa.ReferringObjects.All(user => user is IWfiMorphBundle)).ToArray())
        {
            var others = msa.ReferringObjects.OfType<IWfiMorphBundle>().Where(bundle => !senses.Contains(bundle.SenseRA)).ToArray();
            if (others.Length == 0) continue;
            var copy = CopyMsa(msa, (ILexEntry)msa.Owner);
            foreach (var bundle in others) bundle.MsaRA = copy;
        }
    }

    /// <summary>For before a delete in this entry, which would otherwise break the MSAs that it shares with other entries</summary>
    public static void KeepMsasWithinTheirEntries(this ILexEntry entry)
    {
        var used = entry.AllSenses.Select(s => s.MorphoSyntaxAnalysisRA).OfType<IMoMorphSynAnalysis>();
        foreach (var msa in entry.MorphoSyntaxAnalysesOC.Union(used).ToArray()) KeepMsaWithinItsEntry(msa);
    }

    /// <summary>liblcm deletes the MSA once no sense uses it, and clears it in text analyses. Those that aren't of this sense get a copy.</summary>
    private static void KeepForOtherTextAnalyses(IMoMorphSynAnalysis msa, ILexSense sense)
    {
        if (msa.ReferringObjects.OfType<ILexSense>().Any(user => user != sense)) return;
        var others = msa.ReferringObjects.OfType<IWfiMorphBundle>().Where(bundle => bundle.SenseRA != sense).ToArray();
        if (others.Length == 0) return;
        var copy = CopyMsa(msa, sense.Entry);
        foreach (var bundle in others) bundle.MsaRA = copy;
    }

    /// <summary>
    /// Projects can have senses that use an MSA of another entry, because liblcm leaves it there when a subsense moves.
    /// liblcm doesn't expect that: it deletes an MSA as soon as no sense of the owning entry uses it.
    /// </summary>
    private static void KeepMsaWithinItsEntry(IMoMorphSynAnalysis msa)
    {
        var usersElsewhere = msa.ReferringObjects.OfType<ILexSense>().Where(sense => sense.Entry != msa.Owner);
        foreach (var users in usersElsewhere.GroupBy(sense => sense.Entry).ToArray())
        {
            // not CanDelete: whether liblcm counts senses of other entries there depends on its version
            var isNeededByItsEntry = msa.ReferringObjects
                .Any(user => user is ILexSense sense ? sense.Entry == msa.Owner : user is not IWfiMorphBundle);
            if (isNeededByItsEntry)
            {
                var copy = CopyMsa(msa, users.Key);
                foreach (var user in users) user.SetCopy(copy);
            }
            else
            {
                // Setting a copy would make liblcm delete it, and the links from texts that name only the MSA with it
                users.Key.MorphoSyntaxAnalysesOC.Add(msa);
            }
        }
    }

    /// <summary>
    /// The text analyses that have the MSA of the sense get the copy too.
    /// liblcm would also give it to those with another MSA, and delete that if no sense uses it. Others could name it, and it could be what the sense gets next.
    /// </summary>
    private static void SetCopy(this ILexSense sense, IMoMorphSynAnalysis copy)
    {
        var msa = sense.MorphoSyntaxAnalysisRA;
        var otherAnalyses = sense.ReferringObjects.OfType<IWfiMorphBundle>().Where(bundle => bundle.MsaRA is { } other && other != msa).ToArray();
        foreach (var bundle in otherAnalyses) bundle.SenseRA = null;
        sense.MorphoSyntaxAnalysisRA = copy;
        foreach (var bundle in otherAnalyses) bundle.SenseRA = sense;
    }

    private static IMoMorphSynAnalysis CopyMsa(IMoMorphSynAnalysis source, ILexEntry entry)
    {
        var services = source.Cache.ServiceLocator;
        var data = services.GetInstance<ISilDataAccessManaged>();
        var copy = data.MakeNewObject(source.ClassID, entry.Hvo, LexEntryTags.kflidMorphoSyntaxAnalyses, -1);
        foreach (var (field, type) in GetFields(source))
        {
            switch (type)
            {
                case CellarPropertyType.Unicode:
                    data.set_UnicodeProp(copy, field, data.get_UnicodeProp(source.Hvo, field));
                    break;
                case CellarPropertyType.ReferenceAtomic:
                    data.SetObjProp(copy, field, data.get_ObjectProp(source.Hvo, field));
                    break;
                case CellarPropertyType.ReferenceCollection:
                case CellarPropertyType.ReferenceSequence:
                    var targets = data.VecProp(source.Hvo, field);
                    data.Replace(copy, field, 0, 0, targets, targets.Length);
                    break;
                case CellarPropertyType.OwningAtomic:
                    if (GetFeatures(source, field) is not { } features) break;
                    var featuresCopy = data.MakeNewObject(features.ClassID, copy, field, -2);
                    features.SetCloneProperties(services.GetObject(featuresCopy));
                    break;
                default:
                    throw UnsupportedField(source, field, type);
            }
        }
        return (IMoMorphSynAnalysis)services.GetObject(copy);
    }

    /// <summary>Stricter than liblcm's EqualsMsa, which ignores e.g. the stratum: merging must not lose anything</summary>
    private static bool HasEqualGrammaticalInfo(IMoMorphSynAnalysis msa, IMoMorphSynAnalysis other)
    {
        if (msa.ClassID != other.ClassID) return false;
        var data = msa.Cache.ServiceLocator.GetInstance<ISilDataAccessManaged>();
        return GetFields(msa).All(f => f.Type switch
        {
            CellarPropertyType.Unicode =>
                (data.get_UnicodeProp(msa.Hvo, f.Field) ?? "") == (data.get_UnicodeProp(other.Hvo, f.Field) ?? ""),
            CellarPropertyType.ReferenceAtomic =>
                data.get_ObjectProp(msa.Hvo, f.Field) == data.get_ObjectProp(other.Hvo, f.Field),
            CellarPropertyType.ReferenceCollection =>
                data.VecProp(msa.Hvo, f.Field).ToHashSet().SetEquals(data.VecProp(other.Hvo, f.Field)),
            CellarPropertyType.ReferenceSequence =>
                data.VecProp(msa.Hvo, f.Field).SequenceEqual(data.VecProp(other.Hvo, f.Field)),
            CellarPropertyType.OwningAtomic =>
                DomainObjectServices.AreEquivalent(GetFeatures(msa, f.Field), GetFeatures(other, f.Field)),
            _ => throw UnsupportedField(msa, f.Field, f.Type)
        });
    }

    /// <summary>All stored fields, read from the model so that none is forgotten</summary>
    private static IEnumerable<(int Field, CellarPropertyType Type)> GetFields(IMoMorphSynAnalysis msa)
    {
        var metaData = msa.Cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        return metaData.GetFields(msa.ClassID, true, (int)CellarPropertyTypeFilter.All)
            // lower ids are the object's own class, guid and owner
            .Where(field => field >= 200 && !metaData.get_IsVirtual(field))
            .Select(field => (field, (CellarPropertyType)metaData.GetFieldType(field)));
    }

    /// <summary>The only objects an MSA owns are feature structures</summary>
    private static IFsFeatStruc? GetFeatures(IMoMorphSynAnalysis msa, int field)
    {
        var services = msa.Cache.ServiceLocator;
        var features = services.GetInstance<ISilDataAccessManaged>().get_ObjectProp(msa.Hvo, field);
        return features == 0 ? null : (IFsFeatStruc)services.GetObject(features);
    }

    private static NotSupportedException UnsupportedField(IMoMorphSynAnalysis msa, int field, CellarPropertyType type) =>
        new($"Unsupported field {field} ({type}) on {msa.ClassName}");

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

    private static void MergeIntoEqualMsa(ILexSense sense)
    {
        var msa = sense.MorphoSyntaxAnalysisRA;
        if (!CanBeMerged(msa)) return;
        var equalMsa = sense.Entry.MorphoSyntaxAnalysesOC
            .FirstOrDefault(other => other != msa && CanBeMerged(other) && HasEqualGrammaticalInfo(msa, other));
        if (equalMsa is null) return;

        // The setter only moves the text analyses of this sense. The rest goes first, because liblcm deletes the MSA once no sense uses it.
        if (!msa.ReferringObjects.OfType<ILexSense>().Any(user => user != sense))
        {
            foreach (var bundle in msa.ReferringObjects.OfType<IWfiMorphBundle>()) bundle.MsaRA = equalMsa;
        }
        sense.MorphoSyntaxAnalysisRA = equalMsa;
    }

    /// <summary>Ad hoc rules name specific MSAs, so merging one of those would change what the rule applies to</summary>
    private static bool CanBeMerged(IMoMorphSynAnalysis msa) =>
        msa.ReferringObjects.All(source => source is ILexSense or IWfiMorphBundle);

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
