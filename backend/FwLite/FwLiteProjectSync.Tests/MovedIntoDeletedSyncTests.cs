using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;

namespace FwLiteProjectSync.Tests;

/// <summary>Somebody moves a sense or example in FW Lite into something that somebody else deletes in FieldWorks before the next sync.</summary>
[Trait("Category", "Integration")]
public class MovedIntoDeletedSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly Dictionary<string, Guid> _ids = [];
    private readonly BetweenPosition _last = new(null, null);

    private IMiniLcmApi FwData => fixture.FwDataApi;
    private IMiniLcmApi Crdt => fixture.CrdtApi;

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

    /// <summary>It used to be deleted on both sides, with everything in it.</summary>
    [Fact]
    public async Task ASenseGoesToAnEntry_ThatFieldWorksDeletes()
    {
        await Import("From(moved:example stays)", "Into(own last)");

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), Id("last")), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        await SyncShouldGive("From(stays) Into(own moved:example last)");
    }

    [Fact]
    public async Task AnExampleGoesToASense_ThatFieldWorksDeletes()
    {
        await Import("Word(from:moved:stays into last)");

        await Crdt.MoveExampleSentence(Id("Word"), Id("into"), Id("moved"), _last, MoveKind.Reparent);
        await FwData.DeleteSense(Id("Word"), Id("into"));

        await SyncShouldGive("Word(from:stays into:moved last)");
    }

    [Fact]
    public async Task AnExampleGoesToAnEntry_ThatFieldWorksDeletes()
    {
        await Import("Word(from:moved:stays)", "Into(own:kept)");

        await Crdt.MoveExampleSentence(Id("Into"), Id("own"), Id("moved"), new BetweenPosition(Id("kept"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        await SyncShouldGive("Into(own:kept:moved) Word(from:stays)");
    }

    /// <summary>The entry has the example before and after, but in another sense, which is gone in FieldWorks</summary>
    [Fact]
    public async Task AnExampleGoesToAnotherSense_AndFieldWorksMovesOnlyTheFirstOneOut()
    {
        await Import("Word(from:moved:stays into)", "Other(own)");

        await Crdt.MoveExampleSentence(Id("Word"), Id("into"), Id("moved"), _last, MoveKind.Reparent);
        await FwData.MoveSense(Id("Other"), Id("from"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Word"));

        await SyncShouldGive("Other(own from:stays) Word(into:moved)");
    }

    /// <summary>There is nothing to keep the entry or sense for</summary>
    [Fact]
    public async Task FieldWorksMovesItToo_AndDeletesWhereFwLitePutIt()
    {
        await Import("From(sense source:example)", "Into(own)", "Third(other third)");

        await Crdt.MoveSense(Id("Into"), Id("sense"), _last, MoveKind.Reparent);
        await Crdt.MoveExampleSentence(Id("Third"), Id("other"), Id("example"), _last, MoveKind.Reparent);
        await FwData.MoveSense(Id("Third"), Id("sense"), new BetweenPosition(Id("third"), null), MoveKind.Reparent);
        await FwData.MoveExampleSentence(Id("Third"), Id("third"), Id("example"), _last, MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));
        await FwData.DeleteSense(Id("Third"), Id("other"));

        await SyncShouldGive("From(source) Third(third:example sense)");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatOnlyLostASense_OrIsDeletedOnBothSides_StaysDeleted(bool isDeletedOnBothSides)
    {
        await Import("From(moved stays)", "Into(own)");

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        if (isDeletedOnBothSides) await Crdt.DeleteEntry(Id("Into"));
        await FwData.DeleteEntry(Id(isDeletedOnBothSides ? "Into" : "From"));

        await SyncShouldGive(isDeletedOnBothSides ? "From(stays)" : "Into(own moved)");
    }

    [Fact]
    public async Task TheEntryComesBackWithItsLinks()
    {
        await Import("From(moved stays)", "Into(own)", "Part()", "Whole()");
        await Component("Into", "Part");
        await Component("Whole", "Into", "own");
        await Sync();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        await SyncShouldGive("From(stays) Into(own moved) Part() Whole() Into>Part Whole>own");
    }

    [Fact]
    public async Task TheSenseComesBackWithItsLinks()
    {
        await Import("Word(from:moved into)", "Whole()");
        await Component("Whole", "Word", "into");
        await Sync();

        await Crdt.MoveExampleSentence(Id("Word"), Id("into"), Id("moved"), _last, MoveKind.Reparent);
        await FwData.DeleteSense(Id("Word"), Id("into"));

        await SyncShouldGive("Whole() Word(from into:moved) Whole>into");
    }

    /// <summary>The link names the entry of the sense too, and FieldWorks refuses one with the wrong entry</summary>
    [Fact]
    public async Task TheEntryComesBackWithALink_ToASenseThatFieldWorksMoved()
    {
        await Import("From(moved stays)", "Into(own)", "Part(part)", "Third(third)");
        await Component("Into", "Part", "part");
        await Sync();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.MoveSense(Id("Third"), Id("part"), new BetweenPosition(Id("third"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        await SyncShouldGive("From(stays) Into(own moved) Part() Third(third part) Into>part");
    }

    /// <summary>It goes along with the sense, so there is nothing to keep the entry for</summary>
    [Fact]
    public async Task AnExampleGoesToASense_ThatFieldWorksMovesOutOfTheEntryItDeletes()
    {
        await Import("Word(from:moved)", "Into(own gone)", "Third(third)");

        await Crdt.MoveExampleSentence(Id("Into"), Id("own"), Id("moved"), _last, MoveKind.Reparent);
        await FwData.MoveSense(Id("Third"), Id("own"), new BetweenPosition(Id("third"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));

        await SyncShouldGive("Third(third own:moved) Word(from)");
    }

    [Fact]
    public async Task ARestoredComponent_GetsItsPlaceBack()
    {
        await Import("From(moved stays)", "Into(own)", "Other()", "Whole()");
        await Component("Whole", "Into", "own");
        await Component("Whole", "Other");
        await Sync();

        await Crdt.MoveSense(Id("Into"), Id("moved"), new BetweenPosition(Id("own"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("Into"));
        await Sync();

        foreach (var api in new[] { FwData, Crdt })
            (await api.GetEntry(Id("Whole")))!.Components.Select(c => c.ComponentEntryId).Should().Equal(Id("Into"), Id("Other"));
    }

    private Guid Id(string name)
    {
        if (!_ids.TryGetValue(name, out var id)) _ids[name] = id = Guid.NewGuid();
        return id;
    }

    /// <param name="entries">For example <c>Entry(sense:example:example sense)</c></param>
    private async Task Import(params string[] entries)
    {
        foreach (var entry in entries)
        {
            var (name, senses) = (entry[..entry.IndexOf('(')], entry[(entry.IndexOf('(') + 1)..^1].Split(' ', StringSplitOptions.RemoveEmptyEntries));
            await FwData.CreateEntry(new Entry { Id = Id(name), LexemeForm = { ["en"] = name }, Senses = [.. senses.Select(sense => NewSense(sense.Split(':')))] });
        }
        await fixture.SyncService.Import(fixture.CrdtApi, fixture.FwDataApi);
        await fixture.RegenerateAndGetSnapshot();

        Sense NewSense(string[] names) => new()
        {
            Id = Id(names[0]), Gloss = { ["en"] = names[0] },
            ExampleSentences = [.. names[1..].Select(name => new ExampleSentence { Id = Id(name), Sentence = { ["en"] = new RichString(name, "en") } })]
        };
    }

    private async Task Component(string complexForm, string component, string? sense = null) =>
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries((await FwData.GetEntry(Id(complexForm)))!, (await FwData.GetEntry(Id(component)))!, sense is null ? null : Id(sense)));

    private async Task<SyncResult> Sync()
    {
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(fixture.FwDataApi.Project);
        var result = await fixture.SyncService.Sync(fixture.CrdtApi, fixture.FwDataApi, snapshot!);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }

    private async Task SyncShouldGive(string expected)
    {
        await Sync();
        (await Show(FwData)).Should().Be(expected);
        SyncTests.AssertSnapshotsAreEquivalent(await FwData.TakeProjectSnapshot(), await Crdt.TakeProjectSnapshot());
        (await Sync()).Should().Be(new SyncResult(0, 0), "the next sync has nothing to do");
        (await Show(Crdt)).Should().Be(expected);
    }

    private async Task<string> Show(IMiniLcmApi api)
    {
        var names = _ids.ToDictionary(id => id.Value, id => id.Key);
        var entries = (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => names[e.Id], StringComparer.Ordinal).ToArray();
        return string.Join(' ',
        [
            .. entries.Select(e => $"{names[e.Id]}({string.Join(' ', e.Senses.Select(s => string.Join(':', s.ExampleSentences.Select(x => names[x.Id]).Prepend(names[s.Id]))))})"),
            .. entries.SelectMany(e => e.Components).Select(c => $"{names[c.ComplexFormEntryId]}>{names[c.ComponentSenseId ?? c.ComponentEntryId]}").Order(StringComparer.Ordinal)
        ]);
    }
}
