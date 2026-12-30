using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using FwLiteShared.LocalSync;
using FwLiteShared.LocalSync.Hosting;
using LcmCrdt.Changes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using SystemTextJsonPatch;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

/// <summary>
/// The app as it is syncs with one that is a model version ahead and knows one more kind of morph type,
/// which this one can't read.
/// </summary>
public class UnreadableChangeSyncTests : IAsyncLifetime
{
    private const MorphTypeKind NewKind = (MorphTypeKind)99;
    private const string NewKindName = "ReduplicatedStem";

    private readonly Guid _projectId = Guid.NewGuid();
    private readonly TempFolder _folder = new();
    private readonly MiniLcmApiFixture _new;
    private readonly MiniLcmApiFixture _old;
    private Entry _shared = null!;

    public UnreadableChangeSyncTests()
    {
        _new = CreateNewApp();
        _old = CreateFixture(_projectId, seedWs: false);
    }

    private MiniLcmApiFixture CreateNewApp(bool seedWs = true) => MiniLcmApiFixture.Create(seedWs, _projectId, services =>
    {
        AddLocalSyncServices(services);
        NewApp(services);
    });

    public async Task InitializeAsync()
    {
        await _new.InitializeAsync();
        await _old.InitializeAsync();
        await MakeEditor(_new, "new-user");
        await MakeEditor(_old, "old-user");
        _shared = await _new.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "shared" },
            Senses = [Sense("stays"), Sense("moves")]
        });
        // the old one starts as a copy
        await _old.DataModel.SyncWith(_new.DataModel);
    }

    public async Task DisposeAsync()
    {
        await _old.DisposeAsync();
        await _new.DisposeAsync();
        _folder.Dispose();
    }

    private static Sense Sense(string gloss) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss } };

    private static void NewApp(IServiceCollection services)
    {
        services.Configure<HarmonyConfig>(config =>
        {
            config.ModelVersionBuilder.Add(config.CurrentModelVersion + 1, "Reduplicated stems", v => v
                .Change<CreateEntryChange>()
                .Change<JsonPatchChange<Entry>>());
            config.ConfigureJsonOptions(options => options.Converters.Add(new NewKindConverter()));
        });
        // the model holds how changes are read, and EF shares it in the whole process
        services.ConfigureDbContext<LcmCrdtDbContext>(options => options.ReplaceService<IModelCacheKeyFactory, NewAppModelKey>());
    }

    private sealed class NewAppModelKey : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => (typeof(NewAppModelKey), context.GetType(), designTime);
    }

    private sealed class NewKindConverter : JsonConverter<MorphTypeKind>
    {
        public override MorphTypeKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var name = reader.GetString()!;
            return name == NewKindName ? NewKind : Enum.Parse<MorphTypeKind>(name);
        }

        public override void Write(Utf8JsonWriter writer, MorphTypeKind value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value == NewKind ? NewKindName : value.ToString());
    }

    /// <summary>through the real server for nearby devices, which reads and writes the same as Lexbox</summary>
    private async Task SyncOverHttp(MiniLcmApiFixture joiner, MiniLcmApiFixture host)
    {
        var hosting = host.GetService<LocalSyncHosting>();
        var info = await hosting.StartHosting(host.GetService<CurrentProjectService>().Project, new HostingNetwork.Existing(IPAddress.Loopback));
        try
        {
            var address = new Uri($"http://127.0.0.1:{info.Port}");
            var device = joiner.GetService<LocalSyncJoiner>();
            device.PollInterval = TimeSpan.FromMilliseconds(20);
            var join = device.Join(address, "phone");
            JoinerPeer? pending;
            while ((pending = info.Session.Peers.FirstOrDefault(p => p.State == JoinState.Pending)) is null) await Task.Delay(20);
            info.Session.Approve(pending.RequestId);
            var result = await device.Sync(address, await join);
            result.Synced.Should().BeTrue($"{result.Problem}");
        }
        finally
        {
            await hosting.StopHosting();
        }
    }

    private async Task SyncOverFolder(MiniLcmApiFixture app) =>
        (await app.GetService<FolderSyncService>().SyncWithFolder(_folder.Path)).Synced.Should().BeTrue();

    private static readonly SyncState Nothing = new(new Dictionary<Guid, long>());
    private static JsonSerializerOptions Wire(MiniLcmApiFixture app) => app.HarmonyConfig.MakeLcmCrdtSyncJsonOptions();

    private static async Task<string[]> SentChanges(MiniLcmApiFixture app, Guid commitId) =>
        [.. (await app.DataModel.GetChanges(Nothing)).MissingFromClient.Single(c => c.Id == commitId).ChangeEntities
            .Select(e => JsonSerializer.Serialize(e, Wire(app)))];

    private static async Task<string> State(IServiceProvider app)
    {
        var options = app.GetRequiredService<Microsoft.Extensions.Options.IOptions<HarmonyConfig>>().Value.JsonSerializerOptions;
        var entries = await app.GetRequiredService<IMiniLcmApi>().GetAllEntries().OrderBy(e => e.Id).ToArrayAsync();
        var snapshots = await app.GetRequiredService<DataModel>().GetLatestSnapshots().OrderBy(s => s.EntityId)
            .Select(s => JsonSerializer.Serialize(s.Entity.DbObject, s.Entity.DbObject.GetType(), options)).ToArrayAsync();
        return JsonSerializer.Serialize(entries, options) + "\n" + string.Join('\n', snapshots);
    }

    /// <summary>the new version opens the old app's database file</summary>
    private async Task<ServiceProvider> Update(MiniLcmApiFixture app)
    {
        var path = Path.Combine(_folder.Path, $"{Guid.NewGuid():N}.sqlite");
        await app.DbContext.Database.OpenConnectionAsync();
        await using (var copy = new SqliteConnection($"Data Source={path}"))
        {
            await copy.OpenAsync();
            ((SqliteConnection)app.DbContext.Database.GetDbConnection()).BackupDatabase(copy);
        }
        var services = new ServiceCollection().AddTestLcmCrdtClient();
        services.Configure<LcmCrdtConfig>(config =>
        {
            config.ProjectPath = _folder.Path;
            config.ThrowOnModelVersionReconcileFailure = true;
        });
        NewApp(services);
        var updated = services.BuildServiceProvider();
        await updated.OpenCrdtProject(new CrdtProject("updated", path));
        return updated;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOlderAppGoesOnSyncingAndHasEverythingAfterItsUpdate(bool folder)
    {
        async Task Sync()
        {
            if (!folder)
            {
                await SyncOverHttp(_old, _new);
                return;
            }
            await SyncOverFolder(_new);
            await SyncOverFolder(_old);
            await SyncOverFolder(_new);
        }
        var unreadable = await _new.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "new kind" },
            MorphType = NewKind,
            Senses = [Sense("its own")]
        });
        var moved = _shared.Senses[1].Id;
        await _new.DataModel.AddChange(Guid.NewGuid(), new MoveSenseToEntryChange(moved, unreadable.Id, 2));
        await _new.DataModel.AddChange(Guid.NewGuid(), new JsonPatchChange<Entry>(_shared.Id,
            new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], "shared é")));
        var onOld = await _old.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "from the old app" } });

        await Sync();
        await _old.DataModel.AddChange(Guid.NewGuid(), new JsonPatchChange<Sense>(_shared.Senses[0].Id,
            new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], "edited in the old app")));
        await Sync();

        (await _old.Api.GetEntry(unreadable.Id)).Should().BeNull();
        var shared = await _old.Api.GetEntry(_shared.Id);
        shared!.LexemeForm["en"].Should().Be("shared é", "what it can read is up to date");
        (await _new.Api.GetEntry(onOld.Id)).Should().NotBeNull();
        (await _new.Api.GetEntry(_shared.Id))!.Senses.Single().Gloss["en"].Should().Be("edited in the old app");
        var commit = (await _new.DataModel.GetChanges(Nothing)).MissingFromClient
            .Single(c => c.ChangeEntities.Any(e => e.Change is CreateEntryChange && e.EntityId == unreadable.Id)).Id;
        (await SentChanges(_new, commit)).Should().Contain(c => c.Contains(NewKindName));
        // a folder has Pascal casing, which an unread change keeps and every app reads
        (await SentChanges(_old, commit)).Should().Equal(await SentChanges(_new, commit),
            (a, b) => a.Equals(b, folder ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        var activity = await _old.GetService<HistoryService>().ProjectActivity(0, 100);
        activity.Should().Contain(a => a.CommitId == commit);

        await using var updated = await Update(_old);
        var received = await updated.GetRequiredService<IMiniLcmApi>().GetEntry(unreadable.Id);
        received!.MorphType.Should().Be(NewKind);
        received.Senses.Select(s => s.Id).Should().BeEquivalentTo([unreadable.Senses[0].Id, moved]);
        (await State(updated)).Should().Be(await State(_new.GetService<IServiceProvider>()));
    }
}
