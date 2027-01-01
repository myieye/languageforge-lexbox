using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions.Execution;
using LcmCrdt;
using LcmCrdt.Changes;
using LexCore.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SIL.Harmony.Config;
using SIL.Harmony.Core;
using Xunit.Abstractions;

namespace SyncChecks.Simulator;

/// <summary>
/// A server that can't read what a newer app wrote, with the real LfMergeBridge and Mercurial, and with a merge that was killed or couldn't be sent before that.
/// </summary>
public class GuardScenarios(ITestOutputHelper output) : IAsyncLifetime
{
    private const string FwLite = "FwLite";
    private const string X = "x";
    private World _world = null!;
    private Simulation Simulation => _world.Simulation;

    public async Task InitializeAsync()
    {
        _world = await World.Start();
        await _world.AddFwLiteUser(FwLite);
        await _world.AddFlexUser(X);
    }

    public async Task DisposeAsync()
    {
        HeadlessServer.OtherVersion = null;
        await _world.DisposeAsync();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(CrashPoint.PartOfFwLiteWritten, false)]
    [InlineData(CrashPoint.Synced, false)]
    [InlineData(CrashPoint.Sent, false)]
    [InlineData(CrashPoint.Sent, true)]
    [InlineData(CrashPoint.Published, true)]
    [InlineData(CrashPoint.Noted, false)]
    public async Task AnUnreadableWordArrivesAfterAnUnfinishedMerge(CrashPoint? killedAt, bool killedAgainAfterTheUpdate)
    {
        var senses = Simulation.ReadHub().Files.Objects.Values.Count(o => o.Class == "LexSense");
        await _world.EditGloss(FwLite, 0, 0);
        await _world.EditGloss(X, 3, 0);
        await _world.AddSense(X, 4);
        await _world.Sync(FwLite);
        await _world.Sync(X);
        if (killedAt is { } point) await _world.CrashDuringMerge(point);
        else await _world.FailToSend(() => Task.CompletedTask, Simulation.Server.SendReceives.DisconnectHub);

        var newer = Guid.NewGuid();
        var moved = SimulatedProject.SenseId(1, 0);
        Simulation.Lexbox.Receive(SimulatedProject.Id, new ServerCommit(Guid.NewGuid())
        {
            ClientId = Guid.NewGuid(),
            HybridDateTime = new HybridDateTime(DateTimeOffset.UtcNow, 0),
            ChangeEntities =
            [
                Change(0, newer, $$"""{"$type":"CreateEntryChange","lexemeForm":{"seh":"newer"},"morphType":"FutureKind","entityId":"{{newer}}"}"""),
                Change(1, moved, $$"""{"$type":"MoveSenseToEntryChange","entryId":"{{newer}}","order":1,"entityId":"{{moved}}"}"""),
            ]
        });
        var newest = await _world.EditGloss(FwLite, 0, 0);
        var fromFlex = await _world.EditGloss(X, 6, 0);
        await _world.Sync(FwLite);
        await _world.Sync(X);

        for (var i = 0; i < 2; i++)
        {
            var refused = await Simulation.Server.Merge();
            output.WriteLine($"{refused.Status} {refused.Error?.Split('\n')[0]}");
            refused.Status.Should().Be(SyncJobStatusEnum.UnableToSync, refused.Error);
            Owner(moved).Should().Be(SimulatedProject.EntryId(1), "FieldWorks has to keep the sense");
            Directory.Exists(Simulation.Server.PendingMergeFolder).Should().BeFalse("the earlier merge is finished or dropped, and the refused one was never recorded");
            await Simulation.RestartServer();
        }

        HeadlessServer.OtherVersion = NextVersion;
        // liblcm and Harmony remember files by their path, so the next version gets a new process in real life
        await Simulation.RestartServer(moveStorage: true);
        if (killedAgainAfterTheUpdate) await Simulation.CrashDuringMerge(CrashPoint.Synced);
        for (var i = 0; i < 2; i++)
        {
            var merged = await Simulation.Server.Merge();
            merged.Status.Should().Be(SyncJobStatusEnum.Success, merged.Error);
            if (i == 1) merged.SyncResult.Should().Be(new SyncResult(0, 0));
        }

        using var _ = new AssertionScope();
        var hub = Simulation.ReadHub().Files;
        Owner(moved).Should().Be(newer);
        hub.Gloss(0, 0).Should().Be(newest);
        hub.Gloss(6, 0).Should().Be(fromFlex);
        hub.Objects.Values.Count(o => o.Class == "LexSense").Should().Be(senses + 1, "no sense but the new one of FLEx came or went");
        // each server here starts with an empty table of files, so it makes the records of the pictures anew
        Simulation.Lexbox.Commits.SelectMany(c => c.ChangeEntities).Select(c => c.Change.Type).Should().NotContain(t => t.StartsWith("delete:") && t != "delete:RemoteResource");
    }

    private Guid Owner(Guid sense) => Guid.Parse(Simulation.ReadHub().Files.Objects[sense.ToString()].OwnerId!);

    private static ChangeEntity<ServerJsonChange> Change(int index, Guid entity, string json) => new()
    {
        Index = index, CommitId = Guid.Empty, EntityId = entity, AuthoredModelVersion = Current + 1, Change = JsonDocument.Parse(json).RootElement
    };

    private static int Current
    {
        get
        {
            var config = new HarmonyConfig();
            LcmCrdtKernel.ConfigureCrdt(config);
            return config.CurrentModelVersion;
        }
    }

    private static void NextVersion(IServiceCollection services)
    {
        services.Configure<HarmonyConfig>(config =>
        {
            config.ModelVersionBuilder.Add(config.CurrentModelVersion + 1, "Future", v => v.Change<CreateEntryChange>());
            config.ConfigureJsonOptions(options => options.Converters.Add(new FutureKindConverter()));
        });
        services.ConfigureDbContext<LcmCrdtDbContext>(options => options.ReplaceService<IModelCacheKeyFactory, NextVersionModelKey>());
    }

    private sealed class NextVersionModelKey : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => (typeof(NextVersionModelKey), context.GetType(), designTime);
    }

    private sealed class FutureKindConverter : JsonConverter<MorphTypeKind>
    {
        public override MorphTypeKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString()! is var name && name == "FutureKind" ? MorphTypeKind.Phrase : Enum.Parse<MorphTypeKind>(name);

        public override void Write(Utf8JsonWriter writer, MorphTypeKind value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value == MorphTypeKind.Phrase ? "FutureKind" : value.ToString());
    }
}
