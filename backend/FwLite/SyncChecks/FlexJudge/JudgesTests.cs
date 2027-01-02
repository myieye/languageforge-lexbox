using System.Xml.Linq;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.FlexJudge;

/// <summary>Damages a .fwdata file in ways that liblcm wouldn't let our code do today, to show that the judges can complain at all.</summary>
public class JudgesTests
{
    public static TheoryData<string, string> Faults => new()
    {
        { "reference to a deleted object", "repair tool: RemovingLinkToNonexistingObject" },
        { "owner that doesn't list the object", "repair tool: RemovingDisownedObject" },
        { "object owned twice", "repair tool: ObjectWithGuidAlreadyOwned" },
        { "missing basic property", "FLEx Bridge: invalid .lexdb file" },
        { "unknown property", "FLEx Bridge: invalid .lexdb file" },
        { "object of an entry without an owner", "FLEx Bridge: round trip, Damaged LexSense.(deleted)" },
        { "sense without an owner", "liblcm crashed: NullReferenceException" },
        { "grammatical info without an owner", "liblcm: MoStemMsa without an owner" },
        { "stem with the morph type of an affix", "liblcm: MoStemAllomorph.MorphType refers to something FLEx doesn't offer" },
        { "homograph number of an only entry", "liblcm: wrong homograph number" },
        { "headword that FwLite doesn't have", "liblcm: another headword than in FwLite" },
    };

    [Theory, MemberData(nameof(Faults))]
    public async Task Judges_ReportFault(string fault, string rule)
    {
        await using var workspace = new Workspace();
        var (fwLite, flex) = await SyncedProject.Untidy.CopyTo(workspace);
        var before = await FlexJudges.Judge(workspace, flex, fwLite);

        var plain = flex.ReadFiles().PlainEntries()[0];
        var project = XElement.Load(flex.Project.FilePath);
        var objects = project.Elements("rt").ToDictionary(o => o.Attribute("guid")!.Value);
        var entry = objects[plain.Id];
        var form = objects[Reference(entry, "LexemeForm")];
        var sense = objects[Reference(entry, "Senses")];
        switch (fault)
        {
            case "reference to a deleted object": sense.Add(new XElement("Status", new XElement("objsur", new XAttribute("guid", Guid.NewGuid()), new XAttribute("t", "r")))); break;
            case "owner that doesn't list the object": entry.Element("Senses")!.Remove(); break;
            case "object owned twice": entry.Add(new XElement("AlternateForms", new XElement("objsur", new XAttribute("guid", form.Attribute("guid")!.Value), new XAttribute("t", "o")))); break;
            case "missing basic property": entry.Element("HomographNumber")!.Remove(); break;
            case "unknown property": entry.Add(new XElement("Invented")); break;
            case "object of an entry without an owner" or "sense without an owner": entry.Element("Senses")!.Remove(); sense.Attribute("ownerguid")!.Remove(); break;
            case "grammatical info without an owner":
                entry.Element("MorphoSyntaxAnalyses")!.Remove();
                objects[Reference(sense, "MorphoSyntaxAnalysis")].Attribute("ownerguid")!.Remove();
                break;
            case "stem with the morph type of an affix": form.Element("MorphType")!.Element("objsur")!.SetAttributeValue("guid", SIL.LCModel.MoMorphTypeTags.kguidMorphPrefix); break;
            case "homograph number of an only entry": entry.Element("HomographNumber")!.SetAttributeValue("val", 7); break;
            case "headword that FwLite doesn't have": form.Element("Form")!.Elements().First().Value = "another"; break;
            default: throw new ArgumentOutOfRangeException(nameof(fault));
        }
        project.Save(flex.Project.FilePath);

        Complaint.New(before, await FlexJudges.Judge(workspace, flex, fwLite)).Select(c => c.Rule).Should().Contain(rule);

        static string Reference(XElement obj, string property) => obj.Element(property)!.Element("objsur")!.Attribute("guid")!.Value;
    }
}
