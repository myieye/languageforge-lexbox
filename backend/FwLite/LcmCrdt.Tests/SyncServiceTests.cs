using System.Net;
using System.Text;
using System.Text.Json;
using FwLiteShared.Auth;
using FwLiteShared.Events;
using FwLiteShared.Projects;
using FwLiteShared.Services;
using FwLiteShared.Sync;
using LcmCrdt.Data;
using LcmCrdt.Tests.LocalSync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SIL.Harmony;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests;

/// <summary>The sync with Lexbox as the app does it, against a Lexbox that is only its commit API.</summary>
public class SyncServiceTests : IAsyncLifetime
{
    private static readonly LexboxServer Lexbox = new(new Uri("https://lexbox.test"), "Test");
    private readonly MiniLcmApiFixture _lexbox = MiniLcmApiFixture.Create();
    private MiniLcmApiFixture _device = null!;
    private FakeLexbox _http = null!;

    public async Task InitializeAsync()
    {
        await _lexbox.InitializeAsync();
        _http = new FakeLexbox(_lexbox);
        _device = MiniLcmApiFixture.Create(seedWs: false, configureServices: AddSyncServices);
        await _device.InitializeAsync();
        await _device.GetService<CurrentProjectService>().SetProjectSyncOrigin(Lexbox.Authority, _device.GetService<CurrentProjectService>().ProjectData.Id);
        (await Sync()).IsSynced.Should().BeTrue();
    }

    public async Task DisposeAsync()
    {
        await _device.DisposeAsync();
        await _lexbox.DisposeAsync();
    }

    private void AddSyncServices(IServiceCollection services)
    {
        LocalSyncTestHelpers.AddLocalSyncServices(services);
        services.Configure<AuthConfig>(config => config.LexboxServers = [Lexbox]);
        services.AddSingleton<OAuthClientFactory>(sp => new SignedInFactory(sp, _http));
        services.AddSingleton<LexboxProjectChangeListener>();
        services.AddSingleton<LexboxProjectService>();
        services.AddScoped<SyncService>();
    }

    private Task<SyncResults> Sync() => _device.GetService<SyncService>().ExecuteSync();

    private static Sense NewSense(string gloss) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss } };

    /// <summary>The device restores a word that got a meaning on Lexbox after the delete.</summary>
    private async Task<Guid> RestoreWithoutTheAddedMeaning()
    {
        var word = await _lexbox.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [NewSense("first")] });
        await Sync();
        await _device.Api.DeleteEntry(word.Id);
        await _lexbox.Api.CreateSense(word.Id, NewSense("added"));
        await _device.GetService<EntryRestoreService>().RestoreEntry(word.Id);
        return word.Id;
    }

    private static async Task<string[]> Glosses(MiniLcmApiFixture project, Guid wordId) =>
        [.. (await project.Api.GetEntry(wordId))!.Senses.Select(s => s.Gloss["en"])];

    private async Task<int?> PendingCommits() => await _device.GetService<SyncRepository>().CountPendingCommits();

    [Fact]
    public async Task ASync_BringsBackWhatArrivesLate_AndSendsIt()
    {
        var wordId = await RestoreWithoutTheAddedMeaning();

        var result = await Sync();

        result.IsSynced.Should().BeTrue();
        result.MissingFromRemote.Should().HaveCount(3, "the delete, the restore, and what brought the meaning back");
        (await Glosses(_device, wordId)).Should().Equal("first", "added");
        (await Glosses(_lexbox, wordId)).Should().Equal("first", "added");
        (await PendingCommits()).Should().Be(0);

        var uploads = _http.Uploads;
        await Sync();
        _http.Uploads.Should().Be(uploads);
    }

    [Fact]
    public async Task ConnectionLostBeforeItIsSent_TheNextSyncSendsIt()
    {
        var wordId = await RestoreWithoutTheAddedMeaning();
        _http.FailAfterUploads = 1;

        (await Sync()).IsSynced.Should().BeFalse();
        (await PendingCommits()).Should().BePositive();
        (await Glosses(_lexbox, wordId)).Should().Equal("first");

        _http.FailAfterUploads = null;
        (await Sync()).IsSynced.Should().BeTrue();
        (await Glosses(_lexbox, wordId)).Should().Equal("first", "added");
        (await PendingCommits()).Should().Be(0);
    }

    [Fact]
    public async Task ClosedBeforeItLooked_TheNextSyncBringsItBack()
    {
        var wordId = await RestoreWithoutTheAddedMeaning();
        await _device.DataModel.SyncWith(_lexbox.DataModel);
        (await Glosses(_device, wordId)).Should().Equal("first");

        await Sync();

        (await Glosses(_lexbox, wordId)).Should().Equal("first", "added");
    }

    private class SignedInFactory(IServiceProvider provider, FakeLexbox http)
        : OAuthClientFactory(provider, provider.GetRequiredService<IOptions<AuthConfig>>(), NullLogger<OAuthClientFactory>.Instance)
    {
        private readonly SignedInClient _client = new(provider.GetRequiredService<GlobalEventBus>(), http);
        public override OAuthClient GetClient(LexboxServer server) => _client;
    }

    private class SignedInClient(GlobalEventBus eventBus, FakeLexbox http) : OAuthClient(null!, Lexbox, NullLogger<OAuthClient>.Instance, eventBus)
    {
        public override ValueTask<bool> IsSignedIn() => ValueTask.FromResult(true);
        public override Task<LexboxUser?> GetCurrentUser() => Task.FromResult<LexboxUser?>(new("editor", "editor-id"));
        public override ValueTask<HttpClient?> CreateHttpClient() =>
            ValueTask.FromResult<HttpClient?>(new HttpClient(http, disposeHandler: false) { BaseAddress = Lexbox.Authority });
    }

    private class FakeLexbox(MiniLcmApiFixture project) : HttpMessageHandler
    {
        private readonly JsonSerializerOptions _json = project.HarmonyConfig.MakeLcmCrdtSyncJsonOptions();
        public int Uploads { get; private set; }
        public int? FailAfterUploads { get; set; }
        private int _uploadsBefore;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (FailAfterUploads is null) _uploadsBefore = Uploads;
            else if (Uploads - _uploadsBefore >= FailAfterUploads) throw new HttpRequestException("connection lost");

            async Task<T> Read<T>() => JsonSerializer.Deserialize<T>(await request.Content!.ReadAsStringAsync(cancellationToken), _json)!;
            HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(JsonSerializer.Serialize(value, _json), Encoding.UTF8, "application/json"),
            };

            if (path.EndsWith("/checkConnection")) return new(HttpStatusCode.OK);
            if (path.EndsWith("/get")) return Json(await project.DataModel.GetSyncState());
            if (path.EndsWith("/changes")) return Json(await project.DataModel.GetChanges(await Read<SyncState>()));
            if (path.EndsWith("/add"))
            {
                await ((ISyncable)project.DataModel).AddRangeFromSync(await Read<Commit[]>());
                Uploads++;
                return new(HttpStatusCode.OK);
            }
            return new(HttpStatusCode.NotFound) { RequestMessage = request };
        }
    }
}
