using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwHeadless;
using FwHeadless.Media;
using FwHeadless.Routes;
using FwHeadless.Services;
using FwLiteProjectSync;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.MediaServer;
using LexCore.Sync;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiniLcm;
using MiniLcm.Models;
using Moq;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace Testing.FwHeadless.Services;

/// <summary>
/// A newer app adds an entry in a way that this server can't read, and moves a sense to it. The server leaves the entry out
/// of its model, so the sense is gone there. A merge would then delete it in FieldWorks.
/// The real sync, with FieldWorks files on disk. Only Mercurial, Lexbox and its media files are replaced.
/// </summary>
[Collection(LiblcmCollection.Name)]
public class UnreadableChangeTests : IAsyncLifetime
{
    private const string UnknownType = nameof(CreateFutureEntryChange);
    private const string UnknownContent = nameof(CreateEntryChange);

    private string _folder = Path.Combine(Path.GetTempPath(), $"{nameof(UnreadableChangeTests)}-{Guid.NewGuid():N}");
    private readonly LexboxStub _lexbox = new();
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly Mock<ISendReceiveService> _sendReceive = new();
    private readonly Mock<MediaFileService> _media;
    private readonly Guid _movedTo = Guid.NewGuid();
    private Entry _entry = null!;
    private IServiceProvider _syncing = null!;
    private Guid Moved => _entry.Senses[1].Id;

    private static int CurrentVersion
    {
        get
        {
            var config = new HarmonyConfig();
            LcmCrdtKernel.ConfigureCrdt(config);
            return config.CurrentModelVersion;
        }
    }

    public UnreadableChangeTests()
    {
        _media = new Mock<MediaFileService>(null!, Options.Create(new FwHeadlessConfig
            { LexboxUrl = "", LexboxUsername = "", LexboxPassword = "", ProjectStorageRoot = "", MediaFileAuthority = "" }), _sendReceive.Object);
        _media.Setup(m => m.SyncMediaFiles(It.IsAny<SIL.LCModel.LcmCache>())).ReturnsAsync(new MediaFileService.MediaFileSyncResult([], []));
        _media.Setup(m => m.SyncMediaFiles(It.IsAny<Guid>(), It.IsAny<LcmMediaService>(), It.IsAny<MediaInUse>())).Returns(Task.CompletedTask);
    }

    public async Task InitializeAsync()
    {
        _sendReceive.Setup(s => s.SendReceive(It.IsAny<FwDataProject>(), It.IsAny<string?>(), It.IsAny<string?>()))
            .ReturnsAsync(new SendReceiveHelpers.LfMergeBridgeResult("success"));
        await using (var server = Server())
        {
            var project = FwProject(server);
            Directory.CreateDirectory(project.ProjectFolder);
            server.GetRequiredService<IProjectLoader>().NewProject(project, "en", "en").Dispose();
        }
        await InFieldWorks(async fwData => _entry = await fwData.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses =
            [
                new Sense { Gloss = { ["en"] = "stays" } },
                new Sense { Gloss = { ["en"] = "moves" }, ExampleSentences = [new ExampleSentence { Sentence = { ["en"] = new RichString("comes along", "en") } }] }
            ]
        }));
        (await Sync()).Status.Should().Be(SyncJobStatusEnum.Success, "the first sync imports the project");
        (await Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        _sendReceive.Invocations.Clear();
    }

    public Task DisposeAsync()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        return Task.CompletedTask;
    }

    private ServiceProvider Server(Action<IServiceCollection>? version = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationManager());
        services.AddFwHeadless();
        services.Configure<FwHeadlessConfig>(config =>
        {
            config.LexboxUrl = "http://localhost/";
            config.LexboxUsername = "admin";
            config.LexboxPassword = "pass";
            config.ProjectStorageRoot = _folder;
            config.MediaFileAuthority = "localhost";
        });
        services.Configure<LcmCrdtConfig>(config =>
        {
            config.ProjectPath = _folder;
            config.EnableProjectDataFileCache = false;
            config.ThrowOnModelVersionReconcileFailure = true;
        });
        services.AddSingleton<IHttpClientFactory>(_lexbox);
        services.AddSingleton(_sendReceive.Object);
        var lookup = new Mock<IProjectLookupService>();
        lookup.Setup(l => l.GetProjectCode(_projectId)).ReturnsAsync("test");
        lookup.Setup(l => l.IsCrdtProject(_projectId)).ReturnsAsync(false);
        services.AddSingleton(lookup.Object);
        services.AddSingleton(_media.Object);
        version?.Invoke(services);
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Another version starts as a new process. This one remembers which databases it brought up to date, so it gets them at another place.
    /// </summary>
    private void Deploy()
    {
        var folder = _folder + "+";
        Directory.Move(_folder, folder);
        _folder = folder;
    }

    /// <summary>the server's next version, which knows both kinds of changes</summary>
    private static void NextVersion(IServiceCollection services)
    {
        services.Configure<HarmonyConfig>(config =>
        {
            config.ModelVersionBuilder.Add(config.CurrentModelVersion + 1, "Future", v => v.Change<CreateFutureEntryChange>().Change<CreateEntryChange>().Change<CreateFutureSenseChange>());
            config.ConfigureJsonOptions(options => options.Converters.Add(new FutureKindConverter()));
        });
        // the model holds how changes are read, and EF shares it in the whole process
        services.ConfigureDbContext<LcmCrdtDbContext>(options => options.ReplaceService<IModelCacheKeyFactory, NextVersionModelKey>());
    }

    private sealed class NextVersionModelKey : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => (typeof(NextVersionModelKey), context.GetType(), designTime);
    }

    private class CreateFutureEntryChange(Guid entityId) : CreateChange<Entry>(entityId), ISelfNamedType<CreateFutureEntryChange>
    {
        public required MultiString LexemeForm { get; init; }
        public override ValueTask<Entry> NewEntity(Commit commit, IChangeContext context) => new(new Entry { Id = EntityId, LexemeForm = LexemeForm });
    }

    private class CreateFutureSenseChange(Guid entityId) : CreateChange<Sense>(entityId), ISelfNamedType<CreateFutureSenseChange>
    {
        public required Guid EntryId { get; init; }
        public override ValueTask<Sense> NewEntity(Commit commit, IChangeContext context) => new(new Sense { Id = EntityId, EntryId = EntryId, Order = 9 });
    }

    private sealed class FutureKindConverter : JsonConverter<MorphTypeKind>
    {
        public override MorphTypeKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var name = reader.GetString()!;
            return name == "FutureKind" ? MorphTypeKind.Phrase : Enum.Parse<MorphTypeKind>(name);
        }

        public override void Write(Utf8JsonWriter writer, MorphTypeKind value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value == MorphTypeKind.Phrase ? "FutureKind" : value.ToString());
    }

    private FwDataProject FwProject(IServiceProvider server) =>
        server.GetRequiredService<IOptions<FwHeadlessConfig>>().Value.GetFwDataProject("test", _projectId);

    private async Task<SyncJobResult> Sync(Action<IServiceCollection>? version = null, bool onlyHarmony = false)
    {
        await using var server = Server(version);
        await using var scope = server.CreateAsyncScope();
        _syncing = scope.ServiceProvider;
        return await ActivatorUtilities.CreateInstance<SyncWorker>(scope.ServiceProvider, _projectId).ExecuteSync(CancellationToken.None, onlyHarmony);
    }

    private async Task InFieldWorks(Func<FwDataMiniLcmApi, Task> action)
    {
        await using var server = Server();
        await using var scope = server.CreateAsyncScope();
        var project = FwProject(server);
        var factory = scope.ServiceProvider.GetRequiredService<FwDataFactory>();
        await using var close = factory.DeferCloseAsync(project);
        var fwData = factory.GetFwDataMiniLcmApi(project, true);
        await action(fwData);
        fwData.Save();
    }

    private async Task<Entry?> InFieldWorks(Guid entryId)
    {
        Entry? entry = null;
        await InFieldWorks(async fwData => entry = await fwData.GetEntry(entryId));
        return entry;
    }

    private void NewerAppMovesASense(string unreadable) => _lexbox.Receive(CurrentVersion + 1,
        (_movedTo, $$"""{"$type":"{{unreadable}}","lexemeForm":{"en":"new kind"},"morphType":"FutureKind","entityId":"{{_movedTo}}"}"""),
        (Moved, $$"""{"$type":"MoveSenseToEntryChange","entryId":"{{_movedTo}}","order":1,"entityId":"{{Moved}}"}"""));

    private async Task ShouldHaveStopped(SyncJobResult result)
    {
        (await InFieldWorks(_entry.Id))!.Senses.Should().HaveCount(2, "FieldWorks has to keep the sense");
        result.Status.Should().Be(SyncJobStatusEnum.UnableToSync, result.Error);
        result.Error.Should().Contain("Lexbox needs an update").And.Contain("Nothing is lost");
        _sendReceive.Verify(s => s.SendReceive(It.IsAny<FwDataProject>(), It.IsAny<string?>(), It.IsAny<string?>()), Times.Never);
    }

    private async Task ShouldBeComplete()
    {
        (await InFieldWorks(_entry.Id))!.Senses.Select(s => s.Id).Should().Equal(_entry.Senses[0].Id);
        var movedTo = await InFieldWorks(_movedTo);
        movedTo!.LexemeForm["en"].Should().Be("new kind");
        movedTo.Senses.Select(s => s.Id).Should().Equal(Moved);
        movedTo.Senses.Single().ExampleSentences.Select(e => e.Id).Should().Equal(_entry.Senses[1].ExampleSentences.Single().Id);
    }

    private string SentToFieldWorksFile => Directory.GetFiles(_folder, "*_sent_to_fieldworks.json", SearchOption.AllDirectories).Single();
    private string SnapshotFile => Directory.GetFiles(_folder, "*_snapshot.json", SearchOption.AllDirectories).Single();

    [Theory]
    [InlineData(UnknownType)]
    [InlineData(UnknownContent)]
    public async Task FieldWorksWaitsForTheServersUpdateAndThenGetsEverything(string unreadable)
    {
        NewerAppMovesASense(unreadable);
        var snapshot = await File.ReadAllTextAsync(SnapshotFile);
        var sentToFieldWorks = await File.ReadAllTextAsync(SentToFieldWorksFile);

        await ShouldHaveStopped(await Sync());
        // now it's in the server's own copy, and there is nothing new
        await ShouldHaveStopped(await Sync());
        (await File.ReadAllTextAsync(SnapshotFile)).Should().Be(snapshot);
        (await File.ReadAllTextAsync(SentToFieldWorksFile)).Should().Be(sentToFieldWorks);
        var commits = _lexbox.Count;

        // both sides go on working
        await InFieldWorks(fwData => fwData.UpdateSense(_entry.Id, Moved, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "from FieldWorks")));
        var onLexbox = Guid.NewGuid();
        _lexbox.Receive(CurrentVersion, (onLexbox, $$"""{"$type":"CreateEntryChange","lexemeForm":{"en":"from an app"},"entityId":"{{onLexbox}}"}"""));
        await ShouldHaveStopped(await Sync());
        // this one would send what the last one wrote to the server's own copy
        await ShouldHaveStopped(await Sync());
        _lexbox.Count.Should().Be(commits + 1, "nothing of FieldWorks was sent");

        Deploy();
        var updated = await Sync(NextVersion);

        updated.Status.Should().Be(SyncJobStatusEnum.Success, updated.Error);
        await ShouldBeComplete();
        (await InFieldWorks(_movedTo))!.Senses.Single().Gloss["en"].Should().Be("from FieldWorks");
        (await InFieldWorks(onLexbox)).Should().NotBeNull();
        _lexbox.Changes("DeleteChange", "delete:").Should().BeEmpty("nobody deleted anything");
        var again = await Sync(NextVersion);
        again.SyncResult.Should().Be(new SyncResult(0, 0), "everything is in step");
    }

    /// <summary>needs the database without a foreign key for a component's sense, or the sync fails without the message</summary>
    [Fact]
    public async Task ALinkToASenseThatTheServerCantReadWaitsForItsUpdateToo()
    {
        var (complexForm, sense, link) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        _lexbox.Receive(CurrentVersion + 1,
            (complexForm, $$"""{"$type":"CreateEntryChange","lexemeForm":{"en":"complex form"},"entityId":"{{complexForm}}"}"""),
            (sense, $$"""{"$type":"{{nameof(CreateFutureSenseChange)}}","entryId":"{{_entry.Id}}","entityId":"{{sense}}"}"""),
            (link, $$"""{"$type":"AddEntryComponentChange","order":1,"complexFormEntryId":"{{complexForm}}","componentEntryId":"{{_entry.Id}}","componentSenseId":"{{sense}}","entityId":"{{link}}"}"""));

        await ShouldHaveStopped(await Sync());
        (await Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);
        await ShouldHaveStopped(await Sync());

        Deploy();
        var updated = await Sync(NextVersion);
        updated.Status.Should().Be(SyncJobStatusEnum.Success, updated.Error);
        (await InFieldWorks(_entry.Id))!.Senses.Should().HaveCount(3).And.Contain(s => s.Id == sense);
        (await InFieldWorks(complexForm))!.Components.Should().ContainSingle().Which.ComponentSenseId.Should().Be(sense);
        // the older app added the link without a type, and the sync gives it none either
        (await InFieldWorks(complexForm))!.ComplexFormTypes.Should().BeEmpty();
        _lexbox.Changes("AddComplexFormType").Should().BeEmpty();
        (await Sync(NextVersion)).SyncResult.Should().Be(new SyncResult(0, 0));
    }

    /// <summary>
    /// The new version merged everything already. The older one has it in its database, but can't read it.
    /// </summary>
    [Theory]
    [InlineData(UnknownType)]
    [InlineData(UnknownContent)]
    public async Task AServerThatIsRolledBackStopsToo(string unreadable)
    {
        NewerAppMovesASense(unreadable);
        Deploy();
        (await Sync(NextVersion)).Status.Should().Be(SyncJobStatusEnum.Success);
        Deploy();

        var result = await Sync();

        result.Status.Should().Be(SyncJobStatusEnum.UnableToSync, result.Error);
        await ShouldBeComplete();

        Deploy();
        (await Sync(NextVersion)).SyncResult.Should().Be(new SyncResult(0, 0));
        await ShouldBeComplete();
    }

    /// <summary>the change comes in with the last step of a merge, or with the Harmony sync between two merges</summary>
    [Fact]
    public async Task AChangeThatAnEarlierRunStoredStopsTheSync()
    {
        NewerAppMovesASense(UnknownType);
        (await Sync(onlyHarmony: true)).Status.Should().Be(SyncJobStatusEnum.SuccessHarmonyOnly);
        _lexbox.Clear();

        await ShouldHaveStopped(await Sync());
    }

    /// <summary>it deletes files whose resource only looks gone</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MediaFilesAreNotSyncedWithAnIncompleteModel(bool onlyHarmony)
    {
        _media.Invocations.Clear();
        await Sync(onlyHarmony: onlyHarmony);
        _media.Verify(m => m.SyncMediaFiles(It.IsAny<Guid>(), It.IsAny<LcmMediaService>(), It.IsAny<MediaInUse>()), Times.Once);
        _media.Invocations.Clear();
        NewerAppMovesASense(UnknownType);

        await Sync(onlyHarmony: onlyHarmony);

        _media.Verify(m => m.SyncMediaFiles(It.IsAny<Guid>(), It.IsAny<LcmMediaService>(), It.IsAny<MediaInUse>()), Times.Never);
    }

    /// <summary>a Harmony sync that somebody asks for brings the change in while the merge writes</summary>
    [Fact]
    public async Task AChangeThatArrivesDuringTheMergeStopsIt()
    {
        Guid added = default;
        await InFieldWorks(async fwData => added = (await fwData.CreateEntry(new Entry { LexemeForm = { ["en"] = "from FieldWorks" } })).Id);

        var arrived = 0;
        var result = await Sync(services => DuringTheMerge(services, async crdtSync =>
        {
            if (arrived++ > 0) return;
            NewerAppMovesASense(UnknownType);
            await crdtSync.SyncHarmonyProject();
        }));

        arrived.Should().BeGreaterThan(0);
        // the merge works on a copy, which doesn't get the change
        result.Status.Should().Be(SyncJobStatusEnum.Success, result.Error);
        _sendReceive.Invocations.Clear();
        await ShouldHaveStopped(await Sync());
        Deploy();
        (await Sync(NextVersion)).Status.Should().Be(SyncJobStatusEnum.Success);
        await ShouldBeComplete();
        await InFieldWorks(async fwData => (await fwData.GetAllEntries().ToArrayAsync()).Select(e => e.Id).Should()
            .BeEquivalentTo([_entry.Id, _movedTo, added]));
        (await Sync(NextVersion)).SyncResult.Should().Be(new SyncResult(0, 0));
    }

    /// <summary>the merge validates every entry that it adds on either side</summary>
    private void DuringTheMerge(IServiceCollection services, Func<CrdtSyncService, Task> action) =>
        services.AddScoped<IValidator<Entry>>(_ =>
        {
            var validator = new InlineValidator<Entry>();
            validator.RuleFor(e => e).CustomAsync(async (_, _, _) => await action(_syncing.GetRequiredService<CrdtSyncService>()));
            return validator;
        });

    [Fact]
    public async Task TheSnapshotIsNotRebuiltFromAnIncompleteModel()
    {
        NewerAppMovesASense(UnknownType);
        await Sync(onlyHarmony: true);
        var snapshot = await File.ReadAllTextAsync(SnapshotFile);
        await using var server = Server();
        await using var scope = server.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var config = services.GetRequiredService<IOptions<FwHeadlessConfig>>();
        await services.OpenCrdtProject(new CrdtProject("crdt", config.Value.GetCrdtFile("test", _projectId)));

        var result = await MergeRoutes.RegenerateProjectSnapshot(_projectId, services.GetRequiredService<CurrentProjectService>(),
            services.GetRequiredService<IProjectLookupService>(), services.GetRequiredService<ProjectSnapshotService>(),
            services.GetRequiredService<PendingMergeService>(), services.GetRequiredService<SyncHostedService>(),
            services.GetRequiredService<IProjectMetadataService>(), services.GetRequiredService<SnapshotAtCommitService>(), services.GetRequiredService<CrdtProjectsService>(),
            services.GetRequiredService<CrdtSyncService>(), services.GetRequiredService<HarmonySyncScheduler>(),
            services, config, _lexbox.Last);

        result.Result.Should().BeOfType<ProblemHttpResult>().Which.StatusCode.Should().Be(409);
        (await File.ReadAllTextAsync(SnapshotFile)).Should().Be(snapshot);
    }

    /// <summary>otherwise every edit in an updated app would stop FieldWorks until the server is updated</summary>
    [Fact]
    public async Task ChangesOfANewerAppThatTheServerCanReadGoToFieldWorks()
    {
        var added = Guid.NewGuid();
        _lexbox.Receive(CurrentVersion + 1, (added, $$"""{"$type":"CreateEntryChange","lexemeForm":{"en":"readable"},"entityId":"{{added}}"}"""));

        (await Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await InFieldWorks(added)).Should().NotBeNull();
    }

    /// <summary>FieldWorks has nothing like it. Views and people that only a later version knows must not stop the sync either</summary>
    [Theory]
    [InlineData(0, "\"viewId\":\"FieldWorks\"")]
    [InlineData(0, "\"viewId\":null")]
    [InlineData(1, "\"viewId\":\"LaterView\",\"role\":\"Editor\"")]
    public async Task ADefaultViewDoesntStopTheSync(int newerBy, string members)
    {
        var everyone = ViewAssignment.EveryoneId;
        _lexbox.Receive(CurrentVersion + newerBy, (everyone, $$"""{"$type":"SetViewAssignmentChange",{{members}},"entityId":"{{everyone}}"}"""));

        var result = await Sync();

        result.Status.Should().Be(SyncJobStatusEnum.Success, result.Error);
        result.SyncResult.Should().Be(new SyncResult(0, 0));
    }

    /// <summary>keeps commits like Lexbox does, and leaves it to the client to ignore those that it has</summary>
    private sealed class LexboxStub : HttpMessageHandler, IHttpClientFactory
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
        private readonly Dictionary<Guid, ServerCommit> _commits = [];
        private DateTimeOffset _last = DateTimeOffset.UtcNow;

        public int Count => _commits.Count;
        public Guid Last => _commits.Values.MaxBy(c => c.CompareKey)!.Id;
        public void Clear() => _commits.Clear();
        public IEnumerable<string> Changes(params string[] types) => _commits.Values.SelectMany(c => c.ChangeEntities)
            .Select(c => c.Change.Type).Where(t => types.Any(t.StartsWith));

        public void Receive(int version, params (Guid EntityId, string Change)[] changes)
        {
            var id = Guid.NewGuid();
            _last = DateTimeOffset.UtcNow > _last ? DateTimeOffset.UtcNow : _last.AddMilliseconds(1);
            _commits.Add(id, new ServerCommit(id)
            {
                ClientId = Guid.NewGuid(),
                HybridDateTime = new HybridDateTime(_last, 0),
                ChangeEntities = [.. changes.Select((c, i) => new ChangeEntity<ServerJsonChange>
                {
                    Index = i,
                    CommitId = id,
                    EntityId = c.EntityId,
                    AuthoredModelVersion = version,
                    Change = JsonDocument.Parse(c.Change).RootElement
                })]
            });
        }

        public HttpClient CreateClient(string name) => new(this, false) { BaseAddress = new Uri("http://localhost/") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/add"))
            {
                foreach (var commit in JsonSerializer.Deserialize<ServerCommit[]>(await request.Content!.ReadAsStringAsync(cancellationToken), Json)!)
                    _commits.TryAdd(commit.Id, commit);
            }
            var state = new SyncState(new Dictionary<Guid, long>());
            object body = path.EndsWith("/changes") ? new { missingFromClient = _commits.Values, serverSyncState = state } : state;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json")
            };
        }
    }
}
