using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.LcmUtils;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Tests;
using MiniLcm.Wrappers;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Every pair of edits of a word's components, types and morph type, by FW Lite, by an older app and by FLEx, and then two syncs.
/// Each pair has words of its own, so they all fit into one project.
/// </summary>
[Trait("Category", "Integration")]
public class ComponentHistoriesTests(SyncFixture fixture) : IClassFixture<SyncFixture>
{
    private enum Start { Root, Stem, NoMorphType, OldComplexForm, Compound }

    private enum Edit
    {
        LiteAddsA, LiteAddsBFirst, LiteAddsCompound, LiteRemovesComponents, LiteRemovesTypes, LiteMakesPhrase,
        OldAppAddsA, OldAppAddsB,
        FlexAddsA, FlexAddsB, FlexRemovesComponents, FlexRemovesTypes,
    }

    private record History(Start Start, Edit First, Edit Second, Guid Word, Guid A, Guid B, Guid Old)
    {
        /// <summary>FLEx never knows about the other edit. A person in FW Lite may add to what an older app started, which isn't the first component any more.</summary>
        public bool PersonAddedTheFirst => Edits.Any(e => e is Edit.FlexAddsA or Edit.FlexAddsB)
            || Edits.Where(e => e is Edit.LiteAddsA or Edit.LiteAddsBFirst or Edit.OldAppAddsA or Edit.OldAppAddsB).Take(1)
                .Any(e => e is Edit.LiteAddsA or Edit.LiteAddsBFirst);
        public Edit[] Edits => [First, Second];
        public override string ToString() => $"{Start}: {First}, {Second}";
    }

    private static readonly Guid Unspecified = MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId;

    private CrdtMiniLcmApi Crdt => fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => fixture.FwDataApi;
    private readonly IMiniLcmApi _lite = TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(fixture.CrdtApi, null!);
    private ComplexFormType _compound = null!;
    private int _number;

    [Fact]
    public async Task EveryPairOfEdits_FollowsFlexAndSettles()
    {
        History[] histories =
        [
            .. from start in Enum.GetValues<Start>()
               from first in Enum.GetValues<Edit>()
               from second in Enum.GetValues<Edit>()
               select new History(start, first, second, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())
        ];
        _compound = await FwData.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "My compound" } } });
        foreach (var history in histories) await Create(history);
        await fixture.SyncService.Import(Crdt, FwData);
        var snapshot = await fixture.RegenerateAndGetSnapshot();

        foreach (var history in histories)
        {
            await Do(history.First, history);
            await Do(history.Second, history);
        }
        await fixture.SyncService.Sync(Crdt, FwData, snapshot);
        var afterFirst = await State(histories);
        var secondSync = await Sync();
        var afterSecond = await State(histories);

        using var _ = new FluentAssertions.Execution.AssertionScope();
        histories.Where(h => afterFirst[h.Word] != afterSecond[h.Word])
            .Select(h => $"{h}: {afterFirst[h.Word]} then {afterSecond[h.Word]}").Should().BeEmpty("the second sync changes nothing");
        (secondSync.CrdtChanges + secondSync.FwdataChanges).Should().Be(0);
        histories.Select(h => (h, problem: Problem(h, afterSecond[h.Word])))
            .Where(x => x.problem is not null).Select(x => $"{x.h}: {x.problem}, {afterSecond[x.h.Word]}").Should().BeEmpty();
    }

    private static string? Problem(History history, WordState state)
    {
        if (state.Lite != state.FwData) return "sides differ";
        var word = state.Lite;
        var isRoot = word.MorphType is MorphTypeKind.Root;
        if (history.PersonAddedTheFirst && history.Start != Start.OldComplexForm)
        {
            if (word.Types == "") return "FLEx adds a type";
            if (isRoot) return "FLEx makes it a stem";
        }
        if (history.Start == Start.Compound && word is { Types: "", Components: not "" }) return "a person removed the type, so it is unspecified";
        var removesTypes = history.Edits.Any(e => e is Edit.LiteRemovesTypes or Edit.FlexRemovesTypes);
        if (removesTypes && history.Start == Start.Compound && !history.Edits.Contains(Edit.LiteAddsCompound) && word.Types.Contains("My compound")) return "the type came back";
        if (!removesTypes && (history.Start == Start.Compound || history.Edits.Contains(Edit.LiteAddsCompound)) && !word.Types.Contains("My compound")) return "lost the type";
        if (history.Start == Start.NoMorphType && !history.Edits.Contains(Edit.LiteMakesPhrase) && word.MorphType != MorphTypeKind.Unknown) return "got a morph type";
        if (history.Edits.Any(e => e is Edit.LiteRemovesComponents or Edit.FlexRemovesComponents)) return null;
        foreach (var (component, edits) in new[]
                 {
                     ("a", new[] { Edit.LiteAddsA, Edit.OldAppAddsA, Edit.FlexAddsA }), ("b", [Edit.LiteAddsBFirst, Edit.OldAppAddsB, Edit.FlexAddsB])
                 })
        {
            if (word.Components.Split(' ').Count(c => c == component) != (history.Edits.Any(edits.Contains) ? 1 : 0)) return $"wrong number of {component}";
        }
        var untouched = history.Edits.All(e => e is Edit.OldAppAddsA or Edit.OldAppAddsB);
        if (untouched && word.Types != (history.Start == Start.Compound ? "My compound" : "")) return "the sync added a type";
        if (untouched && history.Start is Start.Root or Start.OldComplexForm && !isRoot && !history.Edits.Contains(Edit.LiteMakesPhrase)) return "the sync changed the root";
        return null;
    }

    private async Task Create(History history)
    {
        _number++; // no homographs, their numbers need a sync more
        await FwData.CreateEntry(new() { Id = history.A, LexemeForm = { { "en", $"a{_number}" } } });
        await FwData.CreateEntry(new() { Id = history.B, LexemeForm = { { "en", $"b{_number}" } } });
        await FwData.CreateEntry(new() { Id = history.Old, LexemeForm = { { "en", $"old{_number}" } } });
        var word = await FwData.CreateEntry(new()
        {
            Id = history.Word,
            LexemeForm = { { "en", $"word{_number}" } },
            MorphType = history.Start is Start.Stem or Start.NoMorphType or Start.Compound ? MorphTypeKind.Stem : MorphTypeKind.Root,
        });
        if (history.Start == Start.NoMorphType) await Write(() => LexWord(history).LexemeFormOA.MorphTypeRA = null);
        if (history.Start is Start.OldComplexForm or Start.Compound)
            await FwData.CreateComplexFormComponent(new() { Id = Guid.NewGuid(), ComplexFormEntryId = word.Id, ComponentEntryId = history.Old });
        if (history.Start == Start.Compound) await FwData.AddComplexFormType(word.Id, _compound.Id);
    }

    private Task Do(Edit edit, History history) => edit switch
    {
        Edit.LiteAddsA => Change(_lite, history, w => w.Components.Add(Component(history, history.A))),
        Edit.LiteAddsBFirst => Change(_lite, history, w => w.Components.Insert(0, Component(history, history.B))),
        Edit.LiteAddsCompound => Change(_lite, history, w => w.ComplexFormTypes.Add(_compound)),
        Edit.LiteRemovesComponents => Change(_lite, history, w => w.Components.Clear()),
        Edit.LiteRemovesTypes => Change(_lite, history, w => w.ComplexFormTypes.Clear()),
        Edit.LiteMakesPhrase => Change(_lite, history, w => w.MorphType = MorphTypeKind.Phrase),
        Edit.OldAppAddsA => Change(Crdt, history, w => w.Components.Add(Component(history, history.A))),
        Edit.OldAppAddsB => Change(Crdt, history, w => w.Components.Add(Component(history, history.B))),
        Edit.FlexAddsA => FlexAdds(history, history.A),
        Edit.FlexAddsB => FlexAdds(history, history.B),
        Edit.FlexRemovesComponents => Write(() => LexWord(history).ComplexFormEntryRefs.FirstOrDefault()?.ComponentLexemesRS.Clear()),
        Edit.FlexRemovesTypes => FlexRemovesTypes(history),
        _ => throw new ArgumentOutOfRangeException(nameof(edit)),
    };

    private static ComplexFormComponent Component(History history, Guid component) =>
        new() { Id = Guid.NewGuid(), ComplexFormEntryId = history.Word, ComponentEntryId = component };

    private static async Task Change(IMiniLcmApi api, History history, Action<Entry> change)
    {
        var before = (await api.GetEntry(history.Word))!;
        var after = before.Copy();
        change(after);
        if (after.Components.DistinctBy(c => c.ComponentEntryId).Count() < after.Components.Count) return;
        if (after.ComplexFormTypes.DistinctBy(t => t.Id).Count() < after.ComplexFormTypes.Count) return;
        await api.UpdateEntry(before, after);
    }

    /// <summary>GhostLexRefSlice.AddItem, and EntrySequenceReferenceLauncher.AddNewObjectsToProperty when there is a reference already</summary>
    private Task FlexAdds(History history, Guid componentId) => Write(() =>
    {
        var word = LexWord(history);
        var component = FwData.EntriesRepository.GetObject(componentId);
        var entryRef = word.ComplexFormEntryRefs.FirstOrDefault();
        if (entryRef is null)
        {
            var services = FwData.Cache.ServiceLocator;
            entryRef = services.GetInstance<ILexEntryRefFactory>().Create();
            word.EntryRefsOS.Add(entryRef);
            entryRef.RefType = LexEntryRefTags.krtComplexForm;
            entryRef.ComplexEntryTypesRS.Add(services.GetInstance<ILexEntryTypeRepository>().GetObject(Unspecified));
            entryRef.HideMinorEntry = 0;
            word.ChangeRootToStem();
        }
        if (entryRef.ComponentLexemesRS.Contains(component)) return;
        entryRef.ComponentLexemesRS.Add(component);
        if (entryRef.PrimaryLexemesRS.Count == 0) entryRef.PrimaryLexemesRS.Add(component);
        if (!entryRef.ShowComplexFormsInRS.Contains(component)) entryRef.ShowComplexFormsInRS.Add(component);
    });

    /// <summary>LexEntryChangeHandler.Fixup gives it the unspecified type when the user leaves the word</summary>
    private Task FlexRemovesTypes(History history) => Write(() =>
    {
        if (LexWord(history).ComplexFormEntryRefs.FirstOrDefault() is not { } entryRef) return;
        entryRef.ComplexEntryTypesRS.Clear();
        entryRef.ComplexEntryTypesRS.Add(FwData.Cache.ServiceLocator.GetInstance<ILexEntryTypeRepository>().GetObject(Unspecified));
    });

    private ILexEntry LexWord(History history) => FwData.EntriesRepository.GetObject(history.Word);

    private async Task Write(Action action) => await FwData.Cache.DoUsingNewOrCurrentUOW("Edit", "Undo edit", () =>
    {
        action();
        return ValueTask.CompletedTask;
    });

    private async Task<SyncResult> Sync() => await fixture.SyncService.Sync(Crdt, FwData, await fixture.RegenerateAndGetSnapshot());

    private record Side(string Components, string Types, MorphTypeKind MorphType);
    private record WordState(Side Lite, Side FwData);

    private async Task<Dictionary<Guid, WordState>> State(History[] histories)
    {
        var lite = await Crdt.GetAllEntries().ToDictionaryAsync(e => e.Id);
        var fwData = await FwData.GetAllEntries().ToDictionaryAsync(e => e.Id);
        return histories.ToDictionary(h => h.Word, h => new WordState(ToSide(lite[h.Word]), ToSide(fwData[h.Word])));

        static Side ToSide(Entry entry) => new(
            string.Join(' ', entry.Components.Select(c => c.ComponentHeadword?.TrimEnd("0123456789".ToCharArray()))),
            string.Join(", ", entry.ComplexFormTypes.Select(t => t.Name["en"]).Order()),
            entry.MorphType);
    }
}
