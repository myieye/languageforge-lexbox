using System.Xml.Linq;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;

namespace FwDataMiniLcmBridge.Tests;

/// <summary>
/// When liblcm can't load part of an object, it reports that and goes on with the object half empty, and the rest would be deleted from the file at the next save.
/// </summary>
public class UnreadableObjectTests : IAsyncLifetime
{
    private readonly ServiceProvider _services;
    private readonly FwDataProject _project;
    private readonly Entry _entry = new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" }, Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" } }] };

    public UnreadableObjectTests()
    {
        _services = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false).BuildServiceProvider();
        var projectsFolder = _services.GetRequiredService<IOptions<FwDataBridgeConfig>>().Value.ProjectsFolder;
        Directory.CreateDirectory(projectsFolder);
        _project = new FwDataProject($"unreadable-object_{Guid.NewGuid()}", projectsFolder);
        _services.GetRequiredService<IProjectLoader>().NewProject(_project, "en", "en").Dispose();
    }

    private FwDataFactory Factory => _services.GetRequiredService<FwDataFactory>();
    private FwDataMiniLcmApi Api => Factory.GetFwDataMiniLcmApi(_project, false);

    public async Task InitializeAsync()
    {
        await Api.CreateEntry(_entry);
        await SaveAndClose();
    }

    public async Task DisposeAsync()
    {
        await Factory.CloseProjectAsync(_project);
        await _services.DisposeAsync();
        Directory.Delete(_project.ProjectFolder, true);
    }

    private async Task SaveAndClose()
    {
        Api.Save();
        await Factory.CloseProjectAsync(_project);
    }

    /// <summary>As if somebody deleted the field while another person wrote in it, and nothing repaired the merged file</summary>
    private void AddTextOfUndefinedField(Guid id)
    {
        var file = XDocument.Load(_project.FilePath);
        file.Descendants("rt").Single(e => e.Attribute("guid")!.Value == id.ToString()).AddFirst(XElement.Parse(
            """<Custom name="Deleted field"><AUni ws="en">text</AUni></Custom>"""));
        file.Save(_project.FilePath);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task ATextOfAnUndefinedField_IsNeverDroppedInSilence(bool ofTheSense)
    {
        var id = ofTheSense ? _entry.Senses[0].Id : _entry.Id;
        AddTextOfUndefinedField(id);
        var before = await File.ReadAllTextAsync(_project.FilePath);

        // Also when it's asked again: by then liblcm has the half empty object
        for (var i = 0; i < 2; i++)
        {
            var read = async () => { await Api.GetEntry(_entry.Id); };
            var error = (await read.Should().ThrowAsync<UnreadableFwDataException>()).Which;
            error.Message.Should().Contain("Deleted field").And.Contain(id.ToString()).And.NotContain("text</AUni>");
        }
        var edit = () => Api.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LiteralMeaning["en"], new RichString("new", "en")));
        await edit.Should().ThrowAsync<UnreadableFwDataException>();
        var save = () => Api.Save();
        save.Should().Throw<UnreadableFwDataException>();
        await Factory.CloseProjectAsync(_project);

        (await File.ReadAllTextAsync(_project.FilePath)).Should().Be(before);
    }

    [Fact]
    public async Task ReadWholeLexicon_FindsATextOfAnUndefinedField()
    {
        Api.ReadWholeLexicon();
        await Factory.CloseProjectAsync(_project);
        AddTextOfUndefinedField(_entry.Senses[0].Id);

        var read = () => Api.ReadWholeLexicon();

        read.Should().Throw<UnreadableFwDataException>();
    }
}
