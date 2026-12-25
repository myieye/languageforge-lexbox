using System.Text.RegularExpressions;
using MiniLcm.Models;
using SIL.WritingSystems;

namespace MiniLcm;

/// <summary>
/// Which recordings belong to which texts, and what the audio writing system of a text is.
/// The same rule as in frontend/viewer/src/lib/writing-system/join-audio.ts. Both are tested with AudioWritingSystemCases.json.
/// </summary>
public static partial class AudioWritingSystems
{
    /// <summary>
    /// The audio writing systems that could be added for vernacular texts without one, in project order.
    /// The ID only depends on the text's, so devices that add it while offline end up with the same one.
    /// </summary>
    public static WritingSystem[] FindMissing(WritingSystems writingSystems)
    {
        var recorded = writingSystems.Vernacular.Where(ws => ws.IsAudio).Select(ws => SpokenForm(ws.WsId)).ToHashSet();
        return [.. writingSystems.Vernacular
            .Where(ws => !ws.IsAudio && !recorded.Contains(SpokenForm(ws.WsId)))
            .Select(ws => AudioIdFor(ws.WsId))
            .OfType<WritingSystemId>()
            .Distinct()
            .Where(id => !recorded.Contains(SpokenForm(id)))
            .Select(id => Create(id, FindTextFor(id, writingSystems.Vernacular, ws => ws.WsId)!, writingSystems.Analysis))];
    }

    /// <summary>Adds the audio writing system, unless there is already one for the same texts.</summary>
    public static async Task<WritingSystem> TurnOnAudio(this IMiniLcmApi api, WritingSystemId audioWsId)
    {
        var writingSystems = await api.GetWritingSystems();
        var missing = FindMissing(writingSystems).FirstOrDefault(ws => ws.WsId == audioWsId);
        if (missing is not null)
        {
            // Where FieldWorks puts it too: right behind its text, so it never becomes the default
            var all = writingSystems.Vernacular;
            var index = Array.IndexOf(all, FindTextFor(missing.WsId, all, ws => ws.WsId));
            return await api.CreateWritingSystem(missing, new(all[index].WsId, all.ElementAtOrDefault(index + 1)?.WsId));
        }

        return writingSystems.Vernacular.FirstOrDefault(ws => ws.IsAudio && SpokenForm(ws.WsId) == SpokenForm(audioWsId))
            ?? throw new ArgumentException($"'{audioWsId}' is not the audio writing system of a vernacular text", nameof(audioWsId));
    }

    /// <summary>
    /// The audio writing system that FieldWorks would add for a text. It keeps the region and variant,
    /// but not the script, nor what marks IPA: liblcm can't load a writing system that is both audio and IPA.
    /// </summary>
    public static WritingSystemId? AudioIdFor(WritingSystemId text)
    {
        if (text == WritingSystemId.Default || !IetfLanguageTag.TryGetParts(text.Code, out var language, out var script, out var region, out var variants)
            || string.IsNullOrEmpty(language)) return null;
        var parts = WithoutScriptName(language, script, variants?.Split('-') ?? []);
        var isIpa = parts.Contains(WellKnownSubtags.IpaVariant, StringComparer.OrdinalIgnoreCase);
        string[] kept = isIpa ? [.. parts.Where(part => part.ToLowerInvariant() is not ("fonipa" or "etic" or "emic"))] : parts;
        string[] privateUse = kept.Contains("x", StringComparer.OrdinalIgnoreCase) ? [] : ["x"];
        string?[] all = [language, WellKnownSubtags.AudioScript, region, .. kept, .. privateUse, WellKnownSubtags.AudioPrivateUse];
        return new WritingSystemId(string.Join('-', all.Where(part => !string.IsNullOrEmpty(part)))).WithStandardCapitals();
    }

    /// <summary>The text that an audio writing system is made from: the first that isn't IPA, if there is one</summary>
    public static T? FindTextFor<T>(WritingSystemId audio, IEnumerable<T> all, Func<T, WritingSystemId> getId) where T : class
    {
        return all.Where(ws => !getId(ws).IsAudio && AudioIdFor(getId(ws)) == audio)
            .OrderByDescending(ws => SpokenForm(getId(ws)) == SpokenForm(audio))
            .FirstOrDefault();
    }

    /// <summary>
    /// What a recording and a text must share to belong together: language, region and variant, but not the script.
    /// "sr-Zxxx-x-audio", "sr-Latn" and "sr-Cyrl" all give "sr".
    /// </summary>
    public static string SpokenForm(WritingSystemId wsId)
    {
        var match = PrivateUseRegex().Match(wsId.Code.ToLowerInvariant());
        var withoutScript = ScriptRegex().Replace(match.Groups[1].Value, "$1");
        var script = match.Groups[1].Value.Split('-').Contains("qaaa") ? "qaaa" : null;
        var parts = WithoutScriptName(withoutScript.Split('-')[0], script, ["x", .. match.Groups[2].Value.Split('-', StringSplitOptions.RemoveEmptyEntries)])
            .Where(part => part != WellKnownSubtags.AudioPrivateUse).ToArray();
        string[] all = [withoutScript, .. parts is ["x"] ? [] : parts];
        return string.Join('-', all.Where(part => part != ""));
    }

    /// <summary>
    /// FieldWorks writes a script that has no code as Qaaa, with a name of four letters behind the x: seh-Qaaa-x-Kala.
    /// An unlisted language has its own name there first: qaa-Qaaa-x-abc-Kala.
    /// </summary>
    private static string[] WithoutScriptName(string language, string? script, string[] variants)
    {
        if (!"Qaaa".Equals(script, StringComparison.OrdinalIgnoreCase)) return variants;
        var index = Array.FindIndex(variants, part => part is "x" or "X") + 1;
        if (index == 0) return variants;
        if ("qaa".Equals(language, StringComparison.OrdinalIgnoreCase) && IsName(variants.ElementAtOrDefault(index), 2, 8)) index++;
        return IsName(variants.ElementAtOrDefault(index), 4, 4)
            ? [.. variants[..index], .. variants[(index + 1)..]]
            : variants;

        static bool IsName(string? part, int min, int max) => part is not null && part.Length >= min && part.Length <= max && part.All(char.IsAsciiLetter);
    }

    private static WritingSystem Create(WritingSystemId wsId, WritingSystem text, WritingSystem[] analysis)
    {
        // FieldWorks has one definition for both lists, so an analysis one with this ID decides the details
        var source = analysis.FirstOrDefault(ws => ws.WsId == wsId) ?? text;
        return new WritingSystem
        {
            Id = Guid.NewGuid(),
            WsId = wsId,
            Type = WritingSystemType.Vernacular,
            // Both can be empty in FieldWorks, but are required. A code that stands in for a missing name must be this one's own
            Name = source.HasName() ? source.Name : wsId.Code,
            Abbreviation = string.IsNullOrEmpty(source.Abbreviation) ? source.WsId.Code : source.Abbreviation,
            Font = source.Font,
        };
    }

    [GeneratedRegex("^(.*?)(?:(?:^|-)x-(.*))?$")]
    private static partial Regex PrivateUseRegex();

    // The script comes right after the language, which can have extensions, e.g. zh-yue-hant
    [GeneratedRegex("^([a-z]{2,3}(?:-[a-z]{3}){0,3}|[a-z]{4,8})-[a-z]{4}(?=-|$)")]
    private static partial Regex ScriptRegex();
}
