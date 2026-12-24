using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Tests.LocalSync;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using SystemTextJsonPatch;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Older apps write a semantic domain's description into the changes of a sense, newer ones don't.
/// Whatever mix of the two a project gets, every device has to end up with the same senses.
/// </summary>
public class SemanticDomainMixedVersionsTests : IAsyncLifetime
{
    private const string Description = "written by an older app";
    private static readonly Guid ProjectId = Guid.NewGuid();
    private readonly Device[] _devices =
    [
        new("new"), new("old") { WritesDescriptions = true }, new("upgraded") { WritesDescriptions = true }, new("late joiner"),
    ];

    private sealed record Device(string Name)
    {
        public Guid ClientId { get; } = Guid.NewGuid();
        public MiniLcmApiFixture Fixture { get; } = MiniLcmApiFixture.Create(seedWs: false, projectId: ProjectId);
        public bool WritesDescriptions { get; set; }
    }

    public async Task InitializeAsync()
    {
        foreach (var device in _devices) await device.Fixture.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var device in _devices) await device.Fixture.DisposeAsync();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task EveryDeviceEndsUpWithTheSameSenses(int seed)
    {
        var random = new Random(seed);
        var (newer, older, upgraded, lateJoiner) = (_devices[0], _devices[1], _devices[2], _devices[3]);
        Device[] writers = [newer, older, upgraded];
        var domains = Enumerable.Range(1, 5).Select(i => new SemanticDomain
        {
            Id = Guid.NewGuid(),
            Code = $"1.{i}",
            Name = { ["en"] = $"Domain {i}" },
            Abbreviation = { ["en"] = $"1.{i}" },
            Description = { ["en"] = new RichString(Description, "en") },
        }).ToArray();
        Guid[] entryIds = [Guid.NewGuid(), Guid.NewGuid()];
        await newer.Fixture.DataModel.AddChanges(newer.ClientId,
        [
            ..domains.Select(domain => new CreateSemanticDomainChange(domain)),
            ..entryIds.Select(id => new CreateEntryChange(new Entry { Id = id, LexemeForm = { ["en"] = "entry" } })),
            ..Enumerable.Range(0, 3).Select(_ => CreateSense()),
        ]);
        foreach (var device in writers) await Sync(newer, device);

        for (var step = 0; step < 60; step++)
        {
            if (step == 30) upgraded.WritesDescriptions = false;
            var device = random.GetItems(writers, 1)[0];
            await device.Fixture.DataModel.AddChange(device.ClientId, AsWrittenBy(device, RandomChange(step, await SensesOn(device))));
            // devices are apart most of the time, so many changes arrive late and older snapshots are replayed
            if (random.Next(5) == 0) await Sync(device, random.GetItems(writers, 1)[0]);
        }
        foreach (var device in writers) await Sync(newer, device);
        foreach (var device in _devices) await Sync(newer, device);

        var expected = await StoredSenses(lateJoiner);
        // without both kinds in the result the comparison proves nothing
        expected.SelectMany(s => s.Domains).Should().Contain(d => d.Contains(Description)).And.Contain(d => !d.Contains(Description));
        foreach (var device in _devices)
        {
            (await StoredSenses(device)).Should().BeEquivalentTo(expected, options => options.WithStrictOrdering(), device.Name);
            await device.Fixture.DataModel.RegenerateSnapshots();
            (await StoredSenses(device)).Should().BeEquivalentTo(expected, options => options.WithStrictOrdering(), $"{device.Name}, rebuilt");
        }


        SemanticDomain RandomDomain() => random.GetItems(domains, 1)[0];

        Guid RandomId()
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            return new Guid(bytes);
        }

        IChange CreateSense() => new CreateSenseChange(
            new Sense { Id = RandomId(), SemanticDomains = [RandomDomain()] }, random.GetItems(entryIds, 1)[0]);

        IChange RandomChange(int step, Guid[] senses)
        {
            Guid RandomSense() => random.GetItems(senses, 1)[0];
            if (senses.Length == 0) return CreateSense();
            // deleted while other devices still add it
            if (step == 40) return new DeleteChange<SemanticDomain>(domains[0].Id);
            return random.Next(12) switch
            {
                0 or 1 => CreateSense(),
                2 or 3 or 4 => new AddSemanticDomainChange(RandomDomain(), RandomSense()),
                5 or 6 => new ReplaceSemanticDomainChange(RandomDomain().Id, RandomDomain(), RandomSense()),
                7 or 8 => new RemoveSemanticDomainChange(RandomDomain().Id, RandomSense()),
                9 => new MoveSenseToEntryChange(RandomSense(), random.GetItems(entryIds, 1)[0], step),
                10 => new JsonPatchChange<Sense>(RandomSense(), new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], $"gloss {step}")),
                _ => new DeleteChange<Sense>(RandomSense()),
            };
        }
    }

    public static TheoryData<string> ChangesWithADomain() =>
        [nameof(CreateSenseChange), nameof(AddSemanticDomainChange), nameof(ReplaceSemanticDomainChange)];

    [Theory]
    [MemberData(nameof(ChangesWithADomain))]
    public async Task ADescriptionWrittenByAnOlderAppIsKept(string changeType)
    {
        // dropping it would leave this device with another sense than the older ones, for good
        var older = _devices[1];
        var domain = new SemanticDomain { Id = Guid.NewGuid(), Code = "1.1", Description = { ["en"] = new RichString(Description, "en") } };
        var entryId = Guid.NewGuid();
        var sense = new Sense { Id = Guid.NewGuid() };
        await older.Fixture.DataModel.AddChanges(older.ClientId,
        [
            new CreateSemanticDomainChange(domain),
            new CreateEntryChange(new Entry { Id = entryId, LexemeForm = { ["en"] = "entry" } }),
        ]);
        if (changeType != nameof(CreateSenseChange)) await older.Fixture.DataModel.AddChange(older.ClientId, new CreateSenseChange(sense, entryId));
        IChange change = changeType switch
        {
            nameof(CreateSenseChange) => new CreateSenseChange(new Sense { Id = sense.Id, SemanticDomains = [domain] }, entryId),
            nameof(AddSemanticDomainChange) => new AddSemanticDomainChange(domain, sense.Id),
            _ => new ReplaceSemanticDomainChange(Guid.NewGuid(), domain, sense.Id),
        };
        await older.Fixture.DataModel.AddChange(older.ClientId, AsWrittenBy(older, change));
        await Sync(older, _devices[0]);

        foreach (var device in _devices[..2])
        {
            (await StoredSenses(device)).Single().Domains.Should().Equal(JsonSerializer.Serialize(domain));
            await device.Fixture.DataModel.RegenerateSnapshots();
            (await StoredSenses(device)).Single().Domains.Should().Equal(JsonSerializer.Serialize(domain));
        }
    }

    private static IChange AsWrittenBy(Device device, IChange change)
    {
        if (!device.WritesDescriptions) return change;
        var options = device.Fixture.HarmonyConfig.JsonSerializerOptions;
        var json = JsonSerializer.SerializeToNode(change, options)!;
        IEnumerable<JsonNode?> written = change switch
        {
            CreateSenseChange => json[nameof(CreateSenseChange.SemanticDomains)]!.AsArray(),
            AddSemanticDomainChange or ReplaceSemanticDomainChange => new[] { json[nameof(AddSemanticDomainChange.SemanticDomain)] },
            _ => Array.Empty<JsonNode?>(),
        };
        foreach (var domain in written)
        {
            domain![nameof(SemanticDomain.Description)] =
                JsonSerializer.SerializeToNode(new RichMultiString { ["en"] = new RichString(Description, "en") }, options);
        }
        return json.Deserialize<IChange>(options)!;
    }

    private static async Task Sync(Device a, Device b)
    {
        if (a == b) return;
        await a.Fixture.DataModel.SyncWith(new OverJson(b.Fixture.DataModel, b.Fixture.HarmonyConfig.JsonSerializerOptions));
    }

    private static async Task<Guid[]> SensesOn(Device device)
    {
        await using var dbContext = await device.Fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        return await dbContext.Senses.OrderBy(s => s.Id).Select(s => s.Id).ToArrayAsync();
    }

    private sealed record StoredSense(Guid Id, Guid EntryId, bool Deleted, string Gloss, string[] Domains);

    /// <summary>The last snapshot of every sense, after checking that the table the app reads agrees with it</summary>
    private static async Task<StoredSense[]> StoredSenses(Device device)
    {
        await using var dbContext = await device.Fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var projected = (await dbContext.Senses.ToArrayAsync()).Select(ToStored).OrderBy(s => s.Id).ToArray();
        var ids = await ((ICrdtDbContext)dbContext).Snapshots.Where(s => s.TypeName == nameof(Sense)).Select(s => s.EntityId).Distinct().ToArrayAsync();
        var snapshots = new List<StoredSense>();
        foreach (var id in ids.Order())
        {
            snapshots.Add(ToStored((Sense)(await device.Fixture.DataModel.GetLatestSnapshotByObjectId(id)).Entity.DbObject));
        }
        projected.Should().BeEquivalentTo(snapshots.Where(s => !s.Deleted), options => options.WithStrictOrdering(), device.Name);
        return [..snapshots];
    }

    private static StoredSense ToStored(Sense sense) => new(sense.Id, sense.EntryId, sense.DeletedAt is not null, sense.Gloss["en"],
        [..sense.SemanticDomains.Select(domain => JsonSerializer.Serialize(domain))]);
}
