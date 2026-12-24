using System.Reflection;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using FluentValidation;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Tests;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

[Trait("Category", "Integration")]
public class VariantHistoryTests(ITestOutputHelper output)
{
    private static int Env(string name, int value) => int.TryParse(Environment.GetEnvironmentVariable(name), out var v) ? v : value;

    [Fact]
    public async Task Histories()
    {
        var log = Environment.GetEnvironmentVariable("HIST_LOG") ?? "/tmp/run/risk4/log.txt";
        var (from, count, steps, shrink) = (Env("HIST_FROM", 1), Env("HIST_COUNT", 3), Env("HIST_STEPS", 60), Env("HIST_SHRINK", 1) == 1);
        var disabled = (Environment.GetEnvironmentVariable("HIST_OFF") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<Op>).ToHashSet();
        var failed = 0;
        for (var seed = from; seed < from + count; seed++)
        {
            var wild = Environment.GetEnvironmentVariable("HIST_WILD") is { } w ? w == "1" : seed % 3 == 0;
            var small = Environment.GetEnvironmentVariable("HIST_SMALL") is { } sm ? sm == "1" : seed % 2 == 0;
            var history = VariantHistory.Generate(seed, steps, wild, disabled);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var result = await VariantHistory.Run(history, wild, small);
            File.AppendAllText(log, $"seed {seed} {(wild ? "wild" : "strict")} {watch.ElapsedMilliseconds} ms: {result.Error?.Split('\n')[0] ?? "ok " + result.Stats}\n");
            if (failed > 0 && Env("HIST_STOP", 0) == 1) break;
            if (result.Error is null) continue;
            failed++;
            var kind = VariantHistory.Kind(result.Error);
            if (shrink)
            {
                var budget = 60;
                for (var size = history.Length / 2; size >= 1 && budget > 0; size = size == 1 ? 0 : (size + 1) / 2)
                {
                    for (var i = 0; i < history.Length && budget > 0;)
                    {
                        var smaller = history.Where((_, j) => j < i || j >= i + size).ToArray();
                        budget--;
                        var r = await VariantHistory.Run(smaller, wild, small);
                        if (r.Error is not null && VariantHistory.Kind(r.Error) == kind) (history, result) = (smaller, r);
                        else i += size;
                    }
                }
            }
            File.AppendAllText(log, $"--- seed {seed} {(wild ? "wild" : "strict")}\n{string.Join('\n', result.Steps)}\n=> {result.Error}\n---\n");
        }
        output.WriteLine(failed + " failed");
        failed.Should().Be(0);
    }
}

public enum Op
{
    AddLink, AddComponent, RemoveLink, RemoveComponent, AddType, RemoveType, MoveType, EditLink, MoveSense, MoveComponent,
    DeleteSense, DeleteEntry, CreateEntry, EditSense, UpdateEntry, CreateType, RenameType, DeleteType,
    MergeEntries, MergeSenses, RawRef, RawHide, OldAppMoveSense, Clash, Restore, DeviceSync, FwSync, InterruptedSync,
}

public record struct Step(int Actor, Op Op, int A, int B, int C, int D);

public sealed class VariantHistory
{
    public record Result(string? Error, List<string> Steps, string Stats);

    public static Step[] Generate(int seed, int count, bool wild, HashSet<Op> disabled)
    {
        var random = new Random(seed);
        (Op Op, int Weight)[] weights = [
            (Op.AddLink, 14), (Op.AddComponent, 9), (Op.RemoveLink, 4), (Op.RemoveComponent, 3), (Op.AddType, 7), (Op.RemoveType, 3), (Op.MoveType, 3),
            (Op.EditLink, 7), (Op.MoveSense, 12), (Op.MoveComponent, 3), (Op.DeleteSense, 2), (Op.DeleteEntry, 2), (Op.CreateEntry, 3), (Op.EditSense, 3),
            (Op.UpdateEntry, 5), (Op.CreateType, 2), (Op.RenameType, 2), (Op.DeleteType, 2), (Op.MergeEntries, 3), (Op.MergeSenses, 2),
            (Op.RawRef, 4), (Op.RawHide, 1), (Op.OldAppMoveSense, 3), (Op.Clash, 4), (Op.Restore, 3), (Op.DeviceSync, 12), (Op.FwSync, 8), (Op.InterruptedSync, seed % 4 == 0 ? 3 : 0)];
        // every seed has its own favourites
        weights = [.. weights.Where(w => !disabled.Contains(w.Op)).Select(w => (w.Op, w.Weight * new[] { 0, 1, 2, 3, 6 }[random.Next(5)]))];
        var total = weights.Sum(w => w.Weight);
        return [.. Enumerable.Range(0, count).Select(_ =>
        {
            var pick = random.Next(total);
            var op = weights.First(w => (pick -= w.Weight) < 0).Op;
            return new Step(random.Next(4), op, random.Next(1 << 20), random.Next(1 << 20), random.Next(1 << 20), random.Next(1 << 20));
        })];
    }

    /// <summary>so that shrinking keeps the same fault</summary>
    public static string Kind(string error)
    {
        var first = error.Split('\n')[0];
        return new string([.. first.TakeWhile(c => c != ':')]);
    }

    public static async Task<Result> Run(Step[] steps, bool wild, bool small)
    {
        var history = new VariantHistory(wild, small);
        string? error = null;
        try
        {
            await history.Start();
            for (var i = 0; i < steps.Length; i++)
            {
                history._step = i;
                await history.Do(steps[i]);
            }
            await history.Finish();
        }
        catch (HistoryException e)
        {
            error = e.Message;
        }
        catch (Exception e)
        {
            var inner = e;
            while (inner.InnerException is not null) inner = inner.InnerException;
            error = $"{inner.GetType().Name} at {inner.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains(".cs"))?.Trim().Split(" in ")[0]}: {inner.Message}\n{e}";
        }
        finally
        {
            await history.Stop();
        }
        return new Result(error, history._log, history._stats);
    }

    private class HistoryException(string message) : Exception(message);

    private readonly bool _wild;
    private readonly bool _small; // few entries, so that more happens to each link
    private readonly List<string> _log = [];
    private string _stats = "";
    private int _step;
    private SyncFixture _fixture = null!;
    private MiniLcmApiFixture[] _devices = null!;
    private DataModel _hub = null!;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private bool _interrupted;

    private readonly Dictionary<Guid, string> _names = [];
    private readonly List<Guid> _variantPool = [];
    private readonly List<Guid> _mainPool = [];
    private readonly Dictionary<Guid, Entry> _deleted = [];
    private readonly Dictionary<Guid, VariantType> _deletedTypes = [];

    // What nobody took away must be there in the end. By actor, FieldWorks is 0
    private record Edit(int Actor, int Step, string Value);
    private readonly Dictionary<(Guid, Guid), List<int>> _added = [], _addedComponents = [];
    private readonly HashSet<(Guid, Guid)> _removed = [], _removedComponents = [];
    private readonly HashSet<(Guid, Guid)> _explicitlyRemoved = [];
    private readonly HashSet<Guid> _mergedAway = [], _deletedByHand = [];
    private readonly HashSet<Guid> _gone = []; // entries and senses that were deleted or merged at some time
    private readonly Dictionary<(Guid, Guid), List<Edit>> _comments = [], _hides = [];
    private readonly Dictionary<(Guid, Guid, Guid), List<int>> _typeAdds = [], _typeRemoves = [];
    private readonly HashSet<Guid> _goneTypes = [];
    private readonly Dictionary<Guid, List<Edit>> _glosses = [], _typeNames = [];
    private readonly Dictionary<Guid, List<(int Actor, Guid Entry)>> _senseEntries = [];
    private readonly Dictionary<Guid, (Guid Entry, Guid[] Targets, int Hide, Guid[] Types)> _rawRefs = [];
    private readonly HashSet<(Guid, Guid)> _touched = []; // links with any edit
    private readonly Dictionary<Guid, Guid> _typeParents = [];

    private static readonly Guid Free = LexEntryTypeTags.kguidLexTypFreeVar;
    private static readonly Guid Irregular = LexEntryTypeTags.kguidLexTypIrregInflectionVar;
    private static readonly Guid Plural = LexEntryTypeTags.kguidLexTypPluralVar;

    private VariantHistory(bool wild, bool small) => (_wild, _small) = (wild, small);

    private static List<T> At<TKey, T>(Dictionary<TKey, List<T>> d, TKey key) where TKey : notnull
    {
        if (!d.TryGetValue(key, out var list)) d[key] = list = [];
        return list;
    }

    private string N(Guid? id) => id is null ? "-" : _names.GetValueOrDefault(id.Value) ?? id.Value.ToString()[..4];
    private void Log(string text) => _log.Add($"{_step}: {text}");

    private async Task Start()
    {
        _fixture = SyncFixture.Create("hist-" + Guid.NewGuid().ToString("N")[..8], "VariantHistory" + Environment.ProcessId);
        await _fixture.InitializeAsync();
        _hub = _fixture.Services.GetRequiredService<DataModel>();
        for (var i = 0; i < (_small ? 2 : 4); i++) _variantPool.Add((await NewEntry(FwData, 0, "v" + i, 1)).Id);
        for (var i = 0; i < (_small ? 3 : 4); i++) _mainPool.Add((await NewEntry(FwData, 0, "m" + i, 2)).Id);
        InFwData(() =>
        {
            foreach (var type in FwData.VariantTypesForTest())
            {
                _names[type.Guid] = "T" + type.Name.AnalysisDefaultWritingSystem?.Text?.Split(' ')[0];
                type.ReverseAbbr.set_String(FwData.Cache.DefaultAnalWs, "append " + type.Guid);
                _typeParents[type.Guid] = type.Owner.Guid;
            }
        });
        await _fixture.SyncService.Import(Crdt, FwData);
        await _fixture.RegenerateAndGetSnapshot();
        _devices = [MiniLcmApiFixture.Create(seedWs: false), MiniLcmApiFixture.Create(seedWs: false)];
        foreach (var device in _devices)
        {
            await device.InitializeAsync();
            await device.DataModel.SyncWith(_hub);
        }
    }

    private async Task Stop()
    {
        foreach (var device in _devices ?? []) await device.DisposeAsync();
        if (_fixture is not null) await _fixture.DisposeAsync();
    }

    private Dictionary<Guid, Guid[]> TypesInFwData() => FwData.EntriesRepository.AllInstances().SelectMany(e => e.VariantEntryRefs)
        .ToDictionary(r => r.Guid, r => r.VariantEntryTypesRS.Select(t => t.Guid).ToArray());

    private async Task<SyncResult> KeepsOrderOfTypes(Func<Task<SyncResult>> sync)
    {
        var before = TypesInFwData();
        var result = await sync();
        foreach (var (entryRef, after) in TypesInFwData())
        {
            if (before.TryGetValue(entryRef, out var types) && !types.Where(after.Contains).SequenceEqual(after.Where(types.Contains)))
                throw new HistoryException("The sync changed the order of types in FieldWorks: " + string.Join(',', types.Select(t => N(t))) + " to " + string.Join(',', after.Select(t => N(t))));
        }
        return result;
    }

    private void InFwData(Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", FwData.Cache.ActionHandlerAccessor, action);

    private async Task<Entry> NewEntry(IMiniLcmApi api, int actor, string name, int senses)
    {
        var entry = new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", name } },
            Senses = [.. Enumerable.Range(1, senses).Select(i => new Sense { Id = Guid.NewGuid(), Gloss = { { "en", $"{name}.{i}" } } })]
        };
        _names[entry.Id] = name;
        foreach (var (sense, i) in entry.Senses.Select((s, i) => (s, i)))
        {
            _names[sense.Id] = $"{name}.{i + 1}";
            At(_glosses, sense.Id).Add(new(actor, _step, $"{name}.{i + 1}"));
            At(_senseEntries, sense.Id).Add((actor, entry.Id));
        }
        return await api.CreateEntry(entry);
    }

    private static T? Pick<T>(IList<T> list, int i) => list.Count == 0 ? default : list[i % list.Count];

    private async Task Do(Step step)
    {
        // Actor 0 is FieldWorks, 1 and 2 are devices, 3 is the API of the server's own copy
        var fwOnly = step.Op is Op.MergeEntries or Op.MergeSenses or Op.RawRef or Op.RawHide;
        var actor = fwOnly ? 0 : step.Actor;
        if (step.Op is Op.OldAppMoveSense or Op.Restore && actor == 0) actor = 1;
        IMiniLcmApi api = actor switch { 0 => FwData, 1 => _devices[0].Api, 2 => _devices[1].Api, _ => Crdt };
        var who = actor switch { 0 => "FW", 3 => "Hub", _ => "D" + actor };

        if (step.Op == Op.DeviceSync)
        {
            var i = step.A % 2;
            Log($"D{i + 1} syncs");
            await _devices[i].DataModel.SyncWith(_hub);
            return;
        }
        if (step.Op == Op.FwSync) { Log("FW sync"); await Sync(); return; }
        if (step.Op == Op.InterruptedSync) { await InterruptedSync(step); return; }

        if (step.Op == Op.Clash) { await Clash(step); return; }

        var entries = await api.GetAllEntries().ToArrayAsync();
        var byId = entries.ToDictionary(e => e.Id);
        var froms = entries.Where(e => _wild || _variantPool.Contains(e.Id)).OrderBy(e => N(e.Id), StringComparer.Ordinal).ToArray();
        var tos = entries.Where(e => _wild || _mainPool.Contains(e.Id)).OrderBy(e => N(e.Id), StringComparer.Ordinal).ToArray();
        var links = entries.SelectMany(e => e.VariantOf).OrderBy(l => (N(l.VariantEntryId), N(l.MainSenseId ?? l.MainEntryId))).ToArray();
        var components = entries.SelectMany(e => e.Components).OrderBy(l => (N(l.ComplexFormEntryId), N(l.ComponentSenseId ?? l.ComponentEntryId))).ToArray();
        var types = (await api.GetVariantTypes().ToArrayAsync()).OrderBy(t => N(t.Id), StringComparer.Ordinal).ToArray();
        // Few of them, so that they meet
        var usable = types.Where(t => t.Id == Free || t.Id == Irregular || t.Id == Plural || N(t.Id).StartsWith("t")).ToArray();
        var from = Pick(froms, step.A);
        var to = Pick(tos, step.B);
        var link = Pick(links, step.A);
        var component = Pick(components, step.A);
        var type = Pick(usable, step.C);
        var senses = tos.SelectMany(e => e.Senses).OrderBy(s => N(s.Id), StringComparer.Ordinal).ToArray();
        var sense = Pick(senses, step.A);
        try
        {
            switch (step.Op)
            {
                case Op.AddLink or Op.AddComponent when from is not null && to is not null:
                {
                    var toSense = step.D % 3 != 0 ? Pick(to.Senses, step.D) : null;
                    if (from.Id == to.Id) return;
                    var target = toSense?.Id ?? to.Id;
                    if (step.Op == Op.AddLink)
                    {
                        if (links.Any(l => Key(l) == (from.Id, target))) return;
                        var refs = type is null ? [] : new List<VariantTypeRef> { new() { Id = type.Id } };
                        Log($"{who} link {N(from.Id)}->{N(target)} [{N(type?.Id)}]");
                        await api.SubmitCreateVariant(Variant.FromEntries(from, to, toSense?.Id) with { Types = refs, Comment = new() { { "en", new RichString("s" + _step, "en") } } });
                        Added(actor, from.Id, target, type is null ? [] : [type.Id], "s" + _step);
                    }
                    else
                    {
                        if (components.Any(l => Key(l) == (from.Id, target))) return;
                        Log($"{who} component {N(from.Id)}->{N(target)}");
                        await api.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(from, to, toSense?.Id));
                        At(_addedComponents, (from.Id, target)).Add(actor);
                    }
                    break;
                }
                case Op.RemoveLink when link is not null:
                    Log($"{who} unlink {L(link)}");
                    await api.DeleteVariant(link);
                    _removed.Add(Key(link));
                    _explicitlyRemoved.Add(Key(link));
                    break;
                case Op.RemoveComponent when component is not null:
                    Log($"{who} remove component {L(component)}");
                    await api.DeleteComplexFormComponent(component);
                    _removedComponents.Add(Key(component));
                    break;
                case Op.MoveComponent when component is not null:
                {
                    var siblings = components.Where(c => c.ComplexFormEntryId == component.ComplexFormEntryId && Key(c) != Key(component)).ToArray();
                    if (Pick(siblings, step.B) is not { } other) return;
                    Log($"{who} order component {L(component)} {(step.C % 2 == 0 ? "after" : "before")} {L(other)}");
                    await api.SubmitMoveComplexFormComponent(component, step.C % 2 == 0 ? new(other, null) : new(null, other));
                    break;
                }
                case Op.AddType when link is not null && type is not null && link.Types.All(t => t.Id != type.Id):
                    Log($"{who} add type {N(type.Id)} to {L(link)}");
                    await api.AddVariantType(link, type.Id);
                    At(_typeAdds, (link.VariantEntryId, Key(link).Item2, type.Id)).Add(actor);
                    _touched.Add(Key(link));
                    break;
                case Op.RemoveType when link is not null && Pick(link.Types, step.B) is { } removedType:
                    Log($"{who} remove type {N(removedType.Id)} from {L(link)}");
                    await api.RemoveVariantType(link, removedType.Id);
                    At(_typeRemoves, (link.VariantEntryId, Key(link).Item2, removedType.Id)).Add(actor);
                    _touched.Add(Key(link));
                    break;
                // Only FieldWorks has an order
                case Op.MoveType when api == FwData && link is { Types.Count: > 1 }:
                    Log($"{who} move type {N(link.Types[^1].Id)} first on {L(link)}");
                    InFwData(() =>
                    {
                        var target = link.MainSenseId ?? link.MainEntryId;
                        var refTypes = FwData.EntriesRepository.GetObject(link.VariantEntryId).VariantEntryRefs
                            .First(r => r.ComponentLexemesRS.Any(c => c.Guid == target)).VariantEntryTypesRS;
                        var last = refTypes[^1];
                        refTypes.RemoveAt(refTypes.Count - 1);
                        refTypes.Insert(0, last);
                    });
                    break;
                case Op.EditLink when link is not null:
                {
                    var hide = step.B % 2 == 0;
                    Log($"{who} edit {L(link)}: {(hide ? "hide " + !link.HideMinorEntry : "comment s" + _step)}");
                    await api.UpdateVariant(link, hide
                        ? link with { HideMinorEntry = !link.HideMinorEntry }
                        : link with { Comment = new() { { "en", new RichString("s" + _step, "en") } } });
                    if (hide) At(_hides, Key(link)).Add(new(actor, _step, (!link.HideMinorEntry).ToString()));
                    else At(_comments, Key(link)).Add(new(actor, _step, "s" + _step));
                    _touched.Add(Key(link));
                    break;
                }
                case Op.MoveSense or Op.OldAppMoveSense when sense is not null && to is not null:
                    if (to.Senses.Any(s => s.Id == sense.Id)) return;
                    Log($"{who} {(step.Op == Op.MoveSense ? "moves" : "(old app) moves")} {N(sense.Id)} to {N(to.Id)}");
                    if (step.Op == Op.MoveSense)
                        await api.MoveSense(to.Id, sense.Id, step.C % 2 == 0 ? new BetweenPosition(null, null) : new(null, to.Senses.FirstOrDefault()?.Id), MoveKind.Reparent);
                    else await Model(actor).AddChange(Guid.NewGuid(), new MoveSenseToEntryChange(sense.Id, to.Id, 5));
                    At(_senseEntries, sense.Id).Add((actor, to.Id));
                    break;
                case Op.DeleteSense when sense is not null:
                {
                    var owner = entries.Single(e => e.Senses.Any(s => s.Id == sense.Id));
                    Log($"{who} delete sense {N(sense.Id)}");
                    await api.DeleteSense(owner.Id, sense.Id);
                    _gone.Add(sense.Id);
                    break;
                }
                case Op.DeleteEntry:
                {
                    if (Pick(step.B % 2 == 0 ? froms : tos, step.A) is not { } entry || entries.Length < 5) return;
                    Log($"{who} delete entry {N(entry.Id)}");
                    _deleted[entry.Id] = (await api.GetEntry(entry.Id))!;
                    await api.DeleteEntry(entry.Id);
                    Gone(entry);
                    break;
                }
                case Op.Restore:
                {
                    if (step.B % 3 == 0)
                    {
                        if (Pick(_deletedTypes.Values.Where(t => types.All(x => x.Id != t.Id)).ToArray(), step.A) is not { } oldType) return;
                        Log($"{who} restore type {N(oldType.Id)}");
                        await api.CreateVariantType(oldType.Copy());
                        return;
                    }
                    var senseIds = entries.SelectMany(e => e.Senses).Select(s => s.Id).ToHashSet();
                    if (Pick(_deleted.Values.Where(e => !byId.ContainsKey(e.Id)).ToArray(), step.A) is not { } old) return;
                    // only an actor that knows it is deleted
                    Log($"{who} restore entry {N(old.Id)}");
                    await api.CreateEntry(old.Copy() with
                    {
                        Senses = [.. old.Senses.Where(s => !senseIds.Contains(s.Id)).Select(s => s.Copy())],
                        Components = [], ComplexForms = [], VariantOf = [], Variants = [], ComplexFormTypes = [], PublishIn = [],
                    }, CreateEntryOptions.AsIs);
                    foreach (var oldLink in old.VariantOf.Concat(old.Variants).Where(l => byId.ContainsKey(l.VariantEntryId) || byId.ContainsKey(l.MainEntryId)))
                        await api.SubmitCreateVariant(oldLink);
                    break;
                }
                case Op.CreateEntry:
                {
                    var toMain = _wild || step.B % 2 == 0;
                    var name = (toMain ? "m" : "v") + "x" + _step;
                    Log($"{who} create {name}");
                    (toMain ? _mainPool : _variantPool).Add((await NewEntry(api, actor, name, 1 + step.C % 2)).Id);
                    break;
                }
                case Op.EditSense when sense is not null:
                {
                    var owner = entries.Single(e => e.Senses.Any(s => s.Id == sense.Id));
                    Log($"{who} gloss {N(sense.Id)}");
                    var after = sense.Copy();
                    after.Gloss["en"] = "g" + _step;
                    await api.UpdateSense(owner.Id, sense, after);
                    At(_glosses, sense.Id).Add(new(actor, _step, "g" + _step));
                    break;
                }
                case Op.UpdateEntry when from is not null && to is not null && from.Id != to.Id:
                {
                    // As the entry editor does it: a link goes, another comes, in one save
                    var toSense = Pick(to.Senses, step.D);
                    var target = toSense?.Id ?? to.Id;
                    var before = await api.GetEntry(from.Id);
                    var gone = Pick(before!.VariantOf, step.C);
                    var exists = before.VariantOf.Any(l => Key(l) == (from.Id, target));
                    Log($"{who} saves {N(from.Id)}: -{(gone is null ? "" : N(gone.MainSenseId ?? gone.MainEntryId))} +{N(target)}");
                    var after = before.Copy() with
                    {
                        VariantOf = [.. before.VariantOf.Where(l => l != gone || Key(l) == (from.Id, target)),
                            .. exists ? [] : new[] { Variant.FromEntries(from, to, toSense?.Id) with { Types = type is null ? [] : [new() { Id = type.Id }], Comment = new() { { "en", new RichString("s" + _step, "en") } } } }]
                    };
                    await api.UpdateEntry(before, after);
                    if (gone is not null && Key(gone) != (from.Id, target)) { _removed.Add(Key(gone)); _explicitlyRemoved.Add(Key(gone)); }
                    if (!exists) Added(actor, from.Id, target, type is null ? [] : [type.Id], "s" + _step);
                    break;
                }
                case Op.CreateType:
                {
                    var id = Guid.NewGuid();
                    _names[id] = "t" + _step;
                    Log($"{who} create type t{_step}");
                    await api.CreateVariantType(new() { Id = id, Name = new() { { "en", "t" + _step } } });
                    At(_typeNames, id).Add(new(actor, _step, "t" + _step));
                    if (actor == 0 && step.A % 2 == 0)
                        InFwData(() =>
                        {
                            var lexType = (ILexEntryType)FwData.Cache.ServiceLocator.GetObject(id);
                            ((ICmPossibility)FwData.Cache.ServiceLocator.GetObject(Free)).SubPossibilitiesOS.Add(lexType);
                            lexType.ReverseAbbr.set_String(FwData.Cache.DefaultAnalWs, "append " + id);
                            _typeParents[id] = Free;
                        });
                    break;
                }
                case Op.RenameType when type is not null:
                    Log($"{who} rename type {N(type.Id)}");
                    await api.UpdateVariantType(type, type with { Name = new() { { "en", "n" + _step } } });
                    At(_typeNames, type.Id).Add(new(actor, _step, "n" + _step));
                    break;
                case Op.DeleteType when type is not null:
                    Log($"{who} delete type {N(type.Id)}");
                    _deletedTypes[type.Id] = type;
                    await api.DeleteVariantType(type.Id);
                    _goneTypes.Add(type.Id);
                    break;
                case Op.MergeEntries:
                {
                    var pool = step.C % 3 == 0 ? froms : tos;
                    var (survivor, merged) = (Pick(pool, step.A), Pick(pool, step.B));
                    if (survivor is null || merged is null || survivor == merged || entries.Length < 5) return;
                    Log($"FW merge entry {N(merged.Id)} into {N(survivor.Id)}");
                    var known = (Links: links.Select(Key).ToHashSet(), Components: components.Select(Key).ToHashSet());
                    InFwData(() => FwData.EntriesRepository.GetObject(survivor.Id).MergeObject(FwData.EntriesRepository.GetObject(merged.Id), true));
                    foreach (var s in merged.Senses) At(_senseEntries, s.Id).Add((0, survivor.Id));
                    await Merged(merged.Id, survivor.Id, known.Links, known.Components);
                    break;
                }
                case Op.MergeSenses:
                {
                    var into = Pick(senses, step.B);
                    if (sense is null || into is null || sense == into) return;
                    Log($"FW merge sense {N(sense.Id)} into {N(into.Id)}");
                    var known = (Links: links.Select(Key).ToHashSet(), Components: components.Select(Key).ToHashSet());
                    InFwData(() => FwData.SenseRepositoryForTest().GetObject(into.Id).MergeObject(FwData.SenseRepositoryForTest().GetObject(sense.Id), true));
                    At(_glosses, into.Id).Add(new(-1, _step, "?"));
                    await Merged(sense.Id, into.Id, known.Links, known.Components);
                    break;
                }
                case Op.RawRef when from is not null && to is not null && from.Id != to.Id:
                {
                    // One ref with two targets, or a second ref to a target, with a hidden flag only FieldWorks knows, and a type of another list
                    var targets = new[] { Pick(to.Senses, step.C)?.Id ?? to.Id, Pick(senses, step.D)?.Id ?? to.Id }.Distinct()
                        .Where(t => from.Senses.All(s => s.Id != t)).ToArray();
                    var refId = Guid.Empty;
                    var hide = step.C % 2 == 0 ? 5 : 0;
                    var isNew = targets.All(t => links.All(l => Key(l) != (from.Id, t)));
                    var typeIds = type is null ? Array.Empty<Guid>() : [type.Id];
                    try
                    {
                        InFwData(() =>
                        {
                            var entryRef = FwData.Cache.ServiceLocator.GetInstance<ILexEntryRefFactory>().Create();
                            FwData.EntriesRepository.GetObject(from.Id).EntryRefsOS.Add(entryRef);
                            entryRef.RefType = LexEntryRefTags.krtVariant;
                            entryRef.HideMinorEntry = hide;
                            foreach (var t in typeIds) entryRef.VariantEntryTypesRS.Add((ILexEntryType)FwData.Cache.ServiceLocator.GetObject(t));
                            entryRef.Summary.set_String(FwData.Cache.DefaultAnalWs, "s" + _step);
                            refId = entryRef.Guid;
                            foreach (var t in targets) entryRef.ComponentLexemesRS.Add(FwData.Cache.ServiceLocator.GetObject(t));
                        });
                    }
                    catch (ArgumentException) when (_wild) { return; } // a loop
                    Log($"FW raw ref {N(from.Id)}->{string.Join('+', targets.Select(t => N(t)))} hide {hide} [{N(type?.Id)}]{(isNew ? "" : " (again)")}");
                    foreach (var t in targets.Where(t => links.All(l => Key(l) != (from.Id, t)))) Added(0, from.Id, t, typeIds, "s" + _step);
                    if (isNew) _rawRefs[refId] = (from.Id, targets, hide, typeIds);
                    break;
                }
                case Op.RawHide when link is not null:
                    // ends the link's other checks, but not that the number itself survives
                    break;
            }
        }
        // liblcm refuses some merges, too
        catch (Exception e) when (_wild && (e is ValidationException || (e is ArgumentException && step.Op is Op.MergeEntries or Op.MergeSenses)))
        {
            Log($"   refused: {e.Message.Split('\n')[0]}");
        }
    }

    /// <summary>Both devices add the same link while the sense moves, so that there can be two, on different entries</summary>
    private async Task Clash(Step step)
    {
        var entries = await _devices[0].Api.GetAllEntries().ToArrayAsync();
        var from = Pick(entries.Where(e => _variantPool.Contains(e.Id)).OrderBy(e => N(e.Id), StringComparer.Ordinal).ToArray(), step.A);
        var sense = Pick(entries.Where(e => _mainPool.Contains(e.Id)).SelectMany(e => e.Senses).OrderBy(s => N(s.Id), StringComparer.Ordinal).ToArray(), step.B);
        if (from is null || sense is null) return;
        var bits = step.C;
        foreach (var actor in step.D % 2 == 0 ? new[] { 1, 2, 1 } : [2, 1, 2])
        {
            var api = _devices[actor - 1].Api;
            entries = await api.GetAllEntries().ToArrayAsync();
            var owner = entries.SingleOrDefault(e => e.Senses.Any(s => s.Id == sense.Id));
            if (owner is null || entries.All(e => e.Id != from.Id) || owner.Id == from.Id) return;
            if ((bits >>= 1) % 2 == 0)
            {
                var to = Pick(entries.Where(e => _mainPool.Contains(e.Id) && e.Id != owner.Id && e.Id != from.Id).OrderBy(e => N(e.Id), StringComparer.Ordinal).ToArray(), step.D >> 2);
                if (to is null) return;
                var old = (bits >>= 1) % 2 == 0;
                Log($"D{actor} {(old ? "(old app) " : "")}moves {N(sense.Id)} to {N(to.Id)}");
                if (old) await Model(actor).AddChange(Guid.NewGuid(), new MoveSenseToEntryChange(sense.Id, to.Id, 5));
                else await api.MoveSense(to.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);
                At(_senseEntries, sense.Id).Add((actor, to.Id));
                owner = to;
            }
            if ((bits >>= 1) % 4 == 0) continue;
            Log($"D{actor} links {N(from.Id)}->{N(sense.Id)}");
            await api.SubmitCreateVariant(Variant.FromEntries(from, owner, sense.Id) with { Comment = new() { { "en", new RichString("s" + _step, "en") } } });
            await api.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(from, owner, sense.Id));
            Added(actor, from.Id, sense.Id, [], "s" + _step);
            At(_added, (from.Id, sense.Id)).Add(-1); // so only that it is there is checked
            At(_addedComponents, (from.Id, sense.Id)).AddRange([actor, -1]);
        }
    }

    private DataModel Model(int actor) => actor == 3 ? _hub : _devices[actor - 1].DataModel;
    private static (Guid, Guid) Key(Variant v) => (v.VariantEntryId, v.MainSenseId ?? v.MainEntryId);
    private static (Guid, Guid) Key(ComplexFormComponent c) => (c.ComplexFormEntryId, c.ComponentSenseId ?? c.ComponentEntryId);
    private string L(Variant v) => $"{N(v.VariantEntryId)}->{N(v.MainSenseId ?? v.MainEntryId)}";
    private string L(ComplexFormComponent c) => $"{N(c.ComplexFormEntryId)}->{N(c.ComponentSenseId ?? c.ComponentEntryId)}";

    private void Added(int actor, Guid from, Guid target, Guid[] types, string comment)
    {
        At(_added, (from, target)).Add(actor);
        At(_comments, (from, target)).Add(new(actor, _step, comment));
        foreach (var t in types) At(_typeAdds, (from, target, t)).Add(actor);
    }

    private void Gone(Entry entry)
    {
        _gone.Add(entry.Id);
        _deletedByHand.Add(entry.Id);
        foreach (var s in entry.Senses) _gone.Add(s.Id);
    }

    /// <summary>FieldWorks puts the links on the survivor. Compared with what it shows right after the merge</summary>
    private async Task Merged(Guid merged, Guid survivor, HashSet<(Guid, Guid)> links, HashSet<(Guid, Guid)> components)
    {
        _gone.Add(merged);
        _mergedAway.Add(merged);
        var entries = await FwData.GetAllEntries().ToArrayAsync();
        var newLinks = entries.SelectMany(e => e.VariantOf).ToDictionary(Key);
        var newComponents = entries.SelectMany(e => e.Components).Select(Key).ToHashSet();
        foreach (var key in links.Except(newLinks.Keys)) _removed.Add(key);
        foreach (var key in components.Except(newComponents)) _removedComponents.Add(key);
        foreach (var key in newLinks.Keys.Except(links))
        {
            At(_added, key).Add(0);
            At(_comments, key).Add(new(-1, _step, "?"));
            foreach (var t in newLinks[key].Types) At(_typeAdds, (key.Item1, key.Item2, t.Id)).Add(0);
        }
        // The survivor can get a second ref to the same target, and then the first one counts
        foreach (var (key, _) in newLinks.Where(l => l.Key.Item1 == survivor || l.Key.Item2 == survivor))
        {
            At(_comments, key).Add(new(-1, _step, "?"));
            At(_hides, key).Add(new(-1, _step, "?"));
            At(_added, key).Add(0);
            foreach (var t in newLinks[key].Types) At(_typeAdds, (key.Item1, key.Item2, t.Id)).Add(0);
        }
        foreach (var key in newComponents.Except(components)) At(_addedComponents, key).Add(0);
        foreach (var (refId, raw) in _rawRefs.ToArray()) if (raw.Entry == merged || raw.Targets.Contains(merged)) _rawRefs.Remove(refId);
        foreach (var (refId, raw) in _rawRefs.ToArray()) if (raw.Entry == survivor || raw.Targets.Contains(survivor)) _rawRefs.Remove(refId);
    }

    private async Task<ProjectSnapshot> SavedSnapshot() =>
        await _fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project) ?? throw new HistoryException("no snapshot");

    private async Task<bool> Sync()
    {
        var result = await KeepsOrderOfTypes(async () => await _fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot()));
        await _fixture.RegenerateAndGetSnapshot();
        return result is { CrdtChanges: 0, FwdataChanges: 0 };
    }

    private async Task InterruptedSync(Step step)
    {
        _interrupted = true;
        var snapshot = await SavedSnapshot();
        switch (step.A % 3)
        {
            case 0:
                Log("FW sync, stops before it saves the snapshot");
                await KeepsOrderOfTypes(() => _fixture.SyncService.Sync(Crdt, FwData, snapshot));
                return;
            case 1:
                Log("FW sync, stops when it saves FieldWorks");
                var actions = FwData.Cache.ActionHandlerAccessor;
                var depth = actions.UndoableSequenceCount;
                await KeepsOrderOfTypes(() => _fixture.SyncService.Sync(Crdt, FwData, snapshot));
                while (actions.UndoableSequenceCount > depth) actions.Undo();
                return;
            default:
                Log($"FW sync, stops after {step.B % 12} changes to Lite");
                try
                {
                    var api = StoppingApi.Create(Crdt, step.B % 12);
                    await VariantTypeSync.Sync(snapshot.VariantTypes, await FwData.GetVariantTypes().ToArrayAsync(), api);
                    await EntrySync.SyncFull(snapshot.Entries, await FwData.GetAllEntries().ToArrayAsync(), api);
                }
                catch (Exception e) when (e.ToString().Contains(nameof(StoppedException))) { }
                return;
        }
    }

    public class StoppedException : Exception;

    public class StoppingApi : DispatchProxy
    {
        private IMiniLcmApi _api = null!;
        private int _left;
        public static IMiniLcmApi Create(IMiniLcmApi api, int writes)
        {
            var proxy = Create<IMiniLcmApi, StoppingApi>();
            var stopping = (StoppingApi)(object)proxy;
            (stopping._api, stopping._left) = (api, writes);
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (!method!.Name.StartsWith("Get") && !method.Name.StartsWith("Count") && _left-- <= 0) throw new StoppedException();
            try { return method.Invoke(_api, args); }
            catch (TargetInvocationException e) { throw e.InnerException!; }
        }
    }

    private async Task Finish()
    {
        _step = 9999;
        foreach (var device in _devices) await device.DataModel.SyncWith(_hub);
        var syncs = 1;
        while (!await Sync())
        {
            if (++syncs <= 8) continue;
            var records = await _fixture.SyncService.SyncDryRun(Crdt, FwData, await SavedSnapshot());
            throw new HistoryException("Never settles: \n" + string.Join('\n', records.CrdtDryRunRecords.Select(r => "crdt " + r).Concat(records.FwDataDryRunRecords.Select(r => "fw " + r))));
        }
        var dryRun = await _fixture.SyncService.SyncDryRun(Crdt, FwData, await SavedSnapshot());
        if (dryRun is not { CrdtChanges: 0, FwdataChanges: 0, CrdtDryRunRecords.Count: 0, FwDataDryRunRecords.Count: 0 })
            throw new HistoryException("Dry run has changes: " + dryRun);
        foreach (var device in _devices) await device.DataModel.SyncWith(_hub);

        var crdt = await Dump(Crdt);
        Same("FieldWorks and CRDT differ", await Dump(FwData), crdt);
        foreach (var device in _devices) Same("Devices differ", crdt, await Dump(device.Api));
        await _hub.RegenerateSnapshots();
        Same("Replay differs", crdt, await Dump(Crdt));
        await _devices[0].DataModel.RegenerateSnapshots();
        Same("Replay on device differs", crdt, await Dump(_devices[0].Api));
        if (!_wild) await CheckNothingIsLost();
        CheckFieldWorksOnlyData();
        _stats = $"{syncs} syncs, " + (await Crdt.GetAllEntries().SumAsync(e => e.VariantOf.Count)) + " links, " + (await Crdt.GetAllEntries().SumAsync(e => e.Components.Count)) + " components";
    }

    private async Task CheckNothingIsLost()
    {
        var entries = await Crdt.GetAllEntries().ToDictionaryAsync(e => e.Id);
        var links = entries.Values.SelectMany(e => e.VariantOf).ToDictionary(Key);
        var components = entries.Values.SelectMany(e => e.Components).Select(Key).ToHashSet();
        var senses = entries.Values.SelectMany(e => e.Senses.Select(s => (Sense: s, Entry: e.Id))).ToDictionary(s => s.Sense.Id);
        List<string> lost = [];
        // Deleting wins from moving into the deleted entry
        foreach (var (senseId, owners) in _senseEntries)
            if (owners.Any(o => _gone.Contains(o.Entry) && (o.Actor != 0 || !_mergedAway.Contains(o.Entry) || _deletedByHand.Contains(o.Entry)))) _gone.Add(senseId);
        foreach (var (name, names) in _glosses.Where(g => !_gone.Contains(g.Key)))
        {
            if (!senses.TryGetValue(name, out var s)) lost.Add($"Lost sense: {N(name)}");
            else if (names.Select(n => n.Actor).Distinct().Count() == 1 && !_interrupted && s.Sense.Gloss["en"] != names[^1].Value)
                lost.Add($"Lost gloss: {N(name)} is {s.Sense.Gloss["en"]}, not {names[^1].Value}");
        }
        foreach (var (senseId, owners) in _senseEntries.Where(g => !_gone.Contains(g.Key) && !_interrupted && senses.ContainsKey(g.Key)))
        {
            // the first is where it was made
            if (owners.Skip(1).Select(o => o.Actor).Distinct().Count() == 1 && senses[senseId].Entry != owners[^1].Entry)
                lost.Add($"Lost move: {N(senseId)} is in {N(senses[senseId].Entry)}, not {N(owners[^1].Entry)}");
        }
        foreach (var (key, actors) in _added)
        {
            if (_gone.Contains(key.Item1) || _gone.Contains(key.Item2)) continue;
            if (!links.TryGetValue(key, out var link))
            {
                // Known limit: a link that Lite adds before it knows that the sense left an entry that goes, also when FieldWorks has the same link
                if (actors.Any(a => a != 0) && _senseEntries.TryGetValue(key.Item2, out var o) && o.Any(e => _gone.Contains(e.Entry))) continue;
                if (!_removed.Contains(key)) lost.Add($"Lost link: {N(key.Item1)}->{N(key.Item2)}");
                continue;
            }
            if (actors.Count > 1 || _interrupted) continue;
            if (_explicitlyRemoved.Contains(key)) { lost.Add($"Deleted link came back: {N(key.Item1)}->{N(key.Item2)}"); continue; }
            if (_comments.TryGetValue(key, out var comments) && comments.Select(c => c.Actor).Distinct().Count() == 1 && comments[0].Actor >= 0
                && link.Comment["en"].GetPlainText() != comments[^1].Value)
                lost.Add($"Lost comment: {L(link)} is {link.Comment["en"].GetPlainText()}, not {comments[^1].Value}");
            if (_hides.TryGetValue(key, out var hides) && hides.Select(c => c.Actor).Distinct().Count() == 1 && link.HideMinorEntry.ToString() != hides[^1].Value)
                lost.Add($"Lost hide: {L(link)} is {link.HideMinorEntry}");
        }
        foreach (var (key, actors) in _addedComponents)
        {
            if (_gone.Contains(key.Item1) || _gone.Contains(key.Item2)) continue;
            if (!components.Contains(key) && !_removedComponents.Contains(key)
                && !(actors.Any(a => a != 0) && _senseEntries.TryGetValue(key.Item2, out var o) && o.Any(e => _gone.Contains(e.Entry)))) lost.Add($"Lost component: {N(key.Item1)}->{N(key.Item2)}");
            if (components.Contains(key) && _removedComponents.Contains(key) && actors.Count == 1 && !_interrupted)
                lost.Add($"Deleted component came back: {N(key.Item1)}->{N(key.Item2)}");
        }
        foreach (var ((from, target, type), _) in _typeAdds)
        {
            if (_goneTypes.Contains(type) || !links.TryGetValue((from, target), out var link) || !_added.TryGetValue((from, target), out var actors)) continue;
            // The link keeps the types of both when a device and then FieldWorks added it. The other way round the later one can be dropped
            if (actors.Count != 1 && !(actors is [> 0, 0] && !_interrupted
                    && _typeAdds.Where(t => t.Key.Item1 == from && t.Key.Item2 == target).SelectMany(t => t.Value).All(actors.Contains))) continue;
            if (_gone.Contains(from) || _gone.Contains(target) || _removed.Contains((from, target))) continue;
            // The same known limit as for a lost link: only FieldWorks' own link to that sense is left
            if (actors.Any(a => a != 0) && _senseEntries.TryGetValue(target, out var owners) && owners.Any(e => _gone.Contains(e.Entry))) continue;
            var has = link.Types.Any(t => t.Id == type);
            var removes = _typeRemoves.GetValueOrDefault((from, target, type))?.Count ?? 0;
            if (!has && removes == 0) lost.Add($"Lost type: {N(type)} on {L(link)}");
            if (has && removes > 0 && _typeAdds[(from, target, type)].Count == 1 && !_interrupted) lost.Add($"Removed type came back: {N(type)} on {L(link)}");
        }
        foreach (var link in links.Values)
            foreach (var t in link.Types)
                if (!_typeAdds.ContainsKey((link.VariantEntryId, Key(link).Item2, t.Id))) lost.Add($"Type nobody added: {N(t.Id)} on {L(link)}");
        var types = await Crdt.GetVariantTypes().ToDictionaryAsync(t => t.Id);
        foreach (var (type, names) in _typeNames.Where(t => !_goneTypes.Contains(t.Key)))
        {
            if (!types.TryGetValue(type, out var t)) lost.Add($"Lost variant type: {N(type)}");
            else if (names.Select(n => n.Actor).Distinct().Count() == 1 && !_interrupted && t.Name["en"] != names[^1].Value) lost.Add($"Lost type name: {N(type)}");
        }
        if (lost.Count > 0) throw new HistoryException(string.Join('\n', lost));
    }

    private void CheckFieldWorksOnlyData()
    {
        List<string> lost = [];
        var types = FwData.VariantTypesForTest().ToDictionary(t => t.Guid);
        foreach (var (id, parent) in _typeParents)
        {
            if (!types.TryGetValue(id, out var type)) { if (!_goneTypes.Contains(id)) lost.Add($"FW type lost: {N(id)}"); continue; }
            if (_goneTypes.Contains(id) && !type.IsProtected) continue;
            if (type.ReverseAbbr.AnalysisDefaultWritingSystem.Text != "append " + id) lost.Add($"FW gloss lost: {N(id)}");
            if (!_goneTypes.Contains(parent) && type.Owner.Guid != parent) lost.Add($"FW type parent changed: {N(id)}");
        }
        if (!_wild)
        {
            foreach (var (refId, raw) in _rawRefs)
            {
                if (_gone.Contains(raw.Entry) || raw.Targets.Any(t => _gone.Contains(t) || _removed.Contains((raw.Entry, t)) || _touched.Contains((raw.Entry, t))
                        || _added[(raw.Entry, t)].Count > 1) || raw.Types.Any(_goneTypes.Contains)) continue;
                if (!FwData.Cache.ServiceLocator.GetInstance<ILexEntryRefRepository>().TryGetObject(refId, out var entryRef)) { lost.Add($"FW ref replaced: {N(raw.Entry)}->{string.Join('+', raw.Targets.Select(t => N(t)))}"); continue; }
                if (entryRef.HideMinorEntry != raw.Hide) lost.Add($"FW hide bits changed: {entryRef.HideMinorEntry}, not {raw.Hide}");
                if (!entryRef.ComponentLexemesRS.Select(t => t.Guid).SequenceEqual(raw.Targets)) lost.Add("FW ref targets changed: " + N(raw.Entry));
                if (!entryRef.VariantEntryTypesRS.Select(t => t.Guid).SequenceEqual(raw.Types)) lost.Add("FW ref types changed: " + N(raw.Entry));
            }
        }
        foreach (var entryRef in FwData.EntriesRepository.AllInstances().SelectMany(e => e.EntryRefsOS))
            if (entryRef.ComponentLexemesRS.Count == 0 && entryRef.RefType == LexEntryRefTags.krtVariant) lost.Add($"FW empty ref: {N(entryRef.Owner.Guid)} type {entryRef.RefType}");
        if (lost.Count > 0) throw new HistoryException(string.Join('\n', lost));
    }

    private void Same(string what, List<string> expected, List<string> actual)
    {
        var (missing, extra) = (expected.Except(actual).ToArray(), actual.Except(expected).ToArray());
        if (missing.Length + extra.Length > 0)
            throw new HistoryException($"{what}: \n{string.Join('\n', missing.Select(m => "- " + m).Concat(extra.Select(e => "+ " + e)))}");
    }

    private async Task<List<string>> Dump(IMiniLcmApi api)
    {
        List<string> lines = [];
        await foreach (var e in api.GetAllEntries())
        {
            var name = N(e.Id);
            lines.Add($"entry {name} {e.LexemeForm["en"]} senses {string.Join(',', e.Senses.Select(s => $"{N(s.Id)}={s.Gloss["en"]}"))} cftypes {string.Join(',', e.ComplexFormTypes.Select(t => t.Id.ToString()).Order())}");
            if (e.Components.Count > 0) lines.Add($"components of {name}: {string.Join(',', e.Components.Select(c => $"{N(c.ComponentEntryId)}/{N(c.ComponentSenseId)}"))}");
            if (e.ComplexForms.Count > 0) lines.Add($"complex forms of {name}: {string.Join(',', e.ComplexForms.Select(c => $"{N(c.ComplexFormEntryId)}>{N(c.ComponentSenseId)}").Order())}");
            foreach (var v in e.VariantOf)
                lines.Add($"variant {name} of {N(v.MainEntryId)}/{N(v.MainSenseId)} types {string.Join(',', v.Types.Select(t => N(t.Id)).Order())} hide {v.HideMinorEntry} comment {string.Join(',', v.Comment.Select(c => c.Key + "=" + c.Value.GetPlainText()))}");
            if (e.Variants.Count > 0) lines.Add($"variants of {name}: {string.Join(',', e.Variants.Select(c => $"{N(c.VariantEntryId)}>{N(c.MainSenseId)}").Order())}");
        }
        await foreach (var t in api.GetVariantTypes()) lines.Add($"type {N(t.Id)} {t.Name["en"]}");
        return lines;
    }
}

internal static class FwDataForTest
{
    public static IEnumerable<ILexEntryType> VariantTypesForTest(this FwDataMiniLcmApi api) =>
        api.Cache.LangProject.LexDbOA.VariantEntryTypesOA.ReallyReallyAllPossibilities.Cast<ILexEntryType>();
    public static ILexSenseRepository SenseRepositoryForTest(this FwDataMiniLcmApi api) => api.Cache.ServiceLocator.GetInstance<ILexSenseRepository>();
}
