using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>What happens to a variant's references in FieldWorks when its main entries go away and come back, in one sync or in many</summary>
[Trait("Category", "Integration")]
public class VariantReferenceHistoriesTests(SyncFixture fixture, ITestOutputHelper output) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private static readonly Guid Free = LexEntryTypeTags.kguidLexTypFreeVar;
    private static readonly Guid Dialectal = LexEntryTypeTags.kguidLexTypDialectalVar;
    private FwDataMiniLcmApi FwData => fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => fixture.CrdtApi;
    private Entry _a = null!, _b = null!, _variant = null!;

    public async Task InitializeAsync()
    {
        fixture.DeleteSyncSnapshot();
        (_a, _b, _variant) = (await NewEntry("a"), await NewEntry("b"), await NewEntry("variant"));
    }

    public async Task DisposeAsync()
    {
        foreach (var entry in await FwData.GetAllEntries().ToArrayAsync()) await FwData.DeleteEntry(entry.Id);
        foreach (var entry in await Crdt.GetAllEntries().ToArrayAsync()) await Crdt.DeleteEntry(entry.Id);
        fixture.DeleteSyncSnapshot();
    }

    [Fact]
    public async Task AReferenceWhoseCommentWasCleared_GoesWithTheMainEntry()
    {
        await FwData.CreateVariant(Link(_a, "comment"));
        InFwData(() => SetComment(References.Single(), ""));
        await Import();

        await Crdt.DeleteEntry(_a.Id);
        await Sync();

        Described().Should().BeEmpty();
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkMovedToAnotherMainEntry_WhenTheOldOneIsDeletedToo_LeavesNothingBehind(bool toSense)
    {
        await FwData.CreateVariant(Link(_a, "comment", Free));
        await Import();
        var link = (await Crdt.GetEntry(_variant.Id))!.VariantOf.Single();

        await Crdt.DeleteVariant(link);
        await Crdt.CreateVariant(link with { MainEntryId = _b.Id, MainSenseId = toSense ? _b.Senses[0].Id : null });
        await Crdt.DeleteEntry(_a.Id);
        await Sync();

        Described().Should().Equal(toSense ? "[b's sense] F comment" : "[b] F comment");
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMergeInLiteAndItsUndo_LeaveNoEmptyReference(bool isVariantOfBoth)
    {
        await FwData.CreateVariant(Link(_a, "comment", Free));
        if (isVariantOfBoth) await FwData.CreateVariant(Link(_b, "other", Dialectal));
        await Import();
        var (source, target) = ((await Crdt.GetEntry(_a.Id))!, (await Crdt.GetEntry(_b.Id))!);

        await Crdt.MergeEntries(source, target, target);
        await Sync();
        Described().Should().Equal(isVariantOfBoth ? "[b] DF other; comment" : "[b] F comment");
        await ShouldBeInSync();

        await Crdt.UndoMergeEntries(_a.Id);
        await Sync();
        Described().Order().Should().Equal(isVariantOfBoth ? new[] { "[a] F comment", "[b] D other" } : ["[a] F comment"]);
        await ShouldBeInSync();
    }

    [Fact]
    public async Task AMainEntryThatIsAlsoAComponent_ComesBackInBothReferences()
    {
        await FwData.AddComplexFormType(_variant.Id, (await FwData.GetComplexFormTypes().FirstAsync()).Id);
        await FwData.CreateComplexFormComponent(ComplexFormComponent.FromEntries(_variant, _a));
        await FwData.CreateVariant(Link(_a, "comment", Free));
        await Import();
        var (before, references) = (Described(), References.ToArray());

        await Crdt.DeleteEntry(_a.Id);
        await Sync();
        References.Should().Equal(references).And.OnlyContain(r => r.ComponentLexemesRS.Count == 0);
        await Restore(_a);
        await Sync();

        References.Should().Equal(references);
        Described().Should().Equal(before);
        await ShouldBeInSync();
    }

    [Fact]
    public async Task AReferenceToTwoEntries_BothDeletedAndRestored_LeavesNoEmptyReference()
    {
        await FwData.CreateVariant(Link(_a, "comment", Free));
        InFwData(() => References.Single().ComponentLexemesRS.Add(FwData.EntriesRepository.GetObject(_b.Id)));
        await Import();

        await Crdt.DeleteEntry(_a.Id);
        await Sync();
        Described().Should().Equal("[b] F comment");
        await Crdt.DeleteEntry(_b.Id);
        await Sync();
        Described().Should().Equal("[] F comment");
        await Restore(_a);
        await Restore(_b);
        await Sync();

        Described().Should().BeEquivalentTo("[a] F comment", "[b] F comment");
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMeaningThatMovedIntoAWordThatWasDeletedAndRestored_FillsItsReferenceAgain(bool syncTheMoveFirst)
    {
        await FwData.CreateVariant(Link(_a, "comment", Free) with { MainSenseId = _a.Senses[0].Id });
        await Import();
        var reference = References.Single();
        Described().Should().Equal("[a's sense] F comment");

        await Crdt.MoveSense(_b.Id, _a.Senses[0].Id, new BetweenPosition(_b.Senses[0].Id, null), MoveKind.Reparent);
        if (syncTheMoveFirst) await Sync();
        await Crdt.DeleteEntry(_b.Id);
        await Sync();
        References.Should().Equal(reference);
        Described().Should().Equal("[] F comment");
        await Restore(_b);
        await Sync();

        References.Should().Equal(reference);
        Described().Should().Equal("[b's sense] F comment");
        await ShouldBeInSync();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task RandomHistories_LoseNothingAndDoubleNothing(int seed)
    {
        var random = new Random(seed);
        await FwData.CreateVariant(Link(_a, "comment", Free));
        await FwData.CreateVariant(Link(_b, "other", Dialectal));
        await Import();
        for (var round = 0; round < 12; round++)
        {
            var before = References.Select(r => (Reference: r, IsLinked: r.ComponentLexemesRS.Count > 0)).ToArray();
            List<string> edits = [];
            var unlinked = false;
            for (var i = random.Next(1, 4); i > 0; i--)
            {
                if (await Edit(random, $"{round}.{i}") is not { } edit) continue;
                edits.Add(edit);
                unlinked |= edit.Contains("unlink");
            }
            // What FieldWorks' users wrote on references that nobody sees in Lite
            var emptyBefore = References.Where(r => r.ComponentLexemesRS.Count == 0).Select(r => (Reference: r, Text: Describe(r))).ToArray();
            var beforeSync = string.Join(" | ", Described());
            await Sync();
            output.WriteLine($"{round}: {string.Join(", ", edits)}\n    {beforeSync}\n    {string.Join(" | ", Described())}");

            before.Where(r => !r.IsLinked || !unlinked).Should().OnlyContain(r => r.Reference.IsValidObject);
            foreach (var (reference, text) in emptyBefore)
            {
                // Filled by a link that says at least the same, or untouched
                if (reference.ComponentLexemesRS.Count == 0) Describe(reference).Should().Be(text);
                else Describe(reference).Should().EndWith(text.Split(' ')[^1]);
            }
            foreach (var added in References.Where(r => before.All(b => b.Reference != r)))
            {
                References.Where(r => r.ComponentLexemesRS.Count == 0 && Comment(r) == Comment(added) && r.VariantEntryTypesRS.All(added.VariantEntryTypesRS.Contains))
                    .Should().BeEmpty("the new {0} should have filled it", Describe(added));
            }
            await ShouldBeInSync();
        }
    }

    private async Task<string?> Edit(Random random, string text)
    {
        var main = random.Next(2) == 0 ? _a : _b;
        var isInLite = await Crdt.GetEntry(main.Id) is not null;
        var isInFieldWorks = FwData.EntriesRepository.TryGetObject(main.Id, out var lexMain);
        var link = (await Crdt.GetEntry(_variant.Id))!.VariantOf.FirstOrDefault(l => l.MainEntryId == main.Id);
        var linked = References.FirstOrDefault(r => lexMain is not null && r.ComponentLexemesRS.Contains(lexMain));
        var empty = References.FirstOrDefault(r => r.ComponentLexemesRS.Count == 0);
        var type = random.Next(2) == 0 ? Free : Dialectal;
        switch (random.Next(10))
        {
            case 0 when isInLite:
                await Crdt.DeleteEntry(main.Id);
                return $"Lite deletes {main.Headword()}";
            case 1 when isInFieldWorks:
                InFwData(() => lexMain!.Delete());
                return $"FieldWorks deletes {main.Headword()}";
            case 2 or 3 when !isInLite:
                await Restore(main);
                return $"Lite restores {main.Headword()}";
            case 4 when link is not null:
                await Crdt.AddVariantType(link, type);
                return $"Lite adds a type to {main.Headword()}";
            case 5 when link is not null:
                await Crdt.UpdateVariant(link, link with { Comment = Rich("Lite" + text) });
                return $"Lite comments on {main.Headword()}";
            case 6 when linked is not null:
                InFwData(() => SetComment(linked, "FieldWorks" + text));
                return $"FieldWorks comments on {main.Headword()}";
            case 7 when link is not null:
                await Crdt.DeleteVariant(link);
                return $"Lite unlinks {main.Headword()}";
            case 8 when link is null && isInLite:
                await Crdt.CreateVariant(Link(main, random.Next(2) == 0 ? null : "comment", type));
                return $"Lite links {main.Headword()}";
            case 9 when empty is not null && isInFieldWorks:
                InFwData(() => empty.ComponentLexemesRS.Add(lexMain!));
                return $"FieldWorks fills a reference with {main.Headword()}";
            default: return null;
        }
    }

    private Task<Entry> NewEntry(string headword) =>
        FwData.CreateEntry(new() { LexemeForm = { { "en", headword } }, Senses = [new Sense { Gloss = { { "en", headword } } }] });

    private Variant Link(Entry main, string? comment = null, params Guid[] types) => Variant.FromEntries(_variant, main) with
    {
        Types = [.. types.Select(t => new VariantTypeRef { Id = t })],
        Comment = comment is null ? new() : Rich(comment)
    };

    private static RichMultiString Rich(string text) => new() { { "en", new RichString(text, "en") } };

    private IList<ILexEntryRef> References => FwData.EntriesRepository.GetObject(_variant.Id).EntryRefsOS;
    private string[] Described() => [.. References.Select(Describe)];

    private static string Describe(ILexEntryRef reference)
    {
        var targets = reference.ComponentLexemesRS.Select(c => c is ILexSense sense ? sense.Entry.HeadWord.Text + "'s sense" : ((ILexEntry)c).HeadWord.Text);
        var types = reference.VariantEntryTypesRS.Select(t => t.Guid == Free ? "F" : t.Guid == Dialectal ? "D" : "?").Order();
        return $"[{string.Join(", ", targets)}] {string.Concat(types)} {Comment(reference)}";
    }

    private static string? Comment(ILexEntryRef reference) => reference.Summary.AnalysisDefaultWritingSystem.Text;

    private void SetComment(ILexEntryRef reference, string text) =>
        reference.Summary.set_String(FwData.Cache.DefaultAnalWs, TsStringUtils.MakeString(text, FwData.Cache.DefaultAnalWs));

    private void InFwData(Action action) =>
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("Do", "Undo", FwData.Cache.ActionHandlerAccessor, action);

    private async Task Restore(Entry entry) =>
        (await fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(entry.Id)).LeftOut.Should().BeEmpty();

    private async Task Import()
    {
        await fixture.SyncService.Import(Crdt, FwData);
        await fixture.RegenerateAndGetSnapshot();
    }

    private async Task<(int, int)> Sync()
    {
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project);
        var result = await fixture.SyncService.Sync(Crdt, FwData, snapshot!);
        await fixture.RegenerateAndGetSnapshot();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private async Task ShouldBeInSync()
    {
        SyncTests.AssertSnapshotsAreEquivalent(await FwData.TakeProjectSnapshot(), await Crdt.TakeProjectSnapshot());
        (await Sync()).Should().Be((0, 0));
    }
}
