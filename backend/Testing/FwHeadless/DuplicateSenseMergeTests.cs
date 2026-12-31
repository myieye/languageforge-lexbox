using System.Xml.Linq;
using FluentAssertions;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.LcmUtils;
using FwHeadless;
using FwHeadless.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SIL.Progress;

namespace Testing.FwHeadless;

[Collection(LiblcmCollection.Name)]
public class DuplicateSenseMergeTests : IDisposable
{
    private const string MovedSense = "11111111-1a2b-4c3d-8e4f-5a6b7c8d9e01";
    private const string OtherSense = "22222222-1a2b-4c3d-8e4f-5a6b7c8d9e02";
    private readonly DirectoryInfo _workDir = Directory.CreateTempSubdirectory("duplicate-sense-merge-test-");

    public void Dispose() => _workDir.Delete(recursive: true);

    /// <summary>
    /// When both sides move a sense to different entries, the merged files have it twice. FLEx Bridge then keeps a copy
    /// and writes a conflict note, inside the FwHeadless process. The texts of that note come from L10NSharp.
    /// </summary>
    [Fact]
    public void AProjectWithASenseInTwoEntries_CanBePutTogether()
    {
        new ServiceCollection().AddFwHeadless();
        var fwdataPath = CreateProjectWithTwoSenses();
        FlexBridgeMetadataCache.Reset();
        LfMergeBridge.LfMergeBridge.DisassembleFwdataFile(new NullProgress(), false, fwdataPath);
        var lexiconFiles = Directory.GetFiles(_workDir.FullName, "*.lexdb", SearchOption.AllDirectories);
        foreach (var file in lexiconFiles)
            File.WriteAllText(file, File.ReadAllText(file).Replace(OtherSense, MovedSense));

        FlexBridgeMetadataCache.Reset();
        LfMergeBridge.LfMergeBridge.ReassembleFwdataFile(new NullProgress(), false, fwdataPath);

        var senses = XDocument.Load(fwdataPath).Descendants("rt").Where(rt => (string?)rt.Attribute("class") == "LexSense");
        senses.Select(sense => (string?)sense.Attribute("guid")).Should().HaveCount(2)
            .And.Contain(MovedSense).And.OnlyHaveUniqueItems();
        Directory.GetFiles(_workDir.FullName, "*.ChorusNotes", SearchOption.AllDirectories).Select(File.ReadAllText)
            .Should().ContainSingle(notes => notes.Contains("IncompatibleMoveConflict"));
    }

    private string CreateProjectWithTwoSenses()
    {
        var project = new FwDataProject("blank", _workDir.FullName);
        new ProjectLoader(Options.Create(new FwDataBridgeConfig
        {
            ProjectsFolder = _workDir.FullName,
            TemplatesFolder = Path.GetFullPath("Templates"),
        })).NewProject(project, "en", "en").Dispose();
        File.WriteAllText(project.FilePath, File.ReadAllText(project.FilePath).Replace("</languageproject>",
            EntryWithSense("33333333-1a2b-4c3d-8e4f-5a6b7c8d9e03", MovedSense) +
            EntryWithSense("44444444-1a2b-4c3d-8e4f-5a6b7c8d9e04", OtherSense) +
            "</languageproject>"));
        return project.FilePath;
    }

    private static string EntryWithSense(string entry, string sense) => $"""
        <rt class="LexEntry" guid="{entry}">
        <DateCreated val="2026-1-1 00:00:00.000" />
        <DateModified val="2026-1-1 00:00:00.000" />
        <DoNotUseForParsing val="False" />
        <HomographNumber val="0" />
        <Senses>
        <objsur guid="{sense}" t="o" />
        </Senses>
        </rt>
        <rt class="LexSense" guid="{sense}" ownerguid="{entry}">
        </rt>

        """;
}
