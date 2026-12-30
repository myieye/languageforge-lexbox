using FluentValidation;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.Tests;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Random morph type changes, mixed with other edits, by users of both kinds of project,
/// by apps without the morph type rule and by FieldWorks itself.
/// Set MORPH_TYPE_SEEDS (e.g. "100-140") to try other seeds.
/// </summary>
[Trait("Category", "Integration")]
public class RandomMorphTypeSyncTests(SyncFixture fixture, ITestOutputHelper output) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private static readonly MorphTypeKind[] Kinds = Enum.GetValues<MorphTypeKind>();
    private static readonly MorphTypeKind[] RealKinds = [.. Kinds.Where(k => k != MorphTypeKind.Unknown)];
    private static readonly string[] Words = ["ka", "lo", "mi"];

    private CrdtMiniLcmApi Crdt => fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => fixture.FwDataApi;
    private readonly IMiniLcmApi _liteUser = TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(fixture.CrdtApi, null!);
    private readonly IMiniLcmApi _fwDataUser = TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(fixture.FwDataApi, null!);
    private readonly List<string> _log = [];
    private Random _random = null!;
    private Guid[] _entries = [];
    private int _counter;

    public static TheoryData<int> Seeds
    {
        get
        {
            var range = (Environment.GetEnvironmentVariable("MORPH_TYPE_SEEDS") ?? "1-3").Split('-').Select(int.Parse).ToArray();
            return [.. Enumerable.Range(range[0], range[^1] - range[0] + 1)];
        }
    }

    public Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var entry in await FwData.GetAllEntries().ToArrayAsync()) await FwData.DeleteEntry(entry.Id);
        foreach (var entry in await Crdt.GetAllEntries().ToArrayAsync()) await Crdt.DeleteEntry(entry.Id);
        fixture.DeleteSyncSnapshot();
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task RandomEditsSettleWithoutLosingAnything(int seed)
    {
        _random = new Random(seed);
        try
        {
            await CreateEntries();
            await fixture.SyncService.Import(Crdt, FwData);
            await fixture.RegenerateAndGetSnapshot();
            for (var round = 0; round < 8; round++)
            {
                _log.Add($"-- round {round}");
                await Round();
            }
        }
        catch
        {
            output.WriteLine($"seed {seed}\n{string.Join('\n', _log)}");
            throw;
        }
    }

    private async Task Round()
    {
        var start = await Entries(FwData);
        var fwTypes = new Dictionary<Guid, MorphTypeKind>();
        var texts = new Dictionary<(Guid, string), string>();
        var components = start.ToDictionary(e => e.Key, e => e.Value.Components.Select(c => c.ComponentEntryId).ToHashSet());
        var componentAdded = new HashSet<Guid>();

        for (var i = 0; i < 8; i++)
        {
            var id = Pick(_entries);
            switch (_random.Next(6))
            {
                case 0 or 1:
                    await UserEdit(_liteUser, id, "lite", texts, components, componentAdded, []);
                    break;
                case 2:
                    // An app without the rule
                    await UserEdit(Crdt, id, "old app", texts, components, componentAdded, []);
                    break;
                case 3:
                    await UserEdit(_fwDataUser, id, "fwdata", texts, components, componentAdded, fwTypes);
                    break;
                case 4:
                    FieldWorksEdit(id, fwTypes);
                    break;
                case 5:
                    await Homograph(id, texts);
                    break;
            }
        }

        // What FieldWorks held before syncing, by object
        var objects = _entries.ToDictionary(id => id, Objects);
        var lite = await Entries(Crdt);
        var beforeSync = await Entries(FwData);

        await Sync();
        await Sync();
        // Homograph numbers and refused types echo once, a component that turns a root into a stem may shift that by one
        if (componentAdded.Count > 0) await Sync();
        var last = await Sync();
        last.CrdtChanges.Should().Be(0);
        last.FwdataChanges.Should().Be(0);

        var after = await Entries(FwData);
        (await Entries(Crdt)).Should().BeEquivalentTo(after,
            options => options.Excluding(m => m.Name == nameof(IOrderable.Order)), "both sides agree, headwords and homograph numbers included");
        foreach (var id in _entries)
        {
            var entry = after[id];
            Objects(id).Should().Be(objects[id], "the sync may only set the type of the form ({0})", id);
            foreach (var ((textId, field), text) in texts.Where(t => t.Key.Item1 == id))
                (field == "note" ? entry.Note["en"].GetPlainText() : entry.CitationForm["en"]).Should().Be(text, "{0} of {1}", field, textId);
            entry.Components.Select(c => c.ComponentEntryId).Should().BeEquivalentTo(components[id]);

            var fwType = beforeSync[id].MorphType;
            var fwWins = fwType != start[id].MorphType || !fwType.CanChangeTo(lite[id].MorphType) || !FormFits(id);
            var expected = fwWins ? fwType : lite[id].MorphType;
            // liblcm turns a root into a stem when it gets a component
            if (componentAdded.Contains(id) && (expected.IsRoot() || lite[id].MorphType.IsRoot())) continue;
            entry.MorphType.Should().Be(expected, "{0} was {1}, FieldWorks {2}, Lite {3}", id, start[id].MorphType, fwType, lite[id].MorphType);
        }
    }

    private async Task UserEdit(IMiniLcmApi api, Guid id, string who, Dictionary<(Guid, string), string> texts,
        Dictionary<Guid, HashSet<Guid>> components, HashSet<Guid> componentAdded, Dictionary<Guid, MorphTypeKind> _)
    {
        var current = (await api.GetEntry(id))!;
        var after = current.Copy();
        var field = Pick(["note", "citation"]);
        // The other side may have edited the same text, then FieldWorks wins, so each text is only edited once a round
        var newText = texts.ContainsKey((id, field)) ? null : $"text {_counter++}";
        if (newText is not null && field == "note") after.Note["en"] = new RichString(newText, "en");
        if (newText is not null && field == "citation") after.CitationForm["en"] = newText;
        if (_random.Next(5) > 0) after.MorphType = Pick(who == "old app" ? Kinds : RealKinds);

        var other = Pick(_entries);
        Guid? added = null;
        // Always from a later to an earlier entry, so there can't be circular references
        if (_random.Next(5) == 0 && Array.IndexOf(_entries, other) < Array.IndexOf(_entries, id) && !components[id].Contains(other))
        {
            after.Components.Add(ComplexFormComponent.FromEntries(after, (await api.GetEntry(other))!));
            added = other;
        }
        var allowed = who == "old app" || after.MorphType == current.MorphType
            || (current.MorphType.CanChangeTo(after.MorphType) && !(after.MorphType.IsRoot() && after.Components.Count > 0));
        _log.Add($"{who} {Name(id)}: {current.MorphType} -> {after.MorphType}, {field} {newText}, component {(added is null ? "" : Name(added.Value))}, allowed {allowed}");

        if (!allowed)
        {
            await FluentActions.Awaiting(() => api.UpdateEntry(current, after)).Should().ThrowAsync<ValidationException>();
            (await api.GetEntry(id))!.Should().BeEquivalentTo(current, "a refused update writes nothing");
            return;
        }

        var objects = Objects(id);
        await api.UpdateEntry(current, after);
        if (newText is not null) texts[(id, field)] = newText;
        if (added is not null)
        {
            components[id].Add(added.Value);
            componentAdded.Add(id);
        }
        Objects(id).Should().Be(objects);
    }

    private void FieldWorksEdit(Guid id, Dictionary<Guid, MorphTypeKind> _)
    {
        var lexEntry = LexEntry(id);
        var what = _random.Next(5);
        var kind = Pick(RealKinds);
        _log.Add($"FieldWorks {Name(id)}: {what} {kind}");
        Write(() =>
        {
            switch (what)
            {
                case 0 or 1:
                    var text = lexEntry.LexemeFormOA?.Form.VernacularDefaultWritingSystem;
                    var form = LcmHelpers.SetLexemeForm(lexEntry, kind, FwData.Cache);
                    if (text is not null) form.Form.VernacularDefaultWritingSystem = text;
                    break;
                case 2:
                    var allomorph = FwData.Cache.CreateLexemeForm(kind);
                    lexEntry.AlternateFormsOS.Add(allomorph);
                    allomorph.MorphTypeRA = MorphType(LcmHelpers.ToLcmMorphTypeId(kind)!.Value);
                    break;
                case 3:
                    if (lexEntry.LexemeFormOA is not null) lexEntry.LexemeFormOA.MorphTypeRA = null;
                    break;
                case 4:
                    // Custom morph types aren't here, because the sync doesn't support them at all
                    lexEntry.LexemeFormOA = null;
                    break;
            }
        });
    }

    private async Task Homograph(Guid id, Dictionary<(Guid, string), string> texts)
    {
        // Moves an entry to another group of homographs
        if (!texts.TryAdd((id, "citation"), "")) return;
        var api = Pick([_liteUser, _fwDataUser]);
        var before = (await api.GetEntry(id))!;
        var after = before.Copy();
        after.CitationForm["en"] = Pick(Words);
        texts[(id, "citation")] = after.CitationForm["en"];
        _log.Add($"citation form of {Name(id)}: {after.CitationForm["en"]}");
        await api.UpdateEntry(before, after);
    }

    private async Task CreateEntries()
    {
        var partOfSpeech = await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", $"Noun {_counter++}" } } });
        _entries = [.. Enumerable.Range(0, 8).Select(_ => Guid.NewGuid())];
        foreach (var id in _entries)
        {
            var entry = new Entry { Id = id, LexemeForm = { { "en", Pick(Words) } }, MorphType = Pick(RealKinds) };
            if (_random.Next(2) == 0) entry.MorphType = MorphTypeKind.Stem;
            entry.Senses = [.. Enumerable.Range(0, _random.Next(4)).Select(i => new Sense
            {
                Id = Guid.NewGuid(), Gloss = { { "en", $"gloss {i}" } },
                PartOfSpeech = i == 1 ? null : partOfSpeech, PartOfSpeechId = i == 1 ? null : partOfSpeech.Id
            })];
            _log.Add($"{Name(id)}: {entry.LexemeForm["en"]} {entry.MorphType}, {entry.Senses.Count} senses");
            await FwData.CreateEntry(entry);
        }
    }

    /// <summary>An entry's forms and grammatical info, except the type of the lexeme form, which may change</summary>
    private string Objects(Guid id)
    {
        var lexEntry = LexEntry(id);
        var form = lexEntry.LexemeFormOA;
        return $"""
                form {form?.Guid} {form?.ClassName} {form?.Form.VernacularDefaultWritingSystem?.Text}
                allomorphs {string.Join(", ", lexEntry.AlternateFormsOS.Select(a => $"{a.Guid} {a.ClassName} {AllomorphType(a)}"))}
                msas {string.Join(", ", lexEntry.MorphoSyntaxAnalysesOC.Select(m => $"{m.Guid} {m.ClassName} {m.InterlinearName}").Order())}
                senses {string.Join(", ", lexEntry.AllSenses.Select(s => $"{s.Guid} {s.MorphoSyntaxAnalysisRA?.Guid}"))}
                """;
    }

    // Whenever an entry gets a component, liblcm turns all its roots into stems
    private static MorphTypeKind AllomorphType(IMoForm allomorph) => LcmHelpers.FromLcmMorphType(allomorph.MorphTypeRA) switch
    {
        MorphTypeKind.Root => MorphTypeKind.Stem,
        MorphTypeKind.BoundRoot => MorphTypeKind.BoundStem,
        var type => type
    };

    private bool FormFits(Guid id)
    {
        var form = LexEntry(id).LexemeFormOA;
        return form is not null && form is IMoAffixForm == LcmHelpers.FromLcmMorphType(LexEntry(id).PrimaryMorphType).IsAffix();
    }

    private async Task<SyncResult> Sync()
    {
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project);
        var result = await fixture.SyncService.Sync(Crdt, FwData, snapshot!);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private static async Task<Dictionary<Guid, Entry>> Entries(IMiniLcmApi api)
    {
        var entries = await api.GetAllEntries().ToDictionaryAsync(e => e.Id);
        // Lite has no headword for a link to an entry without a word, FieldWorks a placeholder
        foreach (var link in entries.Values.SelectMany(e => e.Components.Concat(e.ComplexForms)))
        {
            link.ComponentHeadword ??= Entry.UnknownHeadword;
            link.ComplexFormHeadword ??= Entry.UnknownHeadword;
        }
        return entries;
    }

    private ILexEntry LexEntry(Guid id) => FwData.EntriesRepository.GetObject(id);
    private IMoMorphType MorphType(Guid id) => FwData.Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(id);
    private void Write(Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Edit in FieldWorks", "Undo", FwData.Cache.ActionHandlerAccessor, action);
    private string Name(Guid id) => $"entry {Array.IndexOf(_entries, id)}";
    private T Pick<T>(IReadOnlyList<T> from) => from[_random.Next(from.Count)];
}
