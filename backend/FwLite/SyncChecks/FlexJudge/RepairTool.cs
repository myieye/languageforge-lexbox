using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using SIL.LCModel.FixData;

namespace SyncChecks.FlexJudge;

/// <summary>
/// The tool that repairs .fwdata files. FLEx Bridge runs it after every merge, so what it finds, it changes in the users' project without asking.
/// </summary>
public static class RepairTool
{
    // The tool only gives finished sentences, with ids and even texts in them. Its message templates tell which rule each one is about.
    private static readonly Lazy<(string Rule, Regex Message)[]> Rules = new(() =>
    [
        .. new ResourceManager("SIL.LCModel.FixData.Strings", typeof(FwDataFixer).Assembly)
            .GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: true)!.Cast<DictionaryEntry>()
            .Select(message => (((string)message.Key)["ks".Length..], new Regex($"^{Regex.Replace(Regex.Escape((string)message.Value!), @"\\\{\d}", "(.*)")}$", RegexOptions.Singleline))),
    ]);

    // It keeps the links it removes in a static list
    private static readonly Lock Lock = new();

    /// <param name="copy">A copy, because the tool repairs what it finds</param>
    public static IReadOnlyList<Complaint> Judge(FwDataProject copy)
    {
        var complaints = new List<Complaint>();
        var countFixed = 0;
        lock (Lock) new FwDataFixer(copy.FilePath, new LcmThreadedProgress(), Report, () => countFixed).FixErrorsAndSave();
        return complaints;

        void Report(string message, bool isFixed)
        {
            if (isFixed) countFixed++;
            // Comes with an UnusedRtElement for the same object, which also says which one
            if (message == "Removing unused MorphoSyntaxAnalysis") return;
            var rule = Rules.Value.FirstOrDefault(r => r.Message.IsMatch(message)).Rule ?? "(unknown message)";
            // The number it would get depends on all homographs of the entry, and changes when one is added
            complaints.Add(new($"repair tool: {rule}", rule == "AdjustedHomograph" ? message[..message.IndexOf(" from ")] : message));
        }
    }
}
