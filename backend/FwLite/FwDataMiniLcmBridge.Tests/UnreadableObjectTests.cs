using System.Xml.Linq;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwDataMiniLcmBridge.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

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
    private void AddTextOfUndefinedField(Guid id) =>
        ChangeRecord(id, record => record.AddFirst(XElement.Parse("""<Custom name="Deleted field"><AUni ws="en">text</AUni></Custom>""")));

    private void ChangeRecord(Guid id, Action<XElement> change)
    {
        var file = XDocument.Load(_project.FilePath);
        change(file.Descendants("rt").Single(e => e.Attribute("guid")!.Value == id.ToString()));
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

    [Theory]
    [InlineData("""<Comment><AStr ws="en"><Run ws="not a tag">text</Run></AStr></Comment>""")]
    [InlineData("""<Comment><AStr ws="en"><Run>text</Run></AStr></Comment>""")]
    [InlineData("""<Comment><AStr ws="en"><Run ws="en" newProperty="1">text</Run></AStr></Comment>""")]
    [InlineData("""<Comment><AStr ws="en"><Run ws="en" bold="yes">text</Run></AStr></Comment>""")]
    [InlineData("""<DoNotPublishIn><objsur guid="no guid" t="r" /></DoNotPublishIn>""")]
    [InlineData("""<HomographNumber val="first" />""")]
    public async Task ReadWholeLexicon_FindsWhatLiblcmCannotRead(string property)
    {
        ChangeRecord(_entry.Id, record =>
        {
            var element = XElement.Parse(property);
            record.Element(element.Name)?.Remove();
            record.Add(element);
        });

        var read = () => Api.ReadWholeLexicon();

        var error = read.Should().Throw<UnreadableFwDataException>().WithMessage($"*LexEntry {_entry.Id}*has to be repaired*").Which;
        // Error reports include all of it
        error.ToString().Should().NotContain("<rt").And.NotContain("Run text").And.NotContain("text</Run>");
        await Factory.CloseProjectAsync(_project);
    }

    /// <summary>FieldWorks allows custom fields in the notebook too, and FW Lite reads none of it</summary>
    [Fact]
    public async Task UnreadableRecordsOutsideTheLexicon_StopNothingAndStayAsTheyAre()
    {
        Guid[] records = [];
        var services = Api.Cache.ServiceLocator;
        NonUndoableUnitOfWorkHelper.Do(Api.Cache.ActionHandlerAccessor, () =>
        {
            var record = services.GetInstance<IRnGenericRecFactory>().Create();
            Api.Cache.LangProject.ResearchNotebookOA.RecordsOC.Add(record);
            var person = services.GetInstance<ICmPersonFactory>().Create();
            Api.Cache.LangProject.PeopleOA.PossibilitiesOS.Add(person);
            var text = services.GetInstance<ITextFactory>().Create();
            text.ContentsOA = services.GetInstance<IStTextFactory>().Create();
            var paragraph = services.GetInstance<IStTxtParaFactory>().Create();
            text.ContentsOA.ParagraphsOS.Add(paragraph);
            records = [record.Guid, person.Guid, paragraph.Guid];
        });
        await SaveAndClose();
        foreach (var id in records) AddTextOfUndefinedField(id);

        Api.ReadWholeLexicon();
        // loads them all, even when asked for again
        for (var i = 0; i < 2; i++) _ = Api.Cache.ServiceLocator.GetInstance<ICmObjectRepository>().AllInstances().Count();
        await Api.DeleteEntry(_entry.Id);
        await SaveAndClose();

        var file = XDocument.Load(_project.FilePath);
        file.Descendants("rt").Should().NotContain(e => e.Attribute("guid")!.Value == _entry.Id.ToString());
        file.Descendants("Custom").Select(e => (Guid)e.Parent!.Attribute("guid")!).Should().BeEquivalentTo(records);
    }

    [Fact]
    public async Task AProjectThatWasRepaired_CanBeReadAgain()
    {
        AddTextOfUndefinedField(_entry.Id);
        var api = Factory.GetFwDataMiniLcmApi(_project, true);
        var read = () => api.ReadWholeLexicon();
        read.Should().Throw<UnreadableFwDataException>().WithMessage("*Open another project in FieldWorks*").Which.Message.Should().NotContain("sync");
        // Closing a project saves it, and that must not hide the first error
        var close = () => api.Dispose();
        close.Should().NotThrow();
        await Factory.CloseProjectAsync(_project);

        // What FieldWorks writes when the field is there again
        var file = XDocument.Load(_project.FilePath);
        file.Root!.Element("AdditionalFields")?.Remove();
        file.Root.AddFirst(XElement.Parse("""<AdditionalFields><CustomField name="Deleted field" class="LexEntry" type="MultiUnicode" wsSelector="-3" /></AdditionalFields>"""));
        file.Save(_project.FilePath);

        Api.ReadWholeLexicon();
        await Api.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LiteralMeaning["en"], new RichString("new", "en")));
        await SaveAndClose();

        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain("Deleted field").And.Contain(">text</AUni>");
    }

    /// <summary>For example not enough memory. The error belongs to the loaded project, so it must be gone with it, without a restart.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task AFailureThatPasses_DoesNotOutliveTheLoadedProject(bool asTheAppCloses)
    {
        // Its own, because the app only closes a project that nobody else has open, and this class never disposes its apis
        await using var app = new ServiceCollection().AddTestFwDataBridge(mockProjectLoader: false).BuildServiceProvider();
        var factory = app.GetRequiredService<FwDataFactory>();
        var api = factory.GetFwDataMiniLcmApi(_project, true);
        var lcmUi = api.Cache.ServiceLocator.GetInstance<ILcmUI>();
        var fail = () => lcmUi.ReportException(new Exception($"""<rt class="LexEntry" guid="{_entry.Id}">""", new OutOfMemoryException()), true);
        fail.Should().Throw<UnreadableFwDataException>();
        var read = () => api.ReadWholeLexicon();
        read.Should().Throw<UnreadableFwDataException>();
        api.Dispose();

        if (asTheAppCloses) (await factory.CloseProjectIfUnusedAsync(_project, TimeSpan.Zero)).Should().BeTrue();
        else await factory.CloseProjectAsync(_project);

        var reopened = factory.GetFwDataMiniLcmApi(_project, true);
        reopened.ReadWholeLexicon();
        await reopened.UpdateEntry(_entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LiteralMeaning["en"], new RichString("new", "en")));
        reopened.Save();
        await factory.CloseProjectAsync(_project);
        (await File.ReadAllTextAsync(_project.FilePath)).Should().Contain(">new</");
    }
}
