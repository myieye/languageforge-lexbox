using System.Text.Json;
using System.Text.Json.Nodes;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.FullTextSearch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Db;
using SystemTextJsonPatch;
using ComplexFormType = MiniLcm.Models.ComplexFormType;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// Random histories with everything a copy depends on: sources and holders are edited, deleted and created again,
/// senses move, links come and go. Three devices write and rarely sync, two only read and sync at random moments, and a
/// last one downloads everything at once. Every device must end with the same snapshots, a rebuild must change
/// nothing, each table must hold what the snapshots say, the search table must be up to date, and every copy must match
/// its source.
/// </summary>
/// <remarks>
/// Set <c>COPIED_DATA_HISTORY_SEEDS</c> to <c>first-last</c> and <c>COPIED_DATA_HISTORY_STEPS</c> for a long run.
/// </remarks>
public class CopiedDataRandomHistoryTests
{
    private sealed record Device(Guid ClientId, MiniLcmApiFixture Fixture);

    [Fact]
    public async Task EveryDeviceAgreesWithEveryOtherWithARebuildAndWithItsTables()
    {
        var seeds = (Environment.GetEnvironmentVariable("COPIED_DATA_HISTORY_SEEDS") ?? "1-3").Split('-').Select(int.Parse).ToArray();
        var steps = int.Parse(Environment.GetEnvironmentVariable("COPIED_DATA_HISTORY_STEPS") ?? "70");
        for (var seed = seeds[0]; seed <= seeds[^1]; seed++)
        {
            try
            {
                await RunHistory(seed, steps);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"seed {seed} with {steps} steps failed: {e.Message}", e);
            }
        }
    }

    /// <summary>The lookups that name the types find what going through everything does, whatever is stored by then</summary>
    [Fact]
    public async Task LookingAmongAFewTypesFindsWhatLookingAmongAllDoes()
    {
        var control = new LookupControl();
        await RunHistory(4, 20, control.Register);
        control.ShouldHaveComparedLinks();
    }

    private static async Task RunHistory(int seed, int steps, Action<IServiceCollection>? configureServices = null)
    {
        var random = new Random(seed);
        var projectId = Guid.NewGuid();
        Device[] devices = [.. Enumerable.Range(0, 6).Select(_ => new Device(Guid.NewGuid(), MiniLcmApiFixture.Create(seedWs: false, projectId: projectId, configureServices: configureServices)))];
        foreach (var device in devices) await device.Fixture.InitializeAsync();
        try
        {
            Device[] writers = devices[..3], readers = devices[3..5];
            var lateDownload = devices[5];
            Guid[] entries = Ids(6), senses = Ids(6), domains = Ids(3), publications = Ids(2), types = Ids(2), partsOfSpeech = Ids(2);
            var variantTypes = Ids(2);
            List<Guid> links = [];
            List<Guid> variants = [];
            await writers[0].Fixture.DataModel.AddChanges(writers[0].ClientId,
            [
                new CreateWritingSystemChange(EnglishWritingSystem(WritingSystemType.Vernacular), Ids(1)[0], 1),
                new CreateWritingSystemChange(EnglishWritingSystem(WritingSystemType.Analysis), Ids(1)[0], 1),
                .. domains.Select(CreateDomain),
                .. publications.Select(id => new CreatePublicationChange(id, Name("publication"))),
                .. types.Select(id => new CreateComplexFormType(id, Name("type"))),
                .. partsOfSpeech.Select(id => new CreatePartOfSpeechChange(id, Name("part of speech"))),
                .. variantTypes.Select(id => new CreateVariantTypeChange(id, Name("variant type"))),
                .. entries.Select(CreateEntry),
                .. senses.Select(CreateSense),
            ]);
            foreach (var writer in writers) await Sync(writers[0], writer);

            for (var step = 0; step < steps; step++)
            {
                var writer = Pick(writers);
                var changes = Enumerable.Range(0, random.Next(1, 4)).Select(_ => RandomChange(step)).ToList();
                // an edit is only written by a device that has the entity, as in the app
                List<IChange> known = [];
                foreach (var change in changes)
                {
                    if (!change.SupportsNewEntity() && await writer.Fixture.DataModel.GetLatest<object>(change.EntityId) is null) continue;
                    known.Add(change);
                }
                if (known.Count == 0) continue;
                // one commit with several changes, or one each
                if (random.Next(2) == 0) await writer.Fixture.DataModel.AddChanges(writer.ClientId, known);
                else foreach (var change in known) await writer.Fixture.DataModel.AddChange(writer.ClientId, change);

                if (random.Next(10) == 0) await RestoreEntry(writer, Pick(entries));
                if (random.Next(6) == 0) await Sync(Pick(writers), Pick(writers));
                if (random.Next(4) == 0) await Sync(Pick(readers), Pick(devices[..5]));
            }

            foreach (var device in devices[..5]) await Sync(writers[0], device);
            foreach (var device in devices) await Sync(writers[0], device);

            var expected = await State(devices[0]);
            AssertCopiesMatchTheirSources(expected);
            foreach (var device in devices)
            {
                var name = $"device {Array.IndexOf(devices, device)}";
                Json(await State(device)).Should().Equal(Json(expected), name);
                await AssertTablesMatchSnapshots(device, name);
                var searchRecords = await SearchRecords(device);
                await device.Fixture.DataModel.RegenerateSnapshots();
                Json(await State(device)).Should().Equal(Json(expected), $"a rebuild gives the same on {name}");
                await AssertTablesMatchSnapshots(device, $"{name} after a rebuild");
                // the rebuild makes the whole search table again
                searchRecords.Should().Equal(await SearchRecords(device), $"what is searched was up to date on {name}");
            }
            _ = lateDownload;

            // clears the deletion, as restoring an entry does
            static async Task RestoreEntry(Device device, Guid entryId)
            {
                var state = await State(device);
                if (state.All(o => o.Id != entryId || o.DeletedAt is null)) return;
                await device.Fixture.DataModel.AddChanges(device.ClientId,
                [
                    new JsonPatchChange<Entry>(entryId, new JsonPatchDocument<Entry>().Replace(e => e.DeletedAt, null)),
                    .. state.OfType<Sense>().Where(s => s.EntryId == entryId && s.DeletedAt is not null).Select(s =>
                        new JsonPatchChange<Sense>(s.Id, new JsonPatchDocument<Sense>().Replace(e => e.DeletedAt, null).Replace(e => e.EntryId, entryId))),
                ]);
            }

            T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];
            MultiString Name(string name) => new() { ["en"] = $"{name} {random.Next(1000)}" };
            Guid[] Ids(int count) => [.. Enumerable.Range(0, count).Select(_ =>
            {
                var bytes = new byte[16];
                random.NextBytes(bytes);
                return new Guid(bytes);
            })];
            IChange CreateDomain(Guid id) => new CreateSemanticDomainChange(new SemanticDomain { Id = id, Name = Name("domain"), Code = "1" });
            IChange CreateEntry(Guid id) => new CreateEntryChange(new Entry { Id = id, LexemeForm = { ["en"] = $"entry {random.Next(1000)}" } });
            IChange CreateSense(Guid id) => new CreateSenseChange(new Sense
            {
                Id = id,
                PartOfSpeechId = random.Next(2) == 0 ? Pick(partsOfSpeech) : null,
                SemanticDomains = random.Next(2) == 0 ? [] : [new SemanticDomain { Id = Pick(domains), Code = "1", Name = Name("stale") }],
            }, Pick(entries));
            IChange AddLink()
            {
                links.AddRange(Ids(1));
                return new AddEntryComponentChange(links[^1], links.Count, Pick(entries), Pick(entries), random.Next(4) == 0 ? null : Pick(senses));
            }

            IChange AddVariant()
            {
                variants.AddRange(Ids(1));
                return new AddVariantChange(variants[^1], Pick(entries), Pick(entries), random.Next(4) == 0 ? null : Pick(senses),
                    random.Next(2) == 0 ? [] : [new VariantTypeRef { Id = Pick(variantTypes) }]);
            }

            IChange RandomChange(int step) => random.Next(45) switch
            {
                37 or 38 or 39 or 40 => AddVariant(),
                41 => variants.Count == 0 ? AddVariant() : new DeleteChange<Variant>(Pick(variants)),
                42 => variants.Count == 0 ? AddVariant() : new AddVariantTypeChange(Pick(variants), Pick(variantTypes)),
                43 => variants.Count == 0 ? AddVariant() : new RemoveVariantTypeChange(Pick(variants), Pick(variantTypes)),
                44 => random.Next(2) == 0
                    ? new DeleteChange<VariantType>(Pick(variantTypes))
                    : new CreateVariantTypeChange(Pick(variantTypes), Name("variant type")),
                0 or 1 or 2 or 3 => new MoveSenseToEntryChange(Pick(senses), Pick(entries), step),
                4 or 5 or 6 or 7 or 8 or 9 => AddLink(),
                10 or 11 => links.Count == 0 ? AddLink() : new DeleteChange<ComplexFormComponent>(Pick(links)),
                12 or 13 => new JsonPatchChange<Entry>(Pick(entries), new JsonPatchDocument<Entry>().Replace(e => e.LexemeForm["en"], $"word {step}")),
                14 => new JsonPatchChange<SemanticDomain>(Pick(domains), new JsonPatchDocument<SemanticDomain>().Replace(e => e.Name["en"], $"domain {step}")),
                15 => new JsonPatchChange<Publication>(Pick(publications), new JsonPatchDocument<Publication>().Replace(e => e.Name["en"], $"publication {step}")),
                16 => new JsonPatchChange<ComplexFormType>(Pick(types), new JsonPatchDocument<ComplexFormType>().Replace(e => e.Name["en"], $"type {step}")),
                17 => new JsonPatchChange<PartOfSpeech>(Pick(partsOfSpeech), new JsonPatchDocument<PartOfSpeech>().Replace(e => e.Name["en"], $"part of speech {step}")),
                18 => new AddSemanticDomainChange(new SemanticDomain { Id = Pick(domains), Code = "1", Name = Name("stale") }, Pick(senses)),
                19 => new AddPublicationChange(Pick(entries), new Publication { Id = Pick(publications), Name = Name("stale") }),
                20 => new AddComplexFormTypeChange(Pick(entries), new ComplexFormType { Id = Pick(types), Name = Name("stale") }),
                21 => new SetPartOfSpeechChange(Pick(senses), random.Next(4) == 0 ? null : Pick(partsOfSpeech)),
                22 => new RemoveSemanticDomainChange(Pick(domains), Pick(senses)),
                23 => new ReplaceSemanticDomainChange(Pick(domains), new SemanticDomain { Id = Pick(domains), Code = "1", Name = Name("stale") }, Pick(senses)),
                24 => new ReplacePublicationChange(Pick(entries), new Publication { Id = Pick(publications), Name = Name("stale") }, Pick(publications)),
                25 => random.Next(2) == 0
                    ? new RemovePublicationChange(Pick(entries), Pick(publications))
                    : new RemoveComplexFormTypeChange(Pick(entries), Pick(types)),
                // deletes, and creates that bring the same id back
                26 => new DeleteChange<Sense>(Pick(senses)),
                27 => CreateSense(Pick(senses)),
                28 => new DeleteChange<Entry>(Pick(entries)),
                29 => CreateEntry(Pick(entries)),
                30 => random.Next(2) == 0 ? new DeleteChange<SemanticDomain>(Pick(domains)) : CreateDomain(Pick(domains)),
                31 => random.Next(2) == 0
                    ? new DeleteChange<PartOfSpeech>(Pick(partsOfSpeech))
                    : new CreatePartOfSpeechChange(Pick(partsOfSpeech), Name("part of speech")),
                32 => random.Next(2) == 0
                    ? new DeleteChange<Publication>(Pick(publications))
                    : new CreatePublicationChange(Pick(publications), Name("publication")),
                33 => new JsonPatchChange<Sense>(Pick(senses), random.Next(2) == 0
                    ? new JsonPatchDocument<Sense>().Replace(s => s.Gloss["en"], $"gloss {step}")
                    : new JsonPatchDocument<Sense>().Replace(s => s.Definition["en"], new RichString($"definition {step}", "en"))),
                34 => new JsonPatchChange<Entry>(Pick(entries), new JsonPatchDocument<Entry>().Replace(e => e.CitationForm["en"], $"citation {step}")),
                35 => new JsonPatchChange<Entry>(Pick(entries), new JsonPatchDocument<Entry>().Replace(e => e.MorphType, Pick([MorphTypeKind.Stem, MorphTypeKind.Suffix]))),
                _ => random.Next(2) == 0
                    ? new DeleteChange<ComplexFormType>(Pick(types))
                    : new CreateComplexFormType(Pick(types), Name("type")),
            };
        }
        finally
        {
            foreach (var device in devices) await device.Fixture.DisposeAsync();
        }
    }

    private static WritingSystem EnglishWritingSystem(WritingSystemType type) => new()
    {
        Id = Guid.Empty, WsId = "en", Name = "English", Abbreviation = "en", Font = "Arial", Type = type
    };

    /// <summary>one line per search record; the order of an entry's senses in it isn't fixed</summary>
    private static async Task<string[]> SearchRecords(Device device)
    {
        await using var dbContext = await device.Fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var records = await dbContext.Set<EntrySearchRecord>().AsNoTracking().ToArrayAsync();
        return [.. records.OrderBy(r => r.Id).Select(r => $"{r.Id} {r.Headword}|{r.LexemeForm}|{r.CitationForm}|{Sorted(r.Gloss)}|{Sorted(r.Definition)}")];

        static string Sorted(string words) => string.Join(' ', words.Split([' ', '\n']).Order());
    }

    private static void AssertCopiesMatchTheirSources(IObjectWithId[] state)
    {
        var live = state.Where(o => o.DeletedAt is null).ToDictionary(o => o.Id);
        foreach (var entry in live.Values.OfType<Entry>())
        {
            foreach (var copy in entry.PublishIn) Same(copy, live.GetValueOrDefault(copy.Id), $"publication on entry {entry.Id}");
            foreach (var copy in entry.ComplexFormTypes) Same(copy, live.GetValueOrDefault(copy.Id), $"complex form type on entry {entry.Id}");
        }

        foreach (var sense in live.Values.OfType<Sense>())
        {
            live.Should().ContainKey(sense.EntryId, $"sense {sense.Id} is live, so its entry is");
            foreach (var copy in sense.SemanticDomains)
            {
                Same(copy, (live.GetValueOrDefault(copy.Id) as SemanticDomain)?.ToReference(), $"semantic domain on sense {sense.Id}");
            }

            if (sense.PartOfSpeechId is { } id) Same(sense.PartOfSpeech, live.GetValueOrDefault(id), $"part of speech of sense {sense.Id}");
            else sense.PartOfSpeech.Should().BeNull();
        }

        var links = live.Values.OfType<ComplexFormComponent>().ToArray();
        foreach (var link in links)
        {
            live.Should().ContainKey(link.ComplexFormEntryId).And.ContainKey(link.ComponentEntryId);
            if (link.ComponentSenseId is { } senseId)
            {
                live.Should().ContainKey(senseId, $"link {link.Id} is live, so its sense is");
                link.ComponentEntryId.Should().Be(((Sense)live[senseId]).EntryId, $"link {link.Id} follows its sense");
            }
            else
            {
                link.ComponentEntryId.Should().NotBe(link.ComplexFormEntryId);
            }

            link.ComponentHeadword.Should().Be(((Entry)live[link.ComponentEntryId]).Headword());
            link.ComplexFormHeadword.Should().Be(((Entry)live[link.ComplexFormEntryId]).Headword());
        }

        links.Select(l => (l.ComplexFormEntryId, l.ComponentSenseId ?? l.ComponentEntryId)).Should().OnlyHaveUniqueItems();

        var variants = live.Values.OfType<Variant>().ToArray();
        foreach (var variant in variants)
        {
            live.Should().ContainKey(variant.VariantEntryId).And.ContainKey(variant.MainEntryId);
            if (variant.MainSenseId is { } senseId)
                variant.MainEntryId.Should().Be(((Sense)live[senseId]).EntryId, $"variant {variant.Id} follows its sense");
            else
                variant.MainEntryId.Should().NotBe(variant.VariantEntryId);
            variant.MainHeadword.Should().Be(((Entry)live[variant.MainEntryId]).Headword());
            variant.VariantHeadword.Should().Be(((Entry)live[variant.VariantEntryId]).Headword());
            foreach (var type in variant.Types) live.Should().ContainKey(type.Id);
            variant.Types.Select(t => t.Id).Should().OnlyHaveUniqueItems();
        }

        variants.Select(v => v.Ends()).Should().OnlyHaveUniqueItems();

        static void Same(object? copy, object? source, string what)
        {
            source.Should().NotBeNull($"the {what} is a copy of something that is live");
            JsonSerializer.Serialize(copy, copy!.GetType()).Should().Be(JsonSerializer.Serialize(source, source!.GetType()), what);
        }
    }

    private static string[] Json(IObjectWithId[] state) => [.. state.Select(o => JsonSerializer.Serialize(o, o.GetType()))];

    private static async Task Sync(Device a, Device b)
    {
        if (a == b) return;
        await a.Fixture.DataModel.SyncWith(b.Fixture.DataModel);
    }

    /// <summary>the newest snapshot of every entity</summary>
    private static async Task<IObjectWithId[]> State(Device device)
    {
        await using var dbContext = await device.Fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var ids = await ((ICrdtDbContext)dbContext).Snapshots.Select(s => s.EntityId).Distinct().ToArrayAsync();
        var state = new List<IObjectWithId>();
        foreach (var id in ids.Order())
        {
            if ((await device.Fixture.DataModel.GetLatestSnapshotByObjectId(id)).Entity.DbObject is IObjectWithId entity) state.Add(entity);
        }

        return [.. state];
    }

    /// <summary>each table has one row per live entity, holding what the entity's newest snapshot holds</summary>
    private static async Task AssertTablesMatchSnapshots(Device device, string name)
    {
        var state = await State(device);
        await using var dbContext = await device.Fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await Check<Entry>();
        // the row joins the part of speech itself, the snapshot holds a copy
        await Check<Sense>(senses => senses.Include(s => s.PartOfSpeech));
        await Check<ComplexFormComponent>();
        await Check<SemanticDomain>();
        await Check<PartOfSpeech>();
        await Check<Publication>();
        await Check<ComplexFormType>();
        await Check<Variant>();
        await Check<VariantType>();

        async Task Check<T>(Func<IQueryable<T>, IQueryable<T>>? include = null) where T : class, IObjectWithId
        {
            var rows = await (include ?? (q => q))(dbContext.Set<T>().AsNoTracking()).ToArrayAsync();
            var snapshots = state.OfType<T>().Where(o => o.DeletedAt is null).ToArray();
            rows.OrderBy(r => r.Id).Select(Comparable).Should().Equal(snapshots.OrderBy(s => s.Id).Select(Comparable), $"{typeof(T).Name} rows on {name}");
        }

        static string Comparable<T>(T entity)
        {
            var node = JsonSerializer.SerializeToNode(entity)!.AsObject();
            // only kept in snapshots
            node.Remove(nameof(ComplexFormComponent.FollowedSenseFrom));
            return node.ToJsonString();
        }
    }
}
