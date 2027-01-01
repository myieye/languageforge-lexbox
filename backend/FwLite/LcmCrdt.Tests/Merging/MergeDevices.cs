using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Merging;
using LcmCrdt.Tests.Utils;
using LinqToDB.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Merging;

/// <summary>Two people's devices and a server, whose clocks the tests set. Shared by all tests of a class, so each makes its own words.</summary>
public class MergeDevices : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(1);
    private long _tick;
    private int _uses;

    public Device Ann { get; private set; } = null!;
    public Device Ben { get; private set; } = null!;
    public Device Server { get; private set; } = null!;
    public Device[] All => [Ann, Ben, Server];

    protected virtual void ConfigureServices(IServiceCollection services) { }

    public async Task InitializeAsync()
    {
        var server = MiniLcmApiFixture.Create(configureServices: ConfigureServices);
        await server.InitializeAsync();
        var projectId = server.GetService<CurrentProjectService>().ProjectData.Id;
        Server = new Device(server);
        Ann = new Device(await Create(projectId));
        Ben = new Device(await Create(projectId));
        await SyncAll();
    }

    private async Task<MiniLcmApiFixture> Create(Guid projectId)
    {
        var fixture = MiniLcmApiFixture.Create(seedWs: false, projectId: projectId, configureServices: ConfigureServices);
        await fixture.InitializeAsync();
        return fixture;
    }

    /// <summary>
    /// Every check replays the whole history, so without new devices now and then each test takes longer than the one before.
    /// For tests that make all their own words first.
    /// </summary>
    public async Task RenewWhenLong()
    {
        if (++_uses % 10 != 0) return;
        await DisposeAsync();
        await InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var device in All) await device.Fixture.DisposeAsync();
    }

    /// <summary>Later than every commit so far</summary>
    public DateTimeOffset Now() => Start.AddSeconds(++_tick);

    public async Task SyncAll(bool annFirst = true)
    {
        Device[] order = annFirst ? [Ann, Ben, Ann] : [Ben, Ann, Ben];
        foreach (var device in order) await device.SyncWith(Server);
    }

    /// <summary>Every device has the same, and still has it after replaying everything</summary>
    public async Task<string> ShouldAgree(Func<Device, Task<string>> read)
    {
        var expected = await read(Ann);
        (await read(Ben)).Should().Be(expected);
        (await read(Server)).Should().Be(expected);
        await Server.Fixture.DataModel.RegenerateSnapshots();
        (await read(Server)).Should().Be(expected, "replaying everything changes nothing");
        return expected;
    }

    public class Device(MiniLcmApiFixture fixture)
    {
        public MiniLcmApiFixture Fixture { get; } = fixture;
        /// <summary>The latest commit this device has seen in the tests that simulate clocks</summary>
        public DateTimeOffset LastSeen { get; set; } = Start;

        public Task Commit(DateTimeOffset time, params IChange[] changes) => Commit(new HybridDateTime(time, 0), changes);

        public async Task Commit(HybridDateTime time, params IChange[] changes)
        {
            var commit = SyncedCommit.Create(time, changes);
            var version = Fixture.HarmonyConfig.ModelVersionBuilder.Versions[^1].Number;
            foreach (var change in commit.ChangeEntities) change.AuthoredModelVersion = version;
            await ((ISyncable)Fixture.DataModel).AddRangeFromSync([commit]);
        }

        public Task SyncWith(Device other) => Fixture.DataModel.SyncWith(other.Fixture.DataModel);

        /// <summary>The object, also when it is deleted</summary>
        public async Task<IObjectWithId?> Latest(Guid id) => await Fixture.DataModel.GetLatest<IObjectWithId>(id);

        /// <summary>All that is stored for it, as JSON</summary>
        public async Task<string> Stored(Guid id) => JsonSerializer.Serialize<object?>(await Latest(id), Fixture.HarmonyConfig.JsonSerializerOptions);

        public async Task<Words> Words()
        {
            var db = Fixture.DbContext;
            db.ChangeTracker.Clear();
            return new Words(
                await db.Entries.AsNoTracking().ToArrayAsync(),
                await db.Senses.AsNoTracking().ToArrayAsync(),
                await db.ExampleSentences.AsNoTracking().ToArrayAsync(),
                await db.ComplexFormComponents.AsNoTracking().ToArrayAsync(),
                await db.Variants.ToLinqToDB().ToArrayAsyncLinqToDB(),
                await db.CommentThreads.AsNoTracking().ToArrayAsync()) 
            {
                // Only read when a merge is written, away from the test's own thread
                MergedHere = id => Task.Run(() => EntryMerge.AllMergedInto(Fixture.DataModel, [id])).GetAwaiter().GetResult()
            };
        }
    }
}

/// <summary>What a device shows, from its tables</summary>
public record Words(
    Entry[] Entries,
    Sense[] Senses,
    ExampleSentence[] Examples,
    ComplexFormComponent[] Components,
    Variant[] Variants,
    CommentThread[] Threads)
{
    /// <summary>What is merged into an entry or sense, directly or through others, as the device knows it. Not in the tables</summary>
    public Func<Guid, Guid[]> MergedHere { get; init; } = _ => [];

    /// <summary>
    /// For example <c>A#t(a1:e+p) B() B>A B~a1</c>: word A has comment t and meaning a1 with an example and a picture,
    /// B is a complex form of A and a variant of a1. Publications, complex form types and semantic domains look like <c>[a word's] a1[a meaning's]</c>
    /// </summary>
    public string Show(IReadOnlyDictionary<Guid, string> names)
    {
        var entries = Entries.Where(e => names.ContainsKey(e.Id)).OrderBy(e => names[e.Id], StringComparer.Ordinal);
        // FieldWorks refuses a second object with the same id, so one picture in two meanings would stop the sync with it
        Senses.Where(s => names.ContainsKey(s.Id)).SelectMany(s => s.Pictures.Select(p => names[p.Id]))
            .Should().OnlyHaveUniqueItems("a picture is in one meaning");
        return string.Join(' ', [
            .. entries.Select(e => $"{names[e.Id]}{Set([.. e.PublishIn, .. e.ComplexFormTypes])}{Comments(e.Id)}({string.Join(' ', Named(Senses.Where(s => s.EntryId == e.Id), s => s.Id).Select(ShowSense))})"),
            .. Components.Where(c => names.ContainsKey(c.ComplexFormEntryId))
                .Select(c => $"{names[c.ComplexFormEntryId]}>{End(c.ComponentEntryId, c.ComponentSenseId)}").Order(StringComparer.Ordinal),
            .. Variants.Where(v => names.ContainsKey(v.VariantEntryId))
                .Select(v => $"{names[v.VariantEntryId]}~{End(v.MainEntryId, v.MainSenseId)}").Order(StringComparer.Ordinal),
        ]);

        IEnumerable<T> Named<T>(IEnumerable<T> items, Func<T, Guid> id) => items.OrderBy(i => names[id(i)], StringComparer.Ordinal);
        string Comments(Guid id) => string.Concat(Named(Threads.Where(t => t.SubjectId == id), t => t.Id).Select(t => "#" + names[t.Id]));
        string Set(IEnumerable<IObjectWithId> items) => items.Any() ? $"[{string.Join(' ', Named(items, i => i.Id).Select(i => names[i.Id]))}]" : "";
        string ShowSense(Sense s) => names[s.Id] + Set(s.SemanticDomains) + Comments(s.Id)
            + string.Concat(Named(Examples.Where(e => e.SenseId == s.Id), e => e.Id).Select(e => ":" + names[e.Id]))
            + string.Concat(Named(s.Pictures, p => p.Id).Select(p => "+" + names[p.Id]));
        string End(Guid entryId, Guid? senseId)
        {
            if (senseId is null) return names[entryId];
            // A link to a sense always names the entry the sense is in
            return Senses.Single(s => s.Id == senseId).EntryId == entryId ? names[senseId.Value] : $"{names[senseId.Value]}(in {names[entryId]})";
        }
    }
}
