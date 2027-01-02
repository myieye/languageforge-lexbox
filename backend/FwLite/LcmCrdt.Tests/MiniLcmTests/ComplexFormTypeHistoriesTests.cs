using MiniLcm.Tests;
using MiniLcm.Wrappers;

namespace LcmCrdt.Tests.MiniLcmTests;

/// <summary>Every pair of edits of a word's complex form types and components, by one person and by two people offline.</summary>
public class ComplexFormTypeHistoriesTests : IAsyncLifetime
{
    private enum Start { Unspecified, Compound, CompoundAndIdiom, NoComponent, OldWithoutType }

    private enum Edit
    {
        RemoveTypes, RemoveCompound, RemoveIdiom, AddCompound, AddUnspecified, OnlyIdiom, OnlyUnspecified,
        RemoveComponents, RemoveTypesAndComponents, AddComponent, DeleteWord,
    }

    private static readonly Guid Unspecified = MiniLcmApiComplexFormDefaultsWrapper.UnspecifiedComplexFormTypeId;
    private static readonly Guid Compound = Guid.NewGuid();
    private static readonly Guid Idiom = Guid.NewGuid();
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly (Start Start, Edit First, Edit Second)[] Histories =
    [
        .. from start in Enum.GetValues<Start>()
           from first in Enum.GetValues<Edit>()
           from second in Enum.GetValues<Edit>()
           select (start, first, second)
    ];

    private readonly MiniLcmApiFixture _mine = MiniLcmApiFixture.Create(projectId: ProjectId);
    private readonly MiniLcmApiFixture _theirs = MiniLcmApiFixture.Create(seedWs: false, projectId: ProjectId);
    private readonly Dictionary<Guid, ComplexFormType> _types = [];
    private Entry _component = null!;
    private Entry _otherComponent = null!;

    public async Task InitializeAsync()
    {
        await _mine.InitializeAsync();
        await _theirs.InitializeAsync();
        foreach (var (id, name) in new[] { (Unspecified, "Unspecified Complex Form"), (Compound, "Compound"), (Idiom, "Idiom") })
            _types[id] = await _mine.Api.CreateComplexFormType(new() { Id = id, Name = new() { { "en", name } } });
        _component = await _mine.Api.CreateEntry(new() { LexemeForm = { { "en", "component" } } });
        _otherComponent = await _mine.Api.CreateEntry(new() { LexemeForm = { { "en", "other component" } } });
    }

    public async Task DisposeAsync()
    {
        await _theirs.DisposeAsync();
        await _mine.DisposeAsync();
    }

    [Fact]
    public async Task OnePerson_GetsTheTypesTheyChoseOrUnspecified()
    {
        var api = PersonOn(_mine);
        var problems = new List<string>();
        foreach (var history in Histories)
        {
            var id = await Create(history.Start);
            foreach (var edit in new[] { history.First, history.Second })
            {
                if (await api.GetEntry(id) is not { } before) continue;
                await Do(edit, api, id);
                if (edit == Edit.DeleteWord) continue;
                var expected = ExpectedTypes(before, Edited(before, edit));
                var found = Types(await api.GetEntry(id));
                if (!expected.ToHashSet().SetEquals(found)) problems.Add($"{history}, {edit}: {Names(expected)} expected, {Names(found)} found");
            }
        }
        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task TwoPeopleOffline_AgreeAndKeepAType()
    {
        var ids = new List<Guid>();
        foreach (var history in Histories) ids.Add(await Create(history.Start));
        await _theirs.DataModel.SyncWith(_mine.DataModel);
        var (me, them) = (PersonOn(_mine), PersonOn(_theirs));
        foreach (var (history, id) in Histories.Zip(ids))
        {
            await Do(history.First, me, id);
            await Do(history.Second, them, id);
        }

        await _theirs.DataModel.SyncWith(_mine.DataModel);

        var problems = new List<string>();
        foreach (var (history, id) in Histories.Zip(ids))
        {
            var (mine, theirs) = (await _mine.Api.GetEntry(id), await _theirs.Api.GetEntry(id));
            if ((mine is null) != (theirs is null) || !Types(mine).ToHashSet().SetEquals(Types(theirs))) problems.Add($"{history}: {Names(Types(mine))} on one device, {Names(Types(theirs))} on the other");
            if (mine is null != (history.First == Edit.DeleteWord || history.Second == Edit.DeleteWord)) problems.Add($"{history}: deleted is {mine is null}");
            if (mine is { Components.Count: > 0, ComplexFormTypes: [] } && history.Start != Start.OldWithoutType && !IsKnownLimit(history)) problems.Add($"{history}: no type");
        }
        problems.Should().BeEmpty();
    }

    /// <summary>
    /// Each sees a word that needs no "Unspecified": one removes one of two types and the other the other one,
    /// or one removes the type of a word that isn't a complex form and the other makes it one,
    /// or one makes a complex form a simple word and the other adds a component. It ends up like an old complex form.
    /// </summary>
    private static bool IsKnownLimit((Start Start, Edit First, Edit Second) history)
    {
        Edit[] edits = [history.First, history.Second];
        if (edits.Contains(Edit.AddComponent) && edits.Contains(Edit.RemoveTypesAndComponents)) return true;
        return history.Start switch
        {
            Start.CompoundAndIdiom => edits.Contains(Edit.RemoveIdiom) && edits.Any(e => e is Edit.RemoveCompound or Edit.OnlyIdiom),
            Start.NoComponent => edits.Contains(Edit.AddComponent) && edits.Any(e => e is Edit.RemoveTypes or Edit.RemoveCompound),
            _ => false,
        };
    }

    private static IMiniLcmApi PersonOn(MiniLcmApiFixture device) => TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(device.Api, null!);

    private async Task<Guid> Create(Start start)
    {
        var word = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "word" } } };
        if (start != Start.NoComponent) word.Components = [ComplexFormComponent.FromEntries(word, _component)];
        word.ComplexFormTypes = start switch
        {
            Start.Unspecified => [_types[Unspecified]],
            Start.Compound or Start.NoComponent => [_types[Compound]],
            Start.CompoundAndIdiom => [_types[Compound], _types[Idiom]],
            _ => [],
        };
        await _mine.Api.CreateEntry(word);
        return word.Id;
    }

    private async Task Do(Edit edit, IMiniLcmApi api, Guid id)
    {
        if (edit == Edit.DeleteWord)
        {
            await api.DeleteEntry(id);
            return;
        }
        var before = (await api.GetEntry(id))!;
        await api.UpdateEntry(before, Edited(before, edit));
    }

    private Entry Edited(Entry before, Edit edit)
    {
        var after = before.Copy();
        switch (edit)
        {
            case Edit.RemoveTypes: after.ComplexFormTypes = []; break;
            case Edit.RemoveCompound: after.ComplexFormTypes.RemoveAll(t => t.Id == Compound); break;
            case Edit.RemoveIdiom: after.ComplexFormTypes.RemoveAll(t => t.Id == Idiom); break;
            case Edit.AddCompound: Add(Compound); break;
            case Edit.AddUnspecified: Add(Unspecified); break;
            case Edit.OnlyIdiom: after.ComplexFormTypes = [_types[Idiom]]; break;
            case Edit.OnlyUnspecified: after.ComplexFormTypes = [_types[Unspecified]]; break;
            case Edit.RemoveComponents: after.Components = []; break;
            case Edit.RemoveTypesAndComponents: (after.ComplexFormTypes, after.Components) = ([], []); break;
            case Edit.AddComponent when after.Components.All(c => c.ComponentEntryId != _otherComponent.Id):
                after.Components.Add(ComplexFormComponent.FromEntries(after, _otherComponent));
                break;
        }
        return after;

        void Add(Guid type)
        {
            if (after.ComplexFormTypes.All(t => t.Id != type)) after.ComplexFormTypes.Add(_types[type]);
        }
    }

    private static Guid[] ExpectedTypes(Entry before, Entry after)
    {
        var (old, chosen) = (Types(before), Types(after));
        if (before.Components.Count == 0 && after.Components.Count > 0 && chosen.Length == 0) return [Unspecified];
        // An old word without a type stays so until somebody edits its types. One that loses its components too is no complex form any more
        if (before.Components.Count > 0 && after.Components.Count > 0 && chosen.Length == 0 && old.Length > 0) return [Unspecified];
        return old is [var only] && only == Unspecified && chosen.Length > 1 ? [.. chosen.Except([Unspecified])] : chosen;
    }

    private static Guid[] Types(Entry? entry) => [.. entry?.ComplexFormTypes.Select(t => t.Id) ?? []];

    private string Names(IEnumerable<Guid> types) => $"[{string.Join(", ", types.Select(t => _types[t].Name["en"]))}]";
}
