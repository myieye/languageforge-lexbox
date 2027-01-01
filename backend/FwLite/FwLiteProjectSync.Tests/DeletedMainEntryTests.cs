using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// What is left of a variant's reference in FieldWorks when its main entry is deleted, and what becomes of it when that entry comes back.
/// Every history also runs on a second pair of entries with liblcm alone: that is what FieldWorks makes of it.
/// </summary>
[Trait("Category", "Integration")]
public class DeletedMainEntryTests(SyncFixture fixture) : IClassFixture<SyncFixture>
{
    private static readonly Guid Free = LexEntryTypeTags.kguidLexTypFreeVar;
    private static readonly Guid Spelling = LexEntryTypeTags.kguidLexTypSpellingVar;

    private FwDataMiniLcmApi FwData => fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => fixture.CrdtApi;

    public enum Side { FieldWorks, Lite }

    public record Edit(Side Side, bool OfType)
    {
        public override string ToString() => $"{Side} {(OfType ? "type" : "comment")}";
    }

    /// <summary>First and last are edits of a link, Between one of the reference that is left in FieldWorks</summary>
    public record History(Edit? First, Side Deleter, Edit? Between, bool Restored, Edit? Last)
    {
        public Pair Pair { get; set; } = null!;
        public Pair Control { get; set; } = null!;
        public Variant LiteLink { get; set; } = null!;
    }

    public record Pair(Entry Main, Entry Variant, ILexEntryRef Ref);

    private static IEnumerable<History> Histories()
    {
        Edit?[] fieldWorks = [null, new(Side.FieldWorks, false), new(Side.FieldWorks, true)];
        Edit?[] all = [.. fieldWorks, new(Side.Lite, false), new(Side.Lite, true)];
        return from first in all
               from deleter in Enum.GetValues<Side>()
               from between in fieldWorks.Take(2)
               from after in all.Select(last => (Restored: true, Last: last)).Prepend((false, null))
               select new History(first, deleter, between, after.Restored, after.Last);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryHistory(bool syncAfterDelete)
    {
        var histories = Histories().ToArray();
        foreach (var history in histories) (history.Pair, history.Control) = (await NewPair("lite"), await NewPair("control"));
        fixture.DeleteSyncSnapshot();
        await fixture.SyncService.Import(Crdt, FwData);
        await fixture.RegenerateAndGetSnapshot();

        foreach (var h in histories)
        {
            await Do(h, h.First);
            h.LiteLink = await LinkOf(Crdt, h);
        }
        foreach (var h in histories)
        {
            InFwData(() => Lex(h.Control.Main).Delete());
            if (h.Deleter == Side.Lite) await Crdt.DeleteEntry(h.Pair.Main.Id);
            else InFwData(() => Lex(h.Pair.Main).Delete());
        }
        if (syncAfterDelete) await Sync();
        foreach (var h in histories.Where(h => h.Between is not null)) await Do(h, h.Between);
        if (!syncAfterDelete) await Sync();
        foreach (var h in histories.Where(h => h.Restored))
        {
            // As a FLEx user would do it: a new entry, chosen in the reference that lost the old one
            InFwData(() => h.Control.Ref.ComponentLexemesRS.Add(NewLexEntry(h.Control.Main.Headword())));
            var main = await Crdt.CreateEntry(new() { LexemeForm = h.Pair.Main.LexemeForm.Copy() });
            await Crdt.CreateVariant(h.LiteLink with { Id = Guid.NewGuid(), MainEntryId = main.Id });
            await Do(h, h.Last);
            h.LiteLink = await LinkOf(Crdt, h);
        }
        var before = histories.Select(h => Refs(h.Pair).Single()).ToArray();
        await Sync();

        foreach (var (h, emptied) in histories.Zip(before))
        {
            var refs = Refs(h.Pair);
            var control = Refs(h.Control).Single();
            // Sync deletes a main entry without the edits that Lite made to its links since the last sync
            var losesEdit = h is { First.Side: Side.Lite };
            if (!losesEdit && !h.Restored) refs.Should().Equal([control], "{0}", h);
            if (!h.Restored)
            {
                refs.Should().Equal([emptied], "{0}", h);
                (await Crdt.GetEntry(h.Pair.Variant.Id))!.VariantOf.Should().BeEmpty();
                continue;
            }
            var link = Describe(h.LiteLink);
            // FieldWorks' own texts and types stay, on a reference beside the link when the link doesn't have them
            var linkHasAll = emptied.Comment == link.Comment && emptied.Types.All(link.Types.Contains);
            refs.Should().BeEquivalentTo(linkHasAll ? [link] : new[] { emptied, link }, "{0}", h);
            if (h is { First: null, Between: null } and ({ Last: null } or { Last.Side: Side.Lite, Last.OfType: true })) refs.Should().Equal([control], "{0}", h);
            Describe(await LinkOf(Crdt, h)).Should().Be(link, "{0}", h);
        }

        var synced = histories.Select(h => string.Join(" + ", Refs(h.Pair).AsEnumerable())).ToArray();
        (await Sync()).Should().Be(new SyncResult(0, 0));
        histories.Select(h => string.Join(" + ", Refs(h.Pair).AsEnumerable())).Should().Equal(synced);
    }

    private record RefState(bool Linked, string Types, string? Comment, bool Hidden);

    private async Task<Pair> NewPair(string name)
    {
        var main = await FwData.CreateEntry(new() { LexemeForm = { { "en", name + " main" } }, Senses = [new Sense { Gloss = { { "en", "main" } } }] });
        var variant = await FwData.CreateEntry(new() { LexemeForm = { { "en", name + " variant" } } });
        await FwData.CreateVariant(Variant.FromEntries(variant, main) with
        {
            Types = [new() { Id = Free }],
            HideMinorEntry = true,
            Comment = new() { { "en", new RichString("a comment", "en") } }
        });
        return new(main, variant, Lex(variant).EntryRefsOS.Single());
    }

    private async Task Do(History h, Edit? edit)
    {
        if (edit is null) return;
        var comment = $"{edit.Side} comment";
        InFwData(() => EditRef(h.Control.Ref));
        if (edit.Side == Side.FieldWorks)
        {
            // Sync can have replaced the reference, and a user would edit the one that is linked, if any
            var refs = Lex(h.Pair.Variant).EntryRefsOS;
            InFwData(() => { if ((refs.FirstOrDefault(r => r.ComponentLexemesRS.Count > 0) ?? refs.FirstOrDefault()) is { } entryRef) EditRef(entryRef); });
            return;
        }
        var link = await LinkOf(Crdt, h);
        if (edit.OfType) await Crdt.AddVariantType(link, Spelling);
        else await Crdt.UpdateVariant(link, link with { Comment = new() { { "en", new RichString(comment, "en") } } });

        void EditRef(ILexEntryRef entryRef)
        {
            if (!edit.OfType) entryRef.Summary.set_String(FwData.Cache.DefaultAnalWs, TsStringUtils.MakeString(comment, FwData.Cache.DefaultAnalWs));
            else if (entryRef.VariantEntryTypesRS.All(t => t.Guid != Spelling)) entryRef.VariantEntryTypesRS.Add((ILexEntryType)FwData.Cache.ServiceLocator.GetObject(Spelling));
        }
    }

    private static async Task<Variant> LinkOf(CrdtMiniLcmApi api, History h) => (await api.GetEntry(h.Pair.Variant.Id))!.VariantOf.Single();

    private RefState[] Refs(Pair pair) => [.. Lex(pair.Variant).EntryRefsOS.Select(r =>
        Describe(r.ComponentLexemesRS.Count > 0, r.VariantEntryTypesRS.Select(t => t.Guid), r.Summary.AnalysisDefaultWritingSystem.Text, r.HideMinorEntry != 0))];

    private static RefState Describe(Variant link) =>
        Describe(true, link.Types.Select(t => t.Id), link.Comment["en"].GetPlainText(), link.HideMinorEntry);

    private static RefState Describe(bool linked, IEnumerable<Guid> types, string? comment, bool hidden) =>
        new(linked, string.Join(' ', types.Select(t => t == Free ? "F" : "S").Order()), comment, hidden);

    private ILexEntry Lex(Entry entry) => FwData.EntriesRepository.GetObject(entry.Id);

    private ILexEntry NewLexEntry(string form)
    {
        var entry = FwData.Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create();
        entry.LexemeFormOA = FwData.Cache.ServiceLocator.GetInstance<IMoStemAllomorphFactory>().Create();
        entry.LexemeFormOA.Form.set_String(FwData.Cache.DefaultVernWs, TsStringUtils.MakeString(form, FwData.Cache.DefaultVernWs));
        return entry;
    }

    private void InFwData(Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", FwData.Cache.ActionHandlerAccessor, action);

    private async Task<SyncResult> Sync()
    {
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project);
        var result = await fixture.SyncService.Sync(Crdt, FwData, snapshot!);
        await fixture.RegenerateAndGetSnapshot();
        return result;
    }
}
