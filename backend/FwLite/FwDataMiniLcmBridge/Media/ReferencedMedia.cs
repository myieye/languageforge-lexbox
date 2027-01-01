using FwDataMiniLcmBridge.Api;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Media;

internal static class ReferencedMedia
{
    private static readonly int[] ClassesWithAudio =
    [
        LexEntryTags.kClassId, LexSenseTags.kClassId, LexExampleSentenceTags.kClassId, CmTranslationTags.kClassId,
        MoFormTags.kClassId, LexPronunciationTags.kClassId, LexEtymologyTags.kClassId, LexExtendedNoteTags.kClassId,
        CmPictureTags.kClassId, LexEntryRefTags.kClassId, LexReferenceTags.kClassId, ReversalIndexEntryTags.kClassId,
        CmPossibilityTags.kClassId, // and its subclasses: parts of speech, semantic domains
    ];

    /// <summary>
    /// The files that pictures and recordings in the dictionary refer to, whether they exist or not.
    /// Projects often come without some of them.
    /// </summary>
    /// <param name="cache">the project</param>
    /// <param name="linkedFilesFolder">see <see cref="IMediaAdapter.LinkedFilesFolder"/></param>
    internal static IEnumerable<string> ReferencedMediaPaths(this LcmCache cache, string linkedFilesFolder)
    {
        var files = cache.ServiceLocator.GetInstance<ICmFileRepository>().AllInstances()
            .Where(file => !string.IsNullOrEmpty(file.InternalPath))
            .Select(file => LinkedFilesRelativePathHelper.GetFullPathFromRelativeLFPath(file.InternalPath, linkedFilesFolder));
        return files.Concat(cache.AudioPaths(linkedFilesFolder));
    }

    /// <summary>Recordings have no object of their own, only their file name as the text of an audio writing system.</summary>
    private static IEnumerable<string> AudioPaths(this LcmCache cache, string linkedFilesFolder)
    {
        int[] audioWritingSystems = [.. cache.ServiceLocator.WritingSystems.AllWritingSystems
            .Select(ws => ws.Handle)
            .Where(ws => cache.GetWritingSystemId(ws).IsAudio)];
        if (audioWritingSystems.Length == 0) yield break;

        var folder = Path.Combine(linkedFilesFolder, FwDataMiniLcmApi.AudioVisualFolder);
        var metaData = cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        var objects = cache.ServiceLocator.GetInstance<ICmObjectRepository>();
        var fieldsByClass = new Dictionary<int, int[]>();
        foreach (var obj in ClassesWithAudio.SelectMany(objects.AllInstances))
        {
            if (!fieldsByClass.TryGetValue(obj.ClassID, out var fields))
            {
                fields = [.. metaData.GetFields(obj.ClassID, true, (int)CellarPropertyTypeFilter.AllMulti)
                    .Where(field => !metaData.get_IsVirtual(field))];
                fieldsByClass[obj.ClassID] = fields;
            }
            foreach (var field in fields)
            {
                foreach (var ws in audioWritingSystems)
                {
                    var name = cache.DomainDataByFlid.get_MultiStringAlt(obj.Hvo, field, ws)?.Text;
                    if (!string.IsNullOrEmpty(name)) yield return Path.Combine(folder, name);
                }
            }
        }
    }
}
