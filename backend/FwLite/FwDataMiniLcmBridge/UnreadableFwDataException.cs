using System.Collections.Frozen;
using System.Text.RegularExpressions;
using SIL.LCModel;

namespace FwDataMiniLcmBridge;

/// <summary>
/// liblcm couldn't load all of an object in the project file, for example because it has a text of a custom field that isn't defined.
/// What is missing must not be taken for something that was deleted in FieldWorks.
/// It has no inner exception, because liblcm's has the whole record in its message, and error reports include that.
/// </summary>
public partial class UnreadableFwDataException(Exception error) : Exception(
    $"The FieldWorks project has a record that can't be read completely, so FieldWorks Lite can't use it until that is repaired. {Record(error.Message)}{Reason(error.InnerException ?? error)}\n" +
    HowToRepair(error.InnerException))
{
    /// <summary>
    /// FW Lite doesn't read these, and they don't refer to anything it can change, so liblcm never writes them because of FW Lite.
    /// Wordforms, their analyses and segments aren't here, because deleting a sense can change them.
    /// </summary>
    private static readonly FrozenSet<string> ClassesOutsideLexicon =
    [
        "Text", "StText", "StTxtPara", "StFootnote", "StStyle",
        "RnResearchNbk", "RnGenericRec",
        "CmPerson", "CmLocation", "CmAnthroItem",
        "ChkRef", "ChkTerm",
        "Scripture", "ScrBook", "ScrSection", "ScrTxtPara", "ScrFootnote", "ScrDraft", "ScrBookRef", "ScrBookAnnotations", "ScrImportSet",
    ];

    // FieldWorks loads all records when it opens a project, and exits after this error. Its repair tool only lists projects that aren't open, and only knows this one of the errors.
    private static string HowToRepair(Exception? reason) => reason is LcmInvalidFieldException
        ? "The custom field was deleted while it still had this text, and FieldWorks closes when it opens this project. Open another project in FieldWorks, choose Tools > Utilities, and run the tool that finds and fixes errors in a FieldWorks data file on this project. That removes the text, so ask for help first if it has to be kept."
        : "This record has to be repaired in the project file. Please ask for help with that.";

    public static bool IsOutsideLexicon(Exception error) => Attribute(error.Message, "class") is { } name && ClassesOutsideLexicon.Contains(name);

    private static string Record(string message) =>
        Attribute(message, "class") is { } name ? $"{name} {Attribute(message, "guid")}: " : "";

    /// <summary>One of liblcm's reasons ends with the text itself</summary>
    private static string Reason(Exception reason) => reason.Message.Split(" Run text:")[0];

    private static string? Attribute(string message, string name) =>
        Regex.Match(RecordStart().Match(message).Value, $"\\b{name}=\"([^\"]*)\"") is { Success: true } match ? match.Groups[1].Value : null;

    [GeneratedRegex("<rt [^>]*>")]
    private static partial Regex RecordStart();
}
