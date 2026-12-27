using System.Net;
using System.Text;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Tests.Fixtures;
using FwHeadless;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.RemoteSync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.Harmony.Config;

namespace Testing.FwHeadless.Services;

/// <summary>
/// A newer app adds an entry of a kind that this server doesn't know, and moves a sense to it. If the server skipped the
/// entry like an app does, it would delete the sense in FieldWorks.
/// </summary>
public class UnreadableChangeTests : IAsyncLifetime
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"{nameof(UnreadableChangeTests)}-{Guid.NewGuid():N}");
    private readonly LexboxStub _lexbox = new();
    private ServiceProvider _root = null!;
    private AsyncServiceScope _scope;
    private FwDataMiniLcmBridge.Api.FwDataMiniLcmApi _fwData = null!;
    private CrdtMiniLcmApi _crdt = null!;
    private Entry _entry = null!;

    private T Get<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    public async Task InitializeAsync()
    {
        var projectId = Guid.NewGuid();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationManager());
        services.AddFwHeadless();
        services.AddTestFwDataBridge();
        services.Configure<FwHeadlessConfig>(config =>
        {
            config.LexboxUrl = "http://localhost/";
            config.LexboxUsername = "admin";
            config.LexboxPassword = "pass";
            config.ProjectStorageRoot = _folder;
            config.MediaFileAuthority = "localhost";
        });
        services.Configure<LcmCrdtConfig>(config => config.ProjectPath = _folder);
        services.AddSingleton<IHttpClientFactory>(_lexbox);
        _root = services.BuildServiceProvider();
        _scope = _root.CreateAsyncScope();

        var fwDataProject = Get<IOptions<FwHeadlessConfig>>().Value.GetFwDataProject("test", projectId);
        Directory.CreateDirectory(fwDataProject.ProjectFolder);
        Get<MockFwProjectLoader>().NewProject(fwDataProject, "en", "en");
        _fwData = Get<FwDataFactory>().GetFwDataMiniLcmApi(fwDataProject, false);
        _entry = await _fwData.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Gloss = { ["en"] = "stays" } }, new Sense { Gloss = { ["en"] = "moves" } }]
        });
        var crdtProject = await Get<CrdtProjectsService>().CreateProject(new("Test", "test", projectId, FwProjectId: _fwData.ProjectId));
        _crdt = (CrdtMiniLcmApi)await _scope.ServiceProvider.OpenCrdtProject(crdtProject);
        await Get<CrdtFwdataProjectSyncService>().Import(_crdt, _fwData);
        await Get<ProjectSnapshotService>().RegenerateProjectSnapshot(_crdt, fwDataProject, false);
    }

    public async Task DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _root.DisposeAsync();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    /// <summary>the order of steps in SyncWorker</summary>
    private async Task SyncAsTheWorkerDoes()
    {
        await Get<CrdtSyncService>().SyncHarmonyProject();
        var snapshot = await Get<ProjectSnapshotService>().GetProjectSnapshot(_fwData.Project);
        await Get<CrdtFwdataProjectSyncService>().Sync(_crdt, _fwData, snapshot!);
    }

    [Fact]
    public async Task ItStopsTheSyncInsteadOfUndoingTheChangeInFieldWorks()
    {
        var newEntry = Guid.NewGuid();
        var version = Get<IOptions<HarmonyConfig>>().Value.CurrentModelVersion + 1;
        _lexbox.Changes =
        [
            (newEntry, version, $$"""{"$type":"CreateEntryChange","lexemeForm":{"en":"new kind"},"morphType":"ReduplicatedStem","entityId":"{{newEntry}}"}"""),
            (_entry.Senses[1].Id, version, $$"""{"$type":"MoveSenseToEntryChange","entryId":"{{newEntry}}","order":1,"entityId":"{{_entry.Senses[1].Id}}"}""")
        ];
        await using var dbContext = await Get<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var commits = await dbContext.Set<Commit>().CountAsync();

        var error = await Record.ExceptionAsync(SyncAsTheWorkerDoes);

        (await _fwData.GetEntry(_entry.Id))!.Senses.Should().HaveCount(2, "FieldWorks has to keep the sense");
        error.Should().BeOfType<CrdtSyncException>().Which.Message.Should().Contain("out of date");
        (await dbContext.Set<Commit>().CountAsync()).Should().Be(commits);
        _lexbox.Uploads.Should().Be(0);
    }

    private sealed class LexboxStub : HttpMessageHandler, IHttpClientFactory
    {
        public (Guid EntityId, int Version, string Change)[] Changes { get; set; } = [];
        public int Uploads { get; private set; }

        public HttpClient CreateClient(string name) => new(this, false) { BaseAddress = new Uri("http://localhost/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/add")) Uploads++;
            var body = path.EndsWith("/changes") ? $$$"""{"missingFromClient":[{{{CommitJson()}}}],"serverSyncState":{"clientHeads":{} } }""" : """{"clientHeads":{}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }

        private string CommitJson()
        {
            var id = Guid.NewGuid();
            var changes = Changes.Select((c, i) =>
                $$"""{"index":{{i}},"commitId":"{{id}}","entityId":"{{c.EntityId}}","authoredModelVersion":{{c.Version}},"change":{{c.Change}} }""");
            return $$"""
                {"id":"{{id}}","clientId":"{{Guid.NewGuid()}}","hybridDateTime":{"dateTime":"{{DateTimeOffset.UtcNow.AddMinutes(1):O}}","counter":0},
                 "metadata":{},"changeEntities":[{{string.Join(",", changes)}}]}
                """;
        }
    }
}
