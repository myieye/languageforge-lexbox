using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using SystemTextJsonPatch;
using ComplexFormType = MiniLcm.Models.ComplexFormType;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Random edits of what is copied and of who holds the copies, on devices that are apart most of the time. Whatever
/// order the commits arrive in, every device has to derive the same copies, and they have to match their source.
/// </summary>
public class CopiedDataReplayTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.NewGuid();

    private readonly (Guid ClientId, MiniLcmApiFixture Fixture)[] _devices =
        [.. Enumerable.Range(0, 4).Select(_ => (Guid.NewGuid(), MiniLcmApiFixture.Create(seedWs: false, projectId: ProjectId)))];

    public async Task InitializeAsync()
    {
        foreach (var (_, fixture) in _devices) await fixture.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var (_, fixture) in _devices) await fixture.DisposeAsync();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task EveryDeviceDerivesTheSameCopies(int seed)
    {
        var random = new Random(seed);
        var writers = _devices[..3];
        Guid[] entries = Ids(5), senses = Ids(4), domains = Ids(2), publications = Ids(2), types = Ids(2), partsOfSpeech = Ids(2);
        List<Guid> links = [];
        await writers[0].Fixture.DataModel.AddChanges(writers[0].ClientId,
        [
            .. domains.Select(id => new CreateSemanticDomainChange(new SemanticDomain { Id = id, Name = Name("domain"), Code = "1" })),
            .. publications.Select(id => new CreatePublicationChange(id, Name("publication"))),
            .. types.Select(id => new CreateComplexFormType(id, Name("type"))),
            .. partsOfSpeech.Select(id => new CreatePartOfSpeechChange(id, Name("part of speech"))),
            .. entries.Select(id => new CreateEntryChange(new Entry { Id = id, LexemeForm = { ["en"] = "entry" } })),
            .. senses.Select(id => new CreateSenseChange(new Sense { Id = id }, Pick(entries))),
        ]);
        foreach (var writer in writers) await Sync(writers[0], writer);

        for (var step = 0; step < 90; step++)
        {
            var (clientId, fixture) = random.GetItems(writers, 1)[0];
            var changes = Enumerable.Range(0, random.Next(1, 3)).Select(_ => RandomChange(step)).ToArray();
            // a link can only be edited on a device that has it
            foreach (var change in changes)
            {
                if (await fixture.DataModel.GetLatest<object>(change.EntityId) is null && !change.SupportsNewEntity()) continue;
                await fixture.DataModel.AddChange(clientId, change);
            }
            if (random.Next(5) == 0) await Sync(random.GetItems(writers, 1)[0], random.GetItems(writers, 1)[0]);
        }
        foreach (var device in writers) await Sync(writers[0], device);
        foreach (var device in _devices) await Sync(writers[0], device);

        var expected = await State(_devices[^1]);
        AssertCopiesMatchTheirSources(expected);
        foreach (var device in _devices)
        {
            Json(await State(device)).Should().Equal(Json(expected));
            await device.Fixture.DataModel.RegenerateSnapshots();
            Json(await State(device)).Should().Equal(Json(expected), "a rebuild gives the same");
        }
        expected.OfType<ComplexFormComponent>().Should().Contain(l => l.DeletedAt == null && l.ComponentSenseId != null, "this has to prove something about such links");

        Guid Pick(IReadOnlyList<Guid> ids) => ids[random.Next(ids.Count)];
        MultiString Name(string name) => new() { ["en"] = $"{name} {random.Next(1000)}" };
        Guid[] Ids(int count) => [.. Enumerable.Range(0, count).Select(_ =>
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            return new Guid(bytes);
        })];
        IChange AddLink()
        {
            links.AddRange(Ids(1));
            return new AddEntryComponentChange(links[^1], links.Count, Pick(entries), Pick(entries), random.Next(4) == 0 ? null : Pick(senses));
        }

        IChange RandomChange(int step) => random.Next(20) switch
        {
            0 or 1 or 2 => new MoveSenseToEntryChange(Pick(senses), Pick(entries), step),
            3 or 4 or 5 or 6 => AddLink(),
            7 => links.Count == 0 ? AddLink() : new DeleteChange<ComplexFormComponent>(Pick(links)),
            8 => new JsonPatchChange<Entry>(Pick(entries), new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], $"word {step}")),
            9 => new JsonPatchChange<SemanticDomain>(Pick(domains), new JsonPatchDocument<SemanticDomain>().Replace(e => e.Name["en"], $"domain {step}")),
            10 => new JsonPatchChange<Publication>(Pick(publications), new JsonPatchDocument<Publication>().Replace(e => e.Name["en"], $"publication {step}")),
            11 => new JsonPatchChange<ComplexFormType>(Pick(types), new JsonPatchDocument<ComplexFormType>().Replace(e => e.Name["en"], $"type {step}")),
            12 => new JsonPatchChange<PartOfSpeech>(Pick(partsOfSpeech), new JsonPatchDocument<PartOfSpeech>().Replace(e => e.Name["en"], $"part of speech {step}")),
            13 => new AddSemanticDomainChange(new SemanticDomain { Id = Pick(domains), Code = "1", Name = Name("stale") }, Pick(senses)),
            14 => new AddPublicationChange(Pick(entries), new Publication { Id = Pick(publications), Name = Name("stale") }),
            15 => new AddComplexFormTypeChange(Pick(entries), new ComplexFormType { Id = Pick(types), Name = Name("stale") }),
            16 or 17 => new SetPartOfSpeechChange(Pick(senses), Pick(partsOfSpeech)),
            18 => step < 60 ? AddLink() : new DeleteChange<Entry>(entries[^1]),
            _ => step < 60 ? AddLink() : new DeleteChange<Publication>(publications[^1]),
        };
    }

    private static void AssertCopiesMatchTheirSources(IObjectWithId[] state)
    {
        var live = state.Where(o => o.DeletedAt is null).ToDictionary(o => o.Id);
        foreach (var entry in live.Values.OfType<Entry>())
        {
            entry.PublishIn.Should().OnlyContain(p => p.Name["en"] == ((Publication)live[p.Id]).Name["en"]);
            entry.ComplexFormTypes.Should().OnlyContain(t => t.Name["en"] == ((ComplexFormType)live[t.Id]).Name["en"]);
        }
        foreach (var sense in live.Values.OfType<Sense>())
        {
            sense.SemanticDomains.Should().OnlyContain(d => d.Name["en"] == ((SemanticDomain)live[d.Id]).Name["en"]);
            if (sense.PartOfSpeechId is { } id) sense.PartOfSpeech!.Name.Should().BeEquivalentTo(((PartOfSpeech)live[id]).Name);
        }
        var links = live.Values.OfType<ComplexFormComponent>().ToArray();
        foreach (var link in links)
        {
            if (link.ComponentSenseId is { } senseId) link.ComponentEntryId.Should().Be(((Sense)live[senseId]).EntryId);
            link.ComponentHeadword.Should().Be(((Entry)live[link.ComponentEntryId]).Headword());
            link.ComplexFormHeadword.Should().Be(((Entry)live[link.ComplexFormEntryId]).Headword());
        }
        links.Select(l => (l.ComplexFormEntryId, l.ComponentSenseId ?? l.ComponentEntryId)).Should().OnlyHaveUniqueItems();
    }

    private static string[] Json(IObjectWithId[] state) => [.. state.Select(o => JsonSerializer.Serialize(o, o.GetType()))];

    private static async Task Sync((Guid, MiniLcmApiFixture Fixture) a, (Guid, MiniLcmApiFixture Fixture) b)
    {
        if (a == b) return;
        await a.Fixture.DataModel.SyncWith(b.Fixture.DataModel);
    }

    /// <summary>the newest snapshot of every entity, after checking that the table of links agrees</summary>
    private static async Task<IObjectWithId[]> State((Guid, MiniLcmApiFixture Fixture) device)
    {
        await using var dbContext = await device.Fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var ids = await ((ICrdtDbContext)dbContext).Snapshots.Select(s => s.EntityId).Distinct().ToArrayAsync();
        var state = new List<IObjectWithId>();
        foreach (var id in ids.Order())
        {
            if ((await device.Fixture.DataModel.GetLatestSnapshotByObjectId(id)).Entity.DbObject is IObjectWithId entity) state.Add(entity);
        }
        var rows = await dbContext.Set<ComplexFormComponent>().AsNoTracking().ToArrayAsync();
        rows.Select(c => (c.Id, c.ComponentEntryId)).Should().BeEquivalentTo(
            state.OfType<ComplexFormComponent>().Where(c => c.DeletedAt is null).Select(c => (c.Id, c.ComponentEntryId)));
        return [.. state];
    }
}
