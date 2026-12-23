using System.Xml.Linq;
using FwDataMiniLcmBridge;
using SyncChecks.RawFwData;

namespace SyncChecks.Simulator;

/// <summary>What anyone who clones the project now would get.</summary>
/// <param name="ConflictNotes">What FLEx shows its users about the conflicts of all merges so far</param>
public record NewClone(RawProject Files, IReadOnlyList<ConflictNote> ConflictNotes)
{
    public static NewClone Read(FwDataProject project)
    {
        var notes = Directory.EnumerateFiles(project.ProjectFolder, "*.ChorusNotes", SearchOption.AllDirectories)
            .SelectMany(file => XDocument.Load(file).Descendants("annotation"))
            .SelectMany(annotation => annotation.Elements("message").Select(message => ConflictNote.Read(annotation, message)));
        return new NewClone(RawProject.Load(project), [.. notes]);
    }

    /// <summary>Who the notes about an entry or something in it say kept their version.</summary>
    public string[] WinnersInNotes(int entry)
    {
        string[] ids = [SimulatedProject.EntryId(entry).ToString(), .. Enumerable.Range(0, 3).Select(sense => SimulatedProject.SenseId(entry, sense).ToString())];
        return [.. ConflictNotes.Where(note => ids.Contains(note.ObjectId)).Select(note => note.Winner)];
    }
}

public record ConflictNote(string ObjectId, string Winner)
{
    public static ConflictNote Read(XElement annotation, XElement message)
    {
        var link = System.Web.HttpUtility.ParseQueryString(new Uri(annotation.Attribute("ref")!.Value).Query);
        var conflict = XElement.Parse(message.Nodes().OfType<XCData>().Single().Value);
        return new ConflictNote(link["guid"]!, conflict.Attribute("whoWon")!.Value);
    }
}
