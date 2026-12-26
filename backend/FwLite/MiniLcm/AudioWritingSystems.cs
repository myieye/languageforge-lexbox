using MiniLcm.Models;
using SIL.WritingSystems;

namespace MiniLcm;

/// <summary>
/// A language gets one audio writing system, whatever scripts, regions or variants it is written in.
/// Its ID only depends on the language, so devices that add it while offline end up with the same one.
/// </summary>
public static class AudioWritingSystems
{
    /// <summary>The audio writing system that could be added for each vernacular language without one, in project order.</summary>
    public static WritingSystem[] FindMissing(WritingSystems writingSystems)
    {
        var languagesWithAudio = writingSystems.Vernacular
            .Where(ws => ws.IsAudio)
            .Select(ws => LanguageCode(ws.WsId))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. writingSystems.Vernacular
            .Where(ws => !ws.IsAudio)
            .DistinctBy(ws => LanguageCode(ws.WsId), StringComparer.OrdinalIgnoreCase)
            .Where(ws => LanguageCode(ws.WsId) is { } language && !languagesWithAudio.Contains(language))
            .Select(ws => CreateFor(ws, writingSystems.Analysis))];
    }

    /// <summary>Adds the audio writing system, unless its language already has one.</summary>
    public static async Task<WritingSystem> TurnOnAudio(this IMiniLcmApi api, WritingSystemId audioWsId)
    {
        var writingSystems = await api.GetWritingSystems();
        var missing = FindMissing(writingSystems).FirstOrDefault(ws => ws.WsId == audioWsId);
        if (missing is not null) return await api.CreateWritingSystem(missing);

        var language = LanguageCode(audioWsId);
        return writingSystems.Vernacular.FirstOrDefault(ws => ws.IsAudio
                && string.Equals(LanguageCode(ws.WsId), language, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"'{audioWsId}' is not the audio writing system of a vernacular language", nameof(audioWsId));
    }

    private static WritingSystem CreateFor(WritingSystem written, WritingSystem[] analysis)
    {
        var parts = LanguageCode(written.WsId)!.Split('-', 2);
        var privateUse = parts.Length == 1 ? WellKnownSubtags.AudioPrivateUse : $"{parts[1]}-{WellKnownSubtags.AudioPrivateUse}";
        WritingSystemId wsId = $"{parts[0]}-{WellKnownSubtags.AudioScript}-x-{privateUse}";
        // FieldWorks has one definition for both lists, so an analysis one with this ID decides the details
        var source = analysis.FirstOrDefault(ws => ws.WsId == wsId) ?? written;
        return new WritingSystem
        {
            Id = Guid.NewGuid(),
            WsId = wsId,
            Type = WritingSystemType.Vernacular,
            // Both can be empty in FieldWorks, but are required. A code that stands in for a missing name must be this one's own
            Name = string.IsNullOrEmpty(source.Name) || source.Name == source.WsId.Code ? wsId.Code : source.Name,
            Abbreviation = string.IsNullOrEmpty(source.Abbreviation) ? source.WsId.Code : source.Abbreviation,
            Font = source.Font,
        };
    }

    /// <summary>
    /// The language subtag. An unlisted language is only identified by the private-use part after it: "qaa-Latn-x-abc" gives "qaa-abc".
    /// (IetfLanguageTag.TryGetSubtags knows this too, but needs the SLDR, which only FieldWorks projects initialize.)
    /// </summary>
    private static string? LanguageCode(WritingSystemId wsId)
    {
        if (!IetfLanguageTag.TryGetParts(wsId.Code, out var language, out _, out _, out var variants) || string.IsNullOrEmpty(language)) return null;
        if (!language.Equals(WellKnownSubtags.UnlistedLanguage, StringComparison.OrdinalIgnoreCase)) return language;
        var name = variants?.Split('-').SkipWhile(v => !v.Equals("x", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
        return name is null || name.Equals(WellKnownSubtags.AudioPrivateUse, StringComparison.OrdinalIgnoreCase) ? language : $"{language}-{name}";
    }
}
