using System.Xml.Linq;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Lexicon;

namespace FwLiteProjectSync.Tests;

public class FontSyncTests : IAsyncLifetime
{
    // liblcm keeps the settings of a code for the next project on this machine, so each test has its own
    private readonly string _code = "qaa-x-" + Guid.NewGuid().ToString("N")[..8];
    private readonly SyncFixture _fixture = SyncFixture.Create("ws-font-" + Guid.NewGuid().ToString("N")[..8], mockFwProjectLoader: false);

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.FwDataApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = _code, Name = "Private", Abbreviation = "De", Font = "",
        });
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
        await ReopenFieldWorks();
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private string ProjectFolder => Path.GetDirectoryName(_fixture.FwDataApi.Project.FilePath)!;
    private string WritingSystemFile => Path.Combine(ProjectFolder, "WritingSystemStore", _code + ".ldml");

    private async Task<(int, int)> Sync()
    {
        var snapshots = _fixture.Services.GetRequiredService<ProjectSnapshotService>();
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, (await snapshots.GetProjectSnapshot(_fixture.FwDataApi.Project))!);
        await _fixture.RegenerateAndGetSnapshot();
        await ReopenFieldWorks();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    /// <summary>FwHeadless forgets the personal settings before it opens a project</summary>
    private void ForgetPersonalSettings() => File.Delete(LexiconSettingsFileHelper.GetUserLexiconSettingsPath(ProjectFolder));

    private async Task ReopenFieldWorks(Action? whileClosed = null)
    {
        var project = _fixture.FwDataApi.Project;
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        _fixture.FwDataApi.Save();
        await factory.CloseProjectAsync(project);
        whileClosed?.Invoke();
        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(project, false);
    }

    /// <summary>What Send/Receive brings from a FieldWorks user on another machine</summary>
    private Task ReceiveFonts(params string[] fonts) => ReopenFieldWorks(() =>
    {
        ForgetPersonalSettings();
        XNamespace sil = "urn://www.sil.org/ldml/0.1";
        var file = XElement.Load(WritingSystemFile);
        file.Descendants(sil + "external-resources").Remove();
        file.Add(new XElement("special", new XAttribute(XNamespace.Xmlns + "sil", sil.NamespaceName),
            new XElement(sil + "external-resources", fonts.Select(f => new XElement(sil + "font", new XAttribute("name", f), new XAttribute("types", "default"))))));
        file.Save(WritingSystemFile);
    });

    private string[] FontsInFile() =>
        [.. XElement.Load(WritingSystemFile).Descendants().Where(e => e.Name.LocalName == "font").Select(e => $"{e.Attribute("name")?.Value} {e.Attribute("types")?.Value}".Trim())];

    private static async Task<string> Font(IMiniLcmReadApi api, string code) => (await api.GetWritingSystem(code, WritingSystemType.Vernacular))!.Font;
    private Task EditInFwLite(UpdateObjectInput<WritingSystem> edit) => _fixture.CrdtApi.UpdateWritingSystem(_code, WritingSystemType.Vernacular, edit);

    [Fact]
    public async Task AFontFromFieldWorks_ComesOnce()
    {
        await ReceiveFonts("Leelawadee", "Angsana New", "Sarabun");

        (await Sync()).Should().Be((1, 0));

        (await Font(_fixture.CrdtApi, _code)).Should().Be("Leelawadee");
        (await Sync()).Should().Be((0, 0));
        FontsInFile().Should().Equal("Leelawadee default", "Angsana New default", "Sarabun default");
    }

    [Theory]
    [InlineData("Andika")]
    [InlineData("leelawadee")]
    [InlineData("Sarabun")]
    [InlineData("")]
    public async Task AFontFromFwLite_IsTheDefaultForEverybody_AndIsSentOnce(string font)
    {
        await ReceiveFonts("Leelawadee", "Angsana New", "Sarabun");
        await Sync();
        await EditInFwLite(new UpdateObjectInput<WritingSystem>().Set(ws => ws.Font, font));

        await Sync();
        // The settings of a user are only on that user's machine
        await ReopenFieldWorks(ForgetPersonalSettings);

        FontsInFile().Should().Equal(font == "" ? [] : [$"{font} default"]);
        (await Font(_fixture.FwDataApi, _code)).Should().Be(font);
        (await Sync()).Should().Be((0, 0));
        (await Font(_fixture.CrdtApi, _code)).Should().Be(font);
    }

    [Fact]
    public async Task AFontChangedInFieldWorks_StillComes_AfterASyncWroteTheWritingSystem()
    {
        await ReceiveFonts("Charis SIL");
        await Sync();
        await EditInFwLite(new UpdateObjectInput<WritingSystem>().Set(ws => ws.Abbreviation, "New"));
        await Sync();

        await ReceiveFonts("Andika");
        await Sync();

        (await Font(_fixture.CrdtApi, _code)).Should().Be("Andika");
        FontsInFile().Should().Equal("Andika default");
        (await Sync()).Should().Be((0, 0));
    }
}
