using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Api;

public static class MorphoSyntaxExtensions
{
    /// <summary>For before a delete or merge in this entry, which would otherwise break the MSAs that it shares with other entries</summary>
    public static void KeepMsasWithinTheirEntries(this ILexEntry entry)
    {
        var used = entry.AllSenses.Select(s => s.MorphoSyntaxAnalysisRA).OfType<IMoMorphSynAnalysis>();
        foreach (var msa in entry.MorphoSyntaxAnalysesOC.Union(used).ToArray()) KeepMsaWithinItsEntry(msa);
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
                foreach (var user in users) user.MorphoSyntaxAnalysisRA = copy;
            }
            else
            {
                // Setting a copy would make liblcm delete it, and the links from texts that name only the MSA with it
                users.Key.MorphoSyntaxAnalysesOC.Add(msa);
            }
        }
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

    public static void SetMsaPartOfSpeech(this IMoMorphSynAnalysis msa, IPartOfSpeech? pos)
    {
        ArgumentNullException.ThrowIfNull(msa);

        switch (msa.ClassID)
        {
            case MoDerivAffMsaTags.kClassId:
                //todo there's a toPartofSpeech in the msa, not sure what we do with that.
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
