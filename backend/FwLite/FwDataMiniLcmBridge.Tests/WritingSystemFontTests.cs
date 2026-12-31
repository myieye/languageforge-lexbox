using System.Xml;
using System.Xml.Linq;
using FwDataMiniLcmBridge.Api.UpdateProxy;
using FwDataMiniLcmBridge.LcmUtils;
using MiniLcm.Models;
using SIL.LCModel.Core.WritingSystems;
using SIL.WritingSystems;

namespace FwDataMiniLcmBridge.Tests;

public class WritingSystemFontTests
{
    // Writing the file needs the SLDR
    public WritingSystemFontTests() => ProjectLoader.Init();

    private static (string Name, string? Types)[] FontsInFile(CoreWritingSystemDefinition ws)
    {
        var file = new XDocument();
        using (var writer = file.CreateWriter()) new LdmlDataMapper(new WritingSystemFactory()).Write(writer, ws, null);
        return [.. file.Descendants().Where(e => e.Name.LocalName == "font").Select(e => (e.Attribute("name")!.Value, e.Attribute("types")?.Value))];
    }

    private static void SetFont(CoreWritingSystemDefinition ws, string font) =>
        new UpdateWritingSystemProxy(ws) { Id = Guid.Empty, Type = WritingSystemType.Vernacular }.Font = font;

    [Fact]
    public void AnotherFont_IsTheOnlyOneInTheFile()
    {
        var ws = new CoreWritingSystemDefinition("qaa-x-font") { DefaultFont = new FontDefinition("Charis SIL") { Roles = FontRoles.Default } };

        SetFont(ws, "Andika");

        ws.DefaultFontName.Should().Be("Andika");
        FontsInFile(ws).Should().Equal(("Andika", "default"));
    }

    [Fact]
    public void AFontThatIsSuggestedForTheLanguage_StaysWithoutTheMark()
    {
        var suggested = new FontDefinition("Charis SIL") { Roles = FontRoles.Default };
        suggested.Urls.Add("https://example.org/charis");
        var ws = new CoreWritingSystemDefinition("qaa-x-font") { DefaultFont = suggested };

        SetFont(ws, "Andika");
        FontsInFile(ws).Should().BeEquivalentTo([("Charis SIL", (string?)null), ("Andika", "default")]);

        SetFont(ws, "Charis SIL");
        FontsInFile(ws).Should().Equal(("Charis SIL", "default"));
        ws.DefaultFont.Urls.Should().ContainSingle();
    }

    [Fact]
    public void AFontWithAnotherRoleToo_KeepsThat()
    {
        var ws = new CoreWritingSystemDefinition("qaa-x-font") { DefaultFont = new FontDefinition("Charis SIL") { Roles = FontRoles.Default | FontRoles.Emphasis } };

        SetFont(ws, "Andika");

        FontsInFile(ws).Should().BeEquivalentTo([("Charis SIL", "emphasis"), ("Andika", "default")]);
    }

    [Fact]
    public void WithoutAFont_NothingIsInTheFile()
    {
        var ws = new CoreWritingSystemDefinition("qaa-x-font") { DefaultFont = new FontDefinition("Charis SIL") { Roles = FontRoles.Default } };

        SetFont(ws, "");

        ws.DefaultFontName.Should().BeEmpty();
        FontsInFile(ws).Should().BeEmpty();
    }
}
