using System.Runtime.CompilerServices;
using MiniLcm.Culture;
using MiniLcm.Filtering;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;

namespace FwDataMiniLcmBridge.Api;

/// <summary>Reads the texts of custom fields without adding empty ones or copying them into a model</summary>
internal static class CustomFieldTexts
{
    internal static ITsString GetString(ICmObject obj, int flid)
    {
        lock (obj.Cache) return obj.Cache.DomainDataByFlid.get_StringProp(obj.Hvo, flid);
    }

    /// <summary>
    /// Null where there is no value. liblcm has no public way to ask for one without adding it.
    /// It adds values on other threads too while it loads objects, and locks the cache for that.
    /// </summary>
    internal static ITsMultiString? FindMultiString(ICmObject obj, int flid)
    {
        lock (obj.Cache) return (ITsMultiString?)CustomProperties(obj.Cache).GetValueOrDefault(Tuple.Create(obj, flid));
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field)]
    private static extern ref readonly Dictionary<Tuple<ICmObject, int>, object> CustomProperties(LcmCache cache);

    /// <summary>See <see cref="EntryFilterMapProvider{T}.EntryCustomFields"/></summary>
    internal static string PlainText(ICmObject obj, int flid)
    {
        const string separator = EntryFilterMapProvider<ILexEntry>.TranslationSeparator;
        return string.Join(separator, Texts(obj, flid).Select(t => t.IsAudio ? separator : t.Text));
    }

    internal static bool AnyContains(ICmObject obj, IEnumerable<int> flids, string query, bool matchDiacritics) =>
        flids.SelectMany(flid => Texts(obj, flid)).Any(t => !t.IsAudio && t.Text.ContainsDiacriticMatch(query, matchDiacritics));

    private static IEnumerable<(string Text, bool IsAudio)> Texts(ICmObject obj, int flid)
    {
        if ((CellarPropertyType)obj.Cache.MetaDataCacheAccessor.GetFieldType(flid) == CellarPropertyType.String)
        {
            // It has the writing system of its first part, see CustomFieldValues.SingleTextWs
            if (GetString(obj, flid) is { Length: > 0 } text)
                yield return (text.Text, IsAudio(obj.Cache, TsStringUtils.GetWsOfRun(text, 0)));
            yield break;
        }
        if (FindMultiString(obj, flid) is not { } texts) yield break;
        for (var i = 0; i < texts.StringCount; i++)
        {
            var text = texts.GetStringFromIndex(i, out var ws);
            if (text is { Length: > 0 }) yield return (text.Text, IsAudio(obj.Cache, ws));
        }
    }

    private static bool IsAudio(LcmCache cache, int ws) => cache.GetWritingSystemId(ws).IsAudio;
}
