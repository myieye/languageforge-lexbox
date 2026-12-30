using System.Text.RegularExpressions;

namespace FwDataMiniLcmBridge;

/// <summary>
/// liblcm couldn't load all of an object in the project file, for example because it has a text of a custom field that isn't defined.
/// What is missing must not be taken for something that was deleted in FieldWorks.
/// </summary>
public partial class UnreadableFwDataException(Exception error) : Exception(
    $"The FieldWorks project has a record that can't be read completely, so nothing was synced or saved. {Record(error.Message)}{(error.InnerException ?? error).Message}", error)
{
    /// <summary>liblcm's message has the whole record in it, and that doesn't belong in a message</summary>
    private static string Record(string message)
    {
        if (RecordStart().Match(message) is not { Success: true } record) return "";
        string? Attribute(string name) => Regex.Match(record.Value, $"\\b{name}=\"([^\"]*)\"") is { Success: true } match ? match.Groups[1].Value : null;
        return $"{Attribute("class")} {Attribute("guid")}: ";
    }

    [GeneratedRegex("<rt [^>]*>")]
    private static partial Regex RecordStart();
}
