using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.Json;
using SIL.WritingSystems;

namespace FwLiteShared.Projects;

/// <param name="MatchedName">Another name of the language, if that's what was searched for</param>
/// <param name="MoreCountries">How many other countries the language is spoken in</param>
public record LanguageSuggestion(string Code, string Name, string? MatchedName, string? Country, int MoreCountries);

/// <summary>
/// Finds languages by name or code without a network, in the language tag list that ships in SIL.WritingSystems.
/// Not with its own LanguageLookup: that needs the Sldr, which FwData initializes itself, and which locks with Mono.Unix, which our Android app leaves out.
/// </summary>
public class LanguageCatalog
{
    public const int MinQueryLength = 2;
    public const int MaxResults = 30;

    private sealed record Language(string Code, string Name, string[] OtherNames, string[] OtherCodes, string? Country, int MoreCountries)
    {
        public string SearchName { get; } = Normalize(Name);
        public string[] SearchOtherNames { get; } = [.. OtherNames.Select(Normalize)];
    }

    private sealed record LanguageTag(string Tag, string? Name, string[]? Names, string? Localname, string[]? Localnames, string[]? Latnnames, string[]? Iana,
        string? Iso639_3, string[]? Iso639_3extra, string? Macrolang, string? Regionname, string[]? Regions);

    private readonly Lazy<Language[]> _languages = new(Load);

    /// <summary>Loading takes a moment, so it's worth doing before the first search</summary>
    public void Preload() => _ = _languages.Value;

    public LanguageSuggestion[] Search(string query)
    {
        var search = Normalize(query);
        // One character is a whole word in some scripts
        if (search.Length < MinQueryLength && (search.Length == 0 || char.IsAscii(search[0]))) return [];
        return
        [
            .. _languages.Value
                .Select(language => (language, match: Match(language, search)))
                .Where(m => m.match.Rank < NoMatch)
                .OrderBy(m => m.match.Rank)
                // The big languages have two letters
                .ThenBy(m => m.language.Code.Length)
                .ThenBy(m => m.language.Name.Length)
                .ThenBy(m => m.language.Name, StringComparer.Ordinal)
                .Take(MaxResults)
                .Select(m => new LanguageSuggestion(m.language.Code, m.language.Name, m.match.OtherName, m.language.Country, m.language.MoreCountries))
        ];
    }

    private const int NoMatch = int.MaxValue;

    private static (int Rank, string? OtherName) Match(Language language, string search)
    {
        if (language.Code == search || language.OtherCodes.Contains(search)) return (0, null);
        var best = Rank(language.SearchName, search);
        string? otherName = null;
        for (var i = 0; i < language.SearchOtherNames.Length; i++)
        {
            var rank = Rank(language.SearchOtherNames[i], search);
            if (rank == NoMatch) continue;
            rank++; // the main name comes first
            if (rank >= best) continue;
            best = rank;
            otherName = language.OtherNames[i];
        }
        return (best, otherName);
    }

    private static int Rank(string name, string search)
    {
        var index = name.IndexOf(search, StringComparison.Ordinal);
        if (index < 0) return NoMatch;
        if (index == 0) return name.Length == search.Length ? 1 : 3;
        return char.IsLetterOrDigit(name[index - 1]) ? 7 : 5;
    }

    private static string Normalize(string text)
    {
        var normalized = new StringBuilder(text.Length);
        foreach (var c in text.Trim().Normalize(NormalizationForm.FormD))
        {
            // Only accents: in other scripts these marks are vowels
            if (c is >= '\u0300' and <= '\u036F') continue;
            // e.g. people type kiche for K’iche’, and sena malawi for "Sena, Malawi"
            if (c is '\'' or '`' or '‘' or '’' or '\u02BB' or '\u02BC' or 'ꞌ' or ',') continue;
            normalized.Append(char.ToLowerInvariant(c));
        }
        return normalized.ToString();
    }

    private static Language[] Load()
    {
        var resources = new ResourceManager("SIL.WritingSystems.LanguageRegistryResources", typeof(IetfLanguageTag).Assembly);
        var json = resources.GetString("langTags", CultureInfo.InvariantCulture)
            ?? throw new InvalidOperationException("SIL.WritingSystems has no language tags");
        var tags = JsonSerializer.Deserialize<LanguageTag[]>(json, JsonSerializerOptions.Web) ?? [];
        return
        [
            .. tags
                .Where(tag => tag.Name is not null && !tag.Tag.StartsWith('_'))
                // The scripts and regions of a language share its code. The entry of the code itself has the best names. Chinese has none, only one per country.
                .GroupBy(tag => tag.Tag.Split('-')[0])
                .Select(group => ToLanguage(group.Key, group.OrderBy(tag => tag.Tag.Length).ThenByDescending(tag => tag.Names?.Length).ToArray()))
                .OfType<Language>()
        ];
    }

    private static Language? ToLanguage(string code, LanguageTag[] tags)
    {
        if (code is "mul" or "und" or "zxx" or "mis" || IsPrivateUse(code)) return null;
        var main = tags[0];
        // FieldWorks uses the code of the macrolanguage, e.g. sw and not swh
        if (main.Tag != code && main.Macrolang is not null) return null;
        var name = WithoutKind(main.Name!);
        // The other entries have names and codes that the main one lacks
        var names = tags.SelectMany(IEnumerable<string?> (tag) => [tag.Localname, .. tag.Localnames ?? [], .. tag.Names ?? [], .. tag.Latnnames ?? [], .. tag.Iana ?? []]);
        return new Language(code,
            name,
            [.. names.OfType<string>().Select(WithoutKind).Where(n => n != name).Distinct()],
            [.. tags.SelectMany(IEnumerable<string?> (tag) => [tag.Iso639_3, .. tag.Iso639_3extra ?? []]).OfType<string>().Distinct()],
            string.IsNullOrEmpty(main.Regionname) ? null : main.Regionname,
            main.Regions?.Length ?? 0);
    }

    // The unlisted language codes
    private static bool IsPrivateUse(string code) =>
        code.Length == 3 && string.CompareOrdinal(code, "qaa") >= 0 && string.CompareOrdinal(code, "qtz") <= 0;

    private static string WithoutKind(string name) =>
        name.Replace(" (macrolanguage)", "").Replace(" (individual language)", "");
}
