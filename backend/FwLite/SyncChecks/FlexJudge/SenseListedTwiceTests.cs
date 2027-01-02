using System.Xml.Linq;
using SyncChecks.Checks;
using SyncChecks.Projects;

namespace SyncChecks.FlexJudge;

/// <summary>
/// A .fwdata file can list a sense twice, and liblcm opens it and keeps that. FLEx Bridge writes only one of them when it splits the file,
/// so Send/Receive doesn't bring it to others. Where nobody has sent or received yet, a sync and FW Lite have to get along with it.
/// </summary>
public class SenseListedTwiceTests
{
    [Theory]
    [InlineData("twice in its entry, one after the other")]
    [InlineData("twice in its entry")]
    [InlineData("also in another entry")]
    [InlineData("also in another sense")]
    public async Task SyncsAsOne(string listed)
    {
        await using var workspace = new Workspace();
        var (fwLite, flex) = await SyncedProject.Untidy.CopyTo(workspace);
        var project = XElement.Load(flex.Project.FilePath);
        var entries = project.Elements("rt").Where(o => o.Attribute("class")!.Value == "LexEntry" && o.Element("Senses") is not null).ToArray();
        var senses = entries.Select(e => e.Element("Senses")!).First(s => s.Elements().Count() > 1);
        var (first, last) = (senses.Elements().First(), senses.Elements().Last());
        switch (listed)
        {
            case "twice in its entry, one after the other": last.AddAfterSelf(new XElement(last)); break;
            case "twice in its entry": last.AddAfterSelf(new XElement(first)); break;
            case "also in another entry": entries.First(e => e != senses.Parent).Element("Senses")!.Add(new XElement(first)); break;
            case "also in another sense":
                project.Elements("rt").Single(o => o.Attribute("guid")!.Value == last.Attribute("guid")!.Value).Add(new XElement("Senses", new XElement(first)));
                break;
            default: throw new ArgumentOutOfRangeException(nameof(listed));
        }
        project.Save(flex.Project.FilePath);

        var sync = await SyncStep.Run(fwLite, flex);

        sync.Findings.Should().BeEmpty();
        sync.StoredChanges.Should().BeEmpty();
        sync.ChangedFlex.Should().BeFalse();
        SnapshotComparison.Compare(FindingKind.SidesDiffer, sync.FlexRead, sync.FwLiteRead).Should().BeEmpty();

        FlexBridge.Judge(flex.Project);
        XElement.Load(flex.Project.FilePath).Descendants("objsur").Where(o => o.Attribute("t")!.Value == "o").CountBy(o => o.Attribute("guid")!.Value).Where(o => o.Value > 1).Should().BeEmpty();
    }
}
