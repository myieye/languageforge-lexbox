using System.Text.RegularExpressions;
using MiniLcm.Models;

namespace MiniLcm.Filtering;

/// <summary>
/// Filters on text custom fields, for example <c>Senses.CustomFields[id of the field]=</c>.
/// Only a field whose texts are here can be asked about: an empty text of any other could be full in FieldWorks.
/// </summary>
public static partial class CustomFieldFilter
{
    public const string EntryPath = nameof(Entry.CustomFields);
    public const string SensePath = $"{nameof(Entry.Senses)}.{nameof(Sense.CustomFields)}";
    public const string ExamplePath = $"{nameof(Entry.Senses)}.{nameof(Sense.ExampleSentences)}.{nameof(ExampleSentence.CustomFields)}";

    // At the start of a clause, so not in a value: there, the characters that start a clause are escaped
    [GeneratedRegex("""(?<=(?:^|(?<!(?<!\\)(?:\\\\)*\\)[,|(])\s*)(?<path>(?:Senses\.(?:ExampleSentences\.)?)?CustomFields)\s*\[(?<id>[^\]]*)\]""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Fields();

    public static bool IsUsedIn(string filter) => Fields().IsMatch(filter);

    public static bool IsPath(string name) => ClassOf(name) is not null;

    /// <summary>
    /// Replaces the id of each custom field by what the backend looks its texts up with.
    /// </summary>
    /// <returns>Null when the texts of one of them aren't known, because then no entry is known to match.</returns>
    public static string? Resolve(string filter, IEnumerable<CustomFieldDefinition> definitions, Func<CustomFieldDefinition, string> key)
    {
        var known = definitions.Where(d => d.IsText && d.ValuesAreSynced).ToDictionary(d => d.Id);
        var allKnown = true;
        var resolved = Fields().Replace(filter, match =>
        {
            var path = match.Groups["path"].Value;
            if (Guid.TryParse(match.Groups["id"].Value, out var id) && known.TryGetValue(id, out var field) && field.Class == ClassOf(path))
                return $"{path}[{key(field)}]";
            allKnown = false;
            return match.Value;
        });
        return allKnown ? resolved : null;
    }

    private static string? ClassOf(string path) =>
        path.Equals(EntryPath, StringComparison.OrdinalIgnoreCase) ? CustomFieldClass.Entry
        : path.Equals(SensePath, StringComparison.OrdinalIgnoreCase) ? CustomFieldClass.Sense
        : path.Equals(ExamplePath, StringComparison.OrdinalIgnoreCase) ? CustomFieldClass.ExampleSentence
        : null;
}
