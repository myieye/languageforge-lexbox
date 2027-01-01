using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes.Merging;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using LcmCrdt.Changes;
using LexCore.Sync;
using LexCore.Utils;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// The words are A(a1:ea a2), B(b1:eb b2) and C(c1:ec), in both projects. What can go wrong, and must not:
/// a merged word is deleted in FieldWorks, a deleted word takes the meanings that were merged into it along,
/// and what was chosen in Lite is overwritten.
/// </summary>
[Trait("Category", "Integration")]
public class MergeSyncTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private static readonly Guid Dialectal = LexEntryTypeTags.kguidLexTypDialectalVar;
    private static readonly Guid Spelling = LexEntryTypeTags.kguidLexTypSpellingVar;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"), Sense("b2"));
        await CreateEntry(FwData, "C", Sense("c1", "ec"));
        await Import();
    }

    #region From Lite

    [Fact]
    public async Task WhatOnlyFieldWorksKnows_GoesAlong_OverFourSyncs()
    {
        IWfiMorphBundle bundle = null!;
        FwData.Do(() =>
        {
            var a = LexEntry("A");
            var allomorph = Create<IMoStemAllomorphFactory>().Create();
            a.AlternateFormsOS.Add(allomorph);
            allomorph.Form.SetVernacularDefaultWritingSystem("allomorph");
            a.PronunciationsOS.Add(Create<ILexPronunciationFactory>().Create());
            a.EtymologyOS.Add(Create<ILexEtymologyFactory>().Create());
            FwData.Cache.LangProject.LexDbOA.ReferencesOA ??= Create<ICmPossibilityListFactory>().Create();
            var type = Create<ILexRefTypeFactory>().Create();
            FwData.Cache.LangProject.LexDbOA.ReferencesOA.PossibilitiesOS.Add(type);
            type.MappingType = (int)LexRefTypeTags.MappingTypes.kmtSensePair;
            var relation = Create<ILexReferenceFactory>().Create();
            type.MembersOC.Add(relation);
            relation.TargetsRS.Add(LexSense("a1"));
            relation.TargetsRS.Add(LexSense("c1"));
            var word = Create<IWfiWordformFactory>().Create(TsStringUtils.MakeString("A", FwData.Cache.DefaultVernWs));
            var analysis = Create<IWfiAnalysisFactory>().Create();
            word.AnalysesOC.Add(analysis);
            bundle = Create<IWfiMorphBundleFactory>().Create();
            analysis.MorphBundlesOS.Add(bundle);
            bundle.MorphRA = a.LexemeFormOA;
            bundle.SenseRA = LexSense("a1");
        });

        await MergeInLite("A", "B", ("a1", "b1"));

        for (var i = 0; i < 4; i++) (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");
        var b = LexEntry("B");
        Allomorphs(b).Should().BeEquivalentTo("A", "allomorph");
        b.PronunciationsOS.Should().ContainSingle();
        b.EtymologyOS.Should().ContainSingle();
        LexSense("c1").LexSenseReferences.Single().TargetsRS.Should().BeEquivalentTo([LexSense("b1"), LexSense("c1")]);
        bundle.SenseRA.Should().Be(LexSense("b1"));
        bundle.MorphRA.Owner.Should().Be(b);
    }

    /// <summary>
    /// A known limit: nothing says afterwards what came from which word. The app says so before the undo.
    /// The meanings do take all of theirs back, because they were only moved
    /// </summary>
    [Fact]
    public async Task UndoAfterASync_LeavesWhatOnlyFieldWorksKnowsOfTheWord_WithTheOtherOne()
    {
        var ws = FwData.Cache.DefaultAnalWs;
        FwData.Do(() =>
        {
            LexEntry("A").PronunciationsOS.Add(Create<ILexPronunciationFactory>().Create());
            LexEntry("A").Bibliography.set_String(ws, "of A");
            LexSense("a1").AnthroNote.set_String(ws, "of a1");
        });
        await MergeInLite("A", "B");
        await SyncTwice();
        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb b2) C(c1:ec)");
        LexSense("a1").AnthroNote.get_String(ws).Text.Should().Be("of a1");
        LexEntry("A").PronunciationsOS.Should().BeEmpty();
        LexEntry("B").PronunciationsOS.Should().ContainSingle();
        LexEntry("B").Bibliography.get_String(ws).Text.Should().Be("of A");
        Allomorphs(LexEntry("B")).Should().Equal("A");
    }

    /// <summary>liblcm repoints them. Their own sync is on another branch</summary>
    [Fact]
    public async Task ReversalEntries_GoAlong()
    {
        IReversalIndexEntry reversal = null!;
        FwData.Do(() =>
        {
            var index = Create<IReversalIndexRepository>().FindOrCreateIndexForWs(FwData.Cache.DefaultAnalWs);
            reversal = Create<IReversalIndexEntryFactory>().Create();
            index.EntriesOC.Add(reversal);
            foreach (var name in new[] { "a1", "a2" }) reversal.SensesRS.Add(LexSense(name));
        });

        await MergeInLite("A", "B", ("a1", "b1"));
        await SyncTwice();

        reversal.SensesRS.Should().BeEquivalentTo([LexSense("b1"), LexSense("a2")]);
    }

    /// <summary>
    /// Lite keeps the link of the merged meaning for an undo, and shows it as one to the meaning that stays. So FieldWorks' changes have to apply to both.
    /// The letters are the meanings that FieldWorks links in the end, and what is left after an undo
    /// </summary>
    [Theory]
    [InlineData("a1", "b1", "a1")]
    [InlineData("a1", "", "")]
    [InlineData("a1 a2", "a2", "a2")]
    [InlineData("a1 b1", "b1", "a1 b1")]
    [InlineData("a1 b1", "", "")]
    [InlineData("a1 a2", "a2 b1 b2", "a1 a2 b2")]
    public async Task ReversalLinks_AreAsInFieldWorks(string before, string after, string undone)
    {
        IReversalIndexEntry reversal = null!;
        FwData.Do(() =>
        {
            var index = Create<IReversalIndexRepository>().FindOrCreateIndexForWs(FwData.Cache.DefaultAnalWs);
            reversal = Create<IReversalIndexEntryFactory>().Create();
            index.EntriesOC.Add(reversal);
            foreach (var name in Names(before)) reversal.SensesRS.Add(LexSense(name));
        });
        await Sync();
        await MergeInLite("A", "B", ("a1", "b1"));
        await SyncTwice();
        FwData.Do(() =>
        {
            reversal.SensesRS.Clear();
            foreach (var name in Names(after)) reversal.SensesRS.Add(LexSense(name));
        });

        await SyncTwice();
        (await Shown()).Should().BeEquivalentTo(Names(after));

        await Crdt.UndoMergeEntries(Id("A"));
        await SyncTwice();
        Names(undone).Except(await Shown()).Should().BeEmpty();
        if (!Names(after).Contains("b1")) (await Shown()).Should().NotContain("a1");

        string[] Names(string names) => names.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        async Task<IEnumerable<string>> Shown()
        {
            var rows = await Crdt.GetReversalIndexRows("en", [reversal.Guid]);
            return rows.SelectMany(r => r.Words).Select(w => base.Names[w.SenseId]);
        }
    }

    [Fact]
    public async Task ChosenValues_Win_AlsoBlank()
    {
        await Edit(FwData, "A", e => (e.CitationForm["en"], e.Note["en"], e.LiteralMeaning["en"], e.Senses[0].Gloss["en"]) =
            ("A citation", new RichString("A note", "en"), new RichString("A literal", "en"), "a gloss"));
        await Edit(FwData, "B", e => e.Note["en"] = new RichString("B note", "en"));
        await Sync();

        await MergeInLite("A", "B", result =>
        {
            result.LexemeForm["en"] = "A";
            result.Note["en"] = new RichString("chosen", "en");
            result.Senses[0].Gloss["en"] = "b1; a gloss";
        }, ("a1", "b1"));

        for (var i = 0; i < 2; i++)
        {
            await SyncTwice();
            var b = await Entry(FwData, "B");
            b.LexemeForm["en"].Should().Be("A");
            b.CitationForm.Values.Should().BeEmpty();
            b.LiteralMeaning.Should().BeEmpty();
            b.Note["en"].GetPlainText().Should().Be("chosen");
            b.Senses[0].Gloss["en"].Should().Be("b1; a gloss");
            Allomorphs(LexEntry("B")).Should().Equal("B");
        }
    }

    [Fact]
    public async Task Links_KeepTheirTypesAndComments()
    {
        foreach (var name in new[] { "V", "W", "X" }) await CreateEntry(FwData, name, Sense(name.ToLower() + "1"));
        await VariantLink(FwData, "V", "A", null, "from A", Dialectal);
        await VariantLink(FwData, "V", "B", null, "from B", Spelling);
        await VariantLink(FwData, "W", "A", "a1", "to a1", Dialectal);
        await VariantLink(FwData, "A", "C", null, "of C", Spelling);
        await Component(FwData, "W", "A");
        await Component(FwData, "X", "A", "a1");
        await Component(FwData, "X", "B", "b1");
        await Component(FwData, "V", "A", "a2");
        await Component(FwData, "B", "A");
        await Sync();

        await MergeInLite("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec) V(v1) W(w1) X(x1) V>a2 W>B X>b1 B~C V~B W~b1");
        var link = (await Entry(FwData, "V")).VariantOf.Single();
        link.Types.Select(t => t.Id).Should().BeEquivalentTo([Dialectal, Spelling]);
        link.Comment["en"].GetPlainText().Should().Be("from B; from A");
        (await Entry(FwData, "W")).VariantOf.Single().Comment["en"].GetPlainText().Should().Be("to a1");
    }

    /// <summary>Of two links that become the same, either can come first</summary>
    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public async Task ARepeatedLink_GetsTheTypesAndCommentOfBoth(string source, string into)
    {
        await CreateEntry(FwData, "V");
        await VariantLink(FwData, "V", "A", null, "from A", Dialectal);
        await VariantLink(FwData, "V", "B", null, "from B", Spelling);
        await Sync();

        await MergeInLite(source, into);
        await SyncTwice();

        var link = (await Entry(FwData, "V")).VariantOf.Single();
        link.Types.Select(t => t.Id).Should().BeEquivalentTo([Dialectal, Spelling]);
        link.Comment["en"].GetPlainText().Should().Be($"from {into}; from {source}");
    }

    /// <summary>"Unspecified" stands for no type, so it goes when the other link has a real one. Not when somebody chose both for one link</summary>
    [Theory]
    [InlineData("unspecified", "dialectal", "dialectal", false)]
    [InlineData("dialectal", "unspecified", "dialectal", false)]
    [InlineData("unspecified", "unspecified", "unspecified", false)]
    [InlineData("unspecified", "", "unspecified", false)]
    [InlineData("unspecified", "dialectal unspecified", "dialectal unspecified", false)]
    [InlineData("spelling", "dialectal unspecified", "dialectal spelling unspecified", false)]
    [InlineData("unspecified", "dialectal", "dialectal", true)]
    [InlineData("dialectal", "unspecified", "dialectal", true)]
    [InlineData("unspecified", "unspecified", "unspecified", true)]
    [InlineData("unspecified", "", "unspecified", true)]
    [InlineData("unspecified", "dialectal unspecified", "dialectal unspecified", true)]
    [InlineData("spelling", "dialectal unspecified", "dialectal spelling unspecified", true)]
    public async Task ARepeatedLink_IsNotUnspecifiedBesideARealType(string typesOfA, string typesOfB, string expected, bool inFieldWorks)
    {
        await CreateEntry(FwData, "V");
        await VariantLink(FwData, "V", "A", null, null, TypeIds(typesOfA));
        await VariantLink(FwData, "V", "B", null, null, TypeIds(typesOfB));
        await VariantLink(FwData, "A", "C", null, null, TypeIds(typesOfA));
        await VariantLink(FwData, "B", "C", null, null, TypeIds(typesOfB));
        await Sync();

        if (inFieldWorks) MergeInFieldWorks("A", "B");
        else
        {
            await MergeInLite("A", "B");
            await AssertTypes(Crdt);
        }

        await SyncTwice();
        await AssertTypes(Crdt);
        await AssertTypes(FwData);

        async Task AssertTypes(IMiniLcmApi api)
        {
            foreach (var name in new[] { "V", "B" })
                (await Entry(api, name)).VariantOf.Single().Types.Select(t => t.Id).Should().BeEquivalentTo(TypeIds(expected), name);
        }

        static Guid[] TypeIds(string types) =>
        [
            .. types.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(type => type switch
            {
                "dialectal" => Dialectal,
                "spelling" => Spelling,
                _ => VariantTypeRef.UnspecifiedId
            })
        ];
    }

    [Fact]
    public async Task Pictures_GoAlong()
    {
        await AddPicture(FwData, "a1", "p1");
        await AddPicture(FwData, "a2", "p2");
        await AddPicture(FwData, "b1", "p3");
        await Sync();

        await MergeInLite("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea+p3+p1 b2 a2+p2) C(c1:ec)");
    }

    [Fact]
    public async Task AChain_EndsInTheLastWord()
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        await MergeInLite("B", "C", ("b1", "c1"));

        (await SyncTwice()).Should().Be("C(c1:ec:eb:ea b2 a2)");
        Allomorphs(LexEntry("C")).Should().BeEquivalentTo("A", "B");
    }

    [Fact]
    public async Task SeveralWords_CanBeMergedIntoOne()
    {
        await MergeInLite("A", "C", ("a1", "c1"));
        await MergeInLite("B", "C", ("b1", "a2"));

        (await SyncTwice()).Should().Be("C(c1:ec:ea a2:eb b2)");
        Allomorphs(LexEntry("C")).Should().BeEquivalentTo("A", "B");
    }

    [Fact]
    public async Task TheRemainingWordAndMeaning_CanBeNew()
    {
        await CreateEntry(Crdt, "N", Sense("n1", "en"), Sense("n2"));
        await MergeInLite("A", "N", ("a1", "n1"));

        (await SyncTwice()).Should().Be("B(b1:eb b2) C(c1:ec) N(n1:en:ea n2 a2)");
        Allomorphs(LexEntry("N")).Should().Equal("A");
    }

    [Fact]
    public async Task AWordThatFieldWorksNeverHad_CanBeMerged()
    {
        await CreateEntry(Crdt, "N", Sense("n1", "en"), Sense("n2"));
        await MergeInLite("N", "A", ("n1", "a1"));

        (await SyncTwice()).Should().Be("A(a1:ea:en a2 n2) B(b1:eb b2) C(c1:ec)");
    }

    [Fact]
    public async Task UndoneBeforeTheSync_ChangesNothing()
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb b2) C(c1:ec)");
    }

    /// <summary>Somebody who didn't know of the merge added a picture to a1. That brings a1 back beside b1, without its example, picture, comment and link</summary>
    /// <summary>B is a complex form and a variant of a1, which the merge puts into B itself. Neither side shows such a link, and it is there again when a1 leaves</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ALinkToAMeaningThatComesIntoTheLinkingWord_IsHiddenUntilItLeaves(bool inLite, bool syncedBefore)
    {
        await Component(FwData, "B", "A", "a1");
        await VariantLink(FwData, "B", "A", "a1");
        await Sync();
        var before = await ShouldBeInSync();
        before.Should().Contain("B>a1").And.Contain("B~a1");

        if (inLite) await MergeInLite("A", "B");
        else MergeInFieldWorks("A", "B");
        if (syncedBefore) (await SyncTwice()).Should().NotContain("a1 B").And.NotContain("B>").And.NotContain("B~");

        await (inLite ? Crdt : (IMiniLcmApi)FwData).MoveSense(Id("C"), Id("a1"), new BetweenPosition(null, null), MoveKind.Reparent);
        await Sync(); // FieldWorks lost the link when it merged, and gives a new complex form a type
        (await SyncTwice()).Should().Contain("B>a1").And.Contain("B~a1");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UndoneAfterALatePicture(bool syncedBefore)
    {
        await AddPicture(FwData, "a1", "p");
        await VariantLink(FwData, "C", "A", "a1");
        await Sync();
        await Comment("a1", "ta1");
        await MergeInLite("A", "B", ("a1", "b1"));
        await Fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(),
            new CreateSensePictureChange(new Picture { Id = New("late"), MediaUri = MediaUri.NotFound }, Id("a1")));
        if (syncedBefore) (await SyncTwice()).Should().Be("B(b1:eb:ea+p+late b2 a2) C(c1:ec) C~b1");

        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea+p+late a2) B(b1:eb b2) C(c1:ec) C~a1");
        (await SubjectOf("ta1")).Should().Be("a1");
    }

    /// <summary>All that went to B was deleted with it, on both sides</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UndoneAfterFieldWorksDeletedTheRemainingWord(bool combined)
    {
        await VariantLink(FwData, "C", "A", "a1", "a comment", Dialectal);
        await AddPicture(FwData, "a1", "p");
        await Sync();
        await MergeInLite("A", "B", combined ? [("a1", "b1")] : []);
        await SyncTwice();
        await FwData.DeleteEntry(Id("B"));
        (await SyncTwice()).Should().Be("C(c1:ec)");

        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea+p a2) C(c1:ec) C~a1");
        (await Entry(FwData, "C")).VariantOf.Single().Comment["en"].GetPlainText().Should().Be("a comment");
    }

    /// <summary>The sync puts it into what stays, because that is where FieldWorks gets it with the merge</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UndoneAfterFieldWorksAddedSomethingToTheMergedWord(bool chain)
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        if (chain) await MergeInLite("B", "C");
        await AddSense(FwData, "A", Sense("new", "enew"));
        await AddSense(FwData, "B", Sense("newb"));
        await FwData.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("late"), Sentence = { { "en", new RichString("late", "en") } } });
        (await SyncTwice()).Should().NotContain("A(").And.ContainAll("new:enew", ":late", "newb");

        if (chain) await Crdt.UndoMergeEntries(Id("B"));
        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea:late a2 new:enew) B(b1:eb b2 newb) C(c1:ec)");
    }

    [Fact]
    public async Task UndoneAfterTheSync_BringsTheWordBack()
    {
        await VariantLink(FwData, "C", "A", "a1", "a comment", Dialectal);
        await AddPicture(FwData, "a1", "p");
        await Sync();
        await MergeInLite("A", "B", result => result.LexemeForm["en"] = "A", ("a1", "b1"));
        await SyncTwice();

        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea+p a2) B(b1:eb b2) C(c1:ec) C~a1");
        (await Entry(FwData, "A")).LexemeForm["en"].Should().Be("A");
        (await Entry(FwData, "B")).LexemeForm["en"].Should().Be("B");
        (await Entry(FwData, "C")).VariantOf.Single().Comment["en"].GetPlainText().Should().Be("a comment");
    }

    [Fact]
    public async Task MoreThan100Changes()
    {
        await CreateEntry(FwData, "M", [.. Enumerable.Range(1, 120).Select(i => Sense("m" + i))]);
        await Sync();

        await MergeInLite("M", "B");

        (await SyncTwice()).Should().Be($"A(a1:ea a2) B(b1:eb b2 {string.Join(' ', Enumerable.Range(1, 120).Select(i => "m" + i))}) C(c1:ec)");
    }

    /// <summary>The usual case is the same word twice</summary>
    [Fact]
    public async Task Homographs()
    {
        foreach (var name in new[] { "H1", "H2", "H3" })
        {
            await CreateEntry(FwData, name, Sense(name.ToLower()));
            await Edit(FwData, name, e => e.LexemeForm["en"] = "same");
        }
        await SyncTwice();

        await MergeInLite("H1", "H2");

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb b2) C(c1:ec) H2(h2 h1) H3(h3)");
        new[] { LexEntry("H2").HomographNumber, LexEntry("H3").HomographNumber }.Should().BeEquivalentTo([1, 2]);
        LexEntry("H2").AlternateFormsOS.Should().BeEmpty();
    }

    [Fact]
    public async Task WhatFieldWorksChangedMeanwhile_IsKept()
    {
        await MergeInLite("A", "B", result => result.Note["en"] = new RichString("chosen", "en"), ("a1", "b1"));
        await AddSense(FwData, "A", Sense("late", "el"));
        await FwData.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("ea2"), Sentence = { { "en", new RichString("x", "en") } } });
        await Edit(FwData, "A", e => e.Senses[1].Gloss["en"] = "edited");
        await Edit(FwData, "B", e => e.CitationForm["en"] = "from FieldWorks");
        await AddPicture(FwData, "a1", "p");
        await VariantLink(FwData, "C", "A", "a1", "late link", Dialectal);
        await Component(FwData, "C", "A");

        (await SyncTwice()).Should().Be("B(b1:eb:ea:ea2+p b2 a2 late:el) C(c1:ec) C>B C~b1");
        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Be("chosen");
        b.CitationForm["en"].Should().Be("from FieldWorks");
        b.Senses.Single(s => s.Id == Id("a2")).Gloss["en"].Should().Be("edited");
    }

    /// <summary>Who merged in Lite saw the old texts. FieldWorks's newer ones come after what was chosen, or in place of the old ones in it</summary>
    [Fact]
    public async Task TextsThatFieldWorksChangedMeanwhile_AreKept()
    {
        await Edit(FwData, "A", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (new RichString("A note", "en"), new RichString("a def", "en")));
        await Edit(FwData, "B", e => (e.Note["en"], e.LiteralMeaning["en"]) = (new RichString("B note", "en"), new RichString("B literal", "en")));
        await Sync();
        await MergeInLite("A", "B", result =>
        {
            result.Note["en"] = new RichString("B note; A note", "en");
            result.LiteralMeaning.Remove("en");
            result.Senses[0].Definition["en"] = new RichString("a def", "en");
        }, ("a1", "b1"));
        await Edit(FwData, "A", e =>
        {
            (e.Note["en"], e.LiteralMeaning["en"]) = (new RichString("new A note", "en"), new RichString("new literal", "en"));
            (e.Senses[0].Gloss["en"], e.Senses[0].Definition["en"]) = ("new gloss", new RichString("new def", "en"));
        });

        for (var i = 0; i < 2; i++)
        {
            await SyncTwice();
            var b = await Entry(FwData, "B");
            b.Note["en"].GetPlainText().Should().Be("B note; new A note");
            b.LiteralMeaning["en"].GetPlainText().Should().Be("new literal");
            b.Senses[0].Gloss["en"].Should().Be("b1; new gloss");
            b.Senses[0].Definition["en"].GetPlainText().Should().Be("new def");
        }
    }

    /// <summary>It only changed the text of the word that stays. What was joined to that in Lite can't be lost with it</summary>
    [Fact]
    public async Task ATextOfTheRemainingOne_ThatFieldWorksChangedMeanwhile()
    {
        foreach (var (entry, sense) in new[] { ("A", "a1"), ("B", "b1") })
            await Edit(FwData, entry, e => (e.Note["en"], e.Senses[0].Definition["en"]) = (new RichString(entry + " note", "en"), new RichString(sense + " def", "en")));
        await Sync();
        await MergeInLite("A", "B", result => (result.Note["en"], result.Senses[0].Gloss["en"], result.Senses[0].Definition["en"]) =
            (new RichString("B note; A note", "en"), "b1; a1", new RichString("a1 def", "en")), ("a1", "b1"));
        await Edit(FwData, "B", e => (e.Note["en"], e.Senses[0].Gloss["en"], e.Senses[0].Definition["en"]) =
            (new RichString("new B note", "en"), "new b1", new RichString("new b1 def", "en")));

        await SyncTwice();

        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Be("new B note; A note");
        b.Senses[0].Gloss["en"].Should().Be("new b1; a1");
        b.Senses[0].Definition["en"].GetPlainText().Should().Be("new b1 def", "the old text wasn't kept, so both changed it and FieldWorks wins");
    }

    /// <summary>Lite chose one of the two, and it only starts with the same word</summary>
    [Fact]
    public async Task ATextOfTheRemainingOne_ThatIsAWordInTheChosenOne()
    {
        await Edit(FwData, "A", e => (e.Senses[0].Gloss["en"], e.Senses[0].Definition["en"]) = ("cat food", new RichString("cat food", "en")));
        await Edit(FwData, "B", e => (e.Senses[0].Gloss["en"], e.Senses[0].Definition["en"]) = ("cat", new RichString("cat", "en")));
        await Sync();
        await MergeInLite("A", "B", result => (result.Senses[0].Gloss["en"], result.Senses[0].Definition["en"]) = ("cat food", new RichString("cat food", "en")), ("a1", "b1"));
        await Edit(FwData, "B", e => (e.Senses[0].Gloss["en"], e.Senses[0].Definition["en"]) = ("dog", new RichString("dog", "en")));

        await SyncTwice();

        var b1 = (await Entry(FwData, "B")).Senses[0];
        b1.Gloss["en"].Should().Be("dog");
        b1.Definition["en"].GetPlainText().Should().Be("dog");
    }

    /// <summary>It was the other one's text too, and nobody changed that</summary>
    [Fact]
    public async Task ATextThatBothHad_StaysWhenFieldWorksChangedOne()
    {
        await Edit(FwData, "A", e => e.Senses[0].Gloss["en"] = "b1");
        await Sync();
        await MergeInLite("A", "B", ("a1", "b1"));
        await Edit(FwData, "A", e => e.Senses[0].Gloss["en"] = "new");

        await SyncTwice();

        (await Entry(FwData, "B")).Senses[0].Gloss["en"].Should().Be("b1; new");
    }

    [Fact]
    public async Task ATextThatFieldWorksChangedInBothMeanwhile()
    {
        await MergeInLite("A", "B", result => result.Note["en"] = new RichString("chosen", "en"));
        await Edit(FwData, "A", e => e.Note["en"] = new RichString("FieldWorks A", "en"));
        await Edit(FwData, "B", e => e.Note["en"] = new RichString("FieldWorks B", "en"));

        await SyncTwice();

        (await Entry(Crdt, "B")).Note["en"].GetPlainText().Should().Be("FieldWorks B; FieldWorks A");
    }

    /// <summary>The form of the first word would be overwritten if the second one were merged last</summary>
    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    public async Task AChainWithTheHeadwordOfAMergedWord_KeepsEveryForm(string headword)
    {
        await MergeInLite("A", "B", result => result.LexemeForm["en"] = headword);
        await MergeInLite("B", "C", result => result.LexemeForm["en"] = headword);

        await SyncTwice();

        string[] forms = [LexEntry("C").LexemeFormOA.Form.VernacularDefaultWritingSystem.Text, .. Allomorphs(LexEntry("C"))];
        forms[0].Should().Be(headword);
        forms.Should().BeEquivalentTo("A", "B", "C");
    }

    /// <summary>
    /// MergeObject throws for this kind of field. FLEx can't make one, but there will be other reasons to throw.
    /// What only FieldWorks knows about the merged one stays with it.
    /// </summary>
    [Theory]
    [InlineData("LexEntry")]
    [InlineData("LexSense")]
    public async Task AMergeThatLiblcmRefuses_DoesntStopTheSync(string owner)
    {
        var field = Create<IFwMetaDataCacheManaged>().AddCustomField(owner, "Pronunciation", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
        FwData.Do(() =>
        {
            FwData.Cache.DomainDataByFlid.MakeNewObject(LexPronunciationTags.kClassId, owner == "LexEntry" ? LexEntry("A").Hvo : LexSense("a1").Hvo, field, -2);
            LexEntry("A").PronunciationsOS.Add(Create<ILexPronunciationFactory>().Create());
        });
        await Component(FwData, "A", "C");
        await Sync();
        await Comment("A", "tA");
        await MergeInLite("A", "B", ("a1", "b1"));

        await Sync();
        LexEntry("A").PronunciationsOS.Should().ContainSingle();

        (await SyncTwice()).Should().Be(owner == "LexEntry"
            ? "A() B(b1:eb:ea b2 a2) C(c1:ec) B>C"
            : "A(a1) B(b1:eb:ea b2 a2) C(c1:ec) B>C");
        (await SubjectOf("tA")).Should().Be("B");
    }

    /// <summary>The user is told how many changes were made in FieldWorks</summary>
    [Theory]
    [InlineData("LexEntry")]
    [InlineData("LexSense")]
    public async Task ARefusedMerge_IsNotCountedAsAChange(string owner)
    {
        var field = Create<IFwMetaDataCacheManaged>().AddCustomField(owner, "Refused", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
        await CreateEntry(FwData, "X", Sense("x1"));
        await CreateEntry(FwData, "Y", Sense("y1"));
        var refused = owner == "LexEntry" ? (ICmObject)LexEntry("X") : LexSense("x1");
        FwData.Do(() => FwData.Cache.DomainDataByFlid.MakeNewObject(LexPronunciationTags.kClassId, refused.Hvo, field, -2));
        await Sync();
        await MergeInLite("X", "Y", ("x1", "y1"));

        // Without the word, its meaning can still be merged. When both are refused, it was one merge
        (await Sync()).Should().Be(new SyncResult(0, owner == "LexEntry" ? 1 : 0, RefusedMerges: 1));

        (await Show(FwData)).Should().Be("A(a1:ea a2) B(b1:eb b2) C(c1:ec) " + (owner == "LexEntry" ? "X() Y(y1)" : "X(x1) Y(y1)"));
        // They come back, which is counted then, and is in the activity
        (await Sync()).Should().Be(new SyncResult(1, 0));
        var activity = await Fixture.Services.GetRequiredService<HistoryService>().ProjectActivity(take: 1);
        activity.SelectMany(a => a.Changes).Should().Contain(c => c.Entity.EntityId == Id("X"));
        await ShouldBeInSync();
    }

    [Fact]
    public async Task RefusedMergesOfTwoWords_AreCountedEach()
    {
        var field = Create<IFwMetaDataCacheManaged>().AddCustomField("LexEntry", "RefusedWord", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
        foreach (var name in new[] { "X", "Y", "Z" }) await CreateEntry(FwData, name);
        FwData.Do(() =>
        {
            foreach (var name in new[] { "X", "Y" })
                FwData.Cache.DomainDataByFlid.MakeNewObject(LexPronunciationTags.kClassId, LexEntry(name).Hvo, field, -2);
        });
        await Sync();
        await MergeInLite("X", "Z");
        await MergeInLite("Y", "Z");
        await MergeInLite("A", "B");

        (await Sync()).RefusedMerges.Should().Be(2);

        (await Sync()).RefusedMerges.Should().Be(0, "it is said once");
    }

    /// <summary>Without any change counted, FwHeadless doesn't send the project</summary>
    [Fact]
    public async Task WhatIsCreatedForARefusedMerge_IsCounted()
    {
        var metaData = Create<IFwMetaDataCacheManaged>();
        var onEntry = metaData.AddCustomField("LexEntry", "RefusedEntry", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
        var onSense = metaData.AddCustomField("LexSense", "RefusedSense", CellarPropertyType.OwningAtomic, LexPronunciationTags.kClassId);
        await CreateEntry(FwData, "X", Sense("x1"));
        await CreateEntry(FwData, "Y", Sense("y1"));
        FwData.Do(() =>
        {
            FwData.Cache.DomainDataByFlid.MakeNewObject(LexPronunciationTags.kClassId, LexEntry("X").Hvo, onEntry, -2);
            FwData.Cache.DomainDataByFlid.MakeNewObject(LexPronunciationTags.kClassId, LexSense("x1").Hvo, onSense, -2);
        });
        await Sync();
        await MergeInLite("X", "Y", ("x1", "y1"));
        await FwData.DeleteSense(Id("Y"), Id("y1"));

        var result = await Sync();

        (await Show(FwData)).Should().EndWith("X(x1) Y(y1)");
        result.FwdataChanges.Should().BeGreaterThan(0);
    }

    /// <summary>Having another writing system in common doesn't count</summary>
    [Fact]
    public async Task SeveralWordsWithTheHeadwordOfOne_KeepEveryForm()
    {
        if ((await FwData.GetWritingSystems()).Vernacular.All(ws => ws.WsId.Code != "fr"))
            await FwData.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "fr", Name = "fr", Abbreviation = "fr", Font = "Arial", Type = WritingSystemType.Vernacular });
        await Edit(FwData, "A", e => e.LexemeForm["fr"] = "same");
        await Sync();
        await MergeInLite("A", "C", result => result.LexemeForm["fr"] = "same");
        await MergeInLite("B", "C", result => result.LexemeForm["en"] = "B");

        await SyncTwice();

        LexEntry("C").LexemeFormOA.Form.VernacularDefaultWritingSystem.Text.Should().Be("B");
        Allomorphs(LexEntry("C")).Should().BeEquivalentTo("A", "C");
    }

    /// <summary>Both links become the same one, and FieldWorks changed the one that goes</summary>
    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public async Task ARepeatedLink_ThatFieldWorksChangedMeanwhile(string source, string into)
    {
        await CreateEntry(FwData, "V");
        await VariantLink(FwData, "V", "A", null, "from A", Dialectal);
        await VariantLink(FwData, "V", "B", null, "from B", Spelling);
        await Sync();
        await MergeInLite(source, into);
        var link = (await Entry(FwData, "V")).VariantOf.Single(v => v.MainEntryId == Id("A"));
        await FwData.UpdateVariant(link, link with { Comment = new() { { "en", new RichString("edited", "en") } } });

        await SyncTwice();

        link = (await Entry(FwData, "V")).VariantOf.Single();
        link.Types.Select(t => t.Id).Should().BeEquivalentTo([Dialectal, Spelling]);
        link.Comment["en"].GetPlainText().Split("; ").Should().BeEquivalentTo("edited", "from B");
    }

    /// <summary>FieldWorks still has both links, and somebody gives the one that goes another type there</summary>
    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public async Task ARepeatedLink_WhoseTypeFieldWorksChangedMeanwhile(string source, string into)
    {
        var added = (await FwData.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", "added" } } })).Id;
        await CreateEntry(FwData, "V");
        await VariantLink(FwData, "V", "A", null, null, Dialectal);
        await VariantLink(FwData, "V", "B", null, null, Spelling);
        await Sync();
        await MergeInLite(source, into);
        var link = (await Entry(FwData, "V")).VariantOf.Single(v => v.MainEntryId == Id(source));
        await FwData.UpdateVariant(link, link with { Types = [new() { Id = added }] });

        await SyncTwice();

        (await Entry(FwData, "V")).VariantOf.Single().Types.Select(t => t.Id).Should().BeEquivalentTo([added, into == "A" ? Dialectal : Spelling]);
    }

    [Fact]
    public async Task ARepeatedLink_ThatLiteChangedAfterTheMerge()
    {
        await CreateEntry(FwData, "V");
        await VariantLink(FwData, "V", "A", null, "from A", Dialectal);
        await VariantLink(FwData, "V", "B", null, "from B", Spelling);
        await Sync();
        await MergeInLite("A", "B");
        var link = (await Entry(Crdt, "V")).VariantOf.Single();
        await Crdt.UpdateVariant(link, link with { Comment = new() { { "en", new RichString("chosen", "en") } } });

        await SyncTwice();

        (await Entry(FwData, "V")).VariantOf.Single().Comment["en"].GetPlainText().Should().Be("chosen");
    }

    /// <summary>liblcm deleted the grammatical info, but left it in the other word, which then had an object that didn't exist</summary>
    [Fact]
    public async Task GrammaticalInfoOfAnotherWord()
    {
        await AddSense(FwData, "C", Sense("c2"));
        await Sync();
        FwData.Do(() =>
        {
            foreach (var name in new[] { "a1", "b1", "c1" }) LexSense(name).SandboxMSA = new SandboxGenericMSA { MsaType = MsaType.kStem };
            LexSense("a2").SandboxMSA = new SandboxGenericMSA { MsaType = MsaType.kUnclassified };
            LexSense("b2").MorphoSyntaxAnalysisRA = LexSense("c1").MorphoSyntaxAnalysisRA;
            LexSense("c2").MorphoSyntaxAnalysisRA = LexSense("a2").MorphoSyntaxAnalysisRA;
            var info = LexSense("a1").MorphoSyntaxAnalysisRA;
            LexEntry("C").MorphoSyntaxAnalysesOC.Add(info);
        });
        await MergeInLite("A", "B", ("a1", "b2"), ("a2", "b1"));

        await SyncTwice();

        foreach (var entry in FwData.EntriesRepository.AllInstances())
        {
            entry.MorphoSyntaxAnalysesOC.Should().OnlyContain(m => m.IsValidObject);
            entry.AllSenses.Where(s => s.MorphoSyntaxAnalysisRA != null).Should().OnlyContain(s => s.MorphoSyntaxAnalysisRA.Owner == entry);
        }
        foreach (var name in new[] { "b1", "b2", "c1", "c2" }) LexSense(name).MorphoSyntaxAnalysisRA.Should().NotBeNull();
    }

    /// <summary>liblcm never comes back from a loop, and the second merge asks it about links</summary>
    [Fact]
    public async Task ALinkMadeInFieldWorksMeanwhile_ClosesALoop_BeforeAnotherMerge()
    {
        await CreateEntry(FwData, "D", Sense("d1"));
        await CreateEntry(FwData, "V", Sense("v1"));
        await Component(FwData, "V", "D");
        await Component(FwData, "C", "B");
        await Sync();
        await MergeInLite("A", "B");
        await MergeInLite("D", "B");
        await Component(FwData, "A", "C");

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2 d1) C(c1:ec) V(v1) C>B V>B");
    }

    [Fact]
    public async Task ALinkThatFieldWorksChangedOrRemovedMeanwhile()
    {
        await VariantLink(FwData, "C", "A", "a1", null, Dialectal);
        await Component(FwData, "C", "A");
        await Sync();
        await MergeInLite("A", "B", ("a1", "b1"));
        var link = (await Entry(FwData, "C")).VariantOf.Single();
        await FwData.UpdateVariant(link, link with { Comment = new() { { "en", new RichString("edited", "en") } } });
        await FwData.DeleteComplexFormComponent((await Entry(FwData, "C")).Components.Single());

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec) C~b1");
        (await Entry(FwData, "C")).VariantOf.Single().Comment["en"].GetPlainText().Should().Be("edited");
    }

    /// <summary>An affix can't be merged with a stem in Lite. Refusing it here would stop every later sync</summary>
    [Fact]
    public async Task FieldWorksMadeItAnAffixMeanwhile()
    {
        await MergeInLite("A", "B");
        FwData.Do(() =>
        {
            var suffix = Create<IMoAffixAllomorphFactory>().Create();
            LexEntry("A").LexemeFormOA = suffix;
            suffix.Form.SetVernacularDefaultWritingSystem("A");
            suffix.MorphTypeRA = Create<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphSuffix);
        });

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec)");
        (await Entry(FwData, "B")).MorphType.Should().Be(MorphTypeKind.Stem);
    }

    /// <summary>It stores the merge without knowing it: it writes the chosen values, and goes on showing both words</summary>
    [Fact]
    public async Task AnOlderFwHeadless_SyncedTheChosenValuesFirst()
    {
        await Edit(Crdt, "B", e => (e.LexemeForm["en"], e.Note["en"]) = ("A", new RichString("chosen", "en")));
        await Sync();
        await MergeInLite("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");
        (await Entry(FwData, "B")).Note["en"].GetPlainText().Should().Be("chosen");
    }

    #endregion

    #region From FieldWorks

    /// <summary>
    /// Somebody merges two words in FieldWorks and goes on working before the next sync. The word's form in the other one still tells
    /// that it was merged, so what only Lite knows of it goes along instead of being deleted with it.
    /// </summary>
    [Theory]
    [InlineData("moves one of its meanings on", "B(b1:eb:ea b2) C(c1:ec a2)")]
    [InlineData("edits the combined meaning", "B(b1:eb:ea b2 a2) C(c1:ec)")]
    [InlineData("deletes one of its meanings", "B(b1:eb:ea b2) C(c1:ec)")]
    public async Task MergedInFieldWorks_AndThenChanged_IsStillAMerge(string then, string expected)
    {
        await Sync();
        await Comment("A", "tA");
        await AddSense(Crdt, "A", Sense("a3", "ea3"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        switch (then)
        {
            case "moves one of its meanings on":
                await FwData.MoveSense(Id("C"), Id("a2"), new BetweenPosition(null, null), MoveKind.Reparent);
                break;
            case "edits the combined meaning":
                await Edit(FwData, "B", e => e.Senses[0].Gloss["en"] = "edited");
                break;
            case "deletes one of its meanings":
                await FwData.DeleteSense(Id("B"), Id("a2"));
                break;
        }

        (await SyncTwice()).Should().Be(expected.Replace("b2", "b2 a3:ea3").Replace("b2 a3:ea3 a2", "b2 a2 a3:ea3"));
        (await MergedInto("A")).Should().Be("B");
        (await SubjectOf("tA")).Should().Be("B");
    }

    [Fact]
    public async Task MergedInFieldWorks_IsMergedInLite()
    {
        await VariantLink(FwData, "C", "A", "a1", "a comment", Dialectal);
        await Component(FwData, "C", "A");
        await Sync();
        await Comment("A", "tA");
        await Comment("a1", "ta1");
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec) C>B C~b1");

        (await MergedInto("A")).Should().Be("B");
        (await SubjectOf("tA")).Should().Be("B");
        (await SubjectOf("ta1")).Should().Be("b1");
        (await Entry(Crdt, "C")).VariantOf.Single().Comment["en"].GetPlainText().Should().Be("a comment");
    }

    /// <summary>FieldWorks then has two links, and reads only the comment of the first</summary>
    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public async Task ALinkRepeatedInFieldWorks_GetsTheTypesOfBoth(string source, string into)
    {
        await CreateEntry(FwData, "V");
        await VariantLink(FwData, "V", "A", null, "from A", Dialectal);
        await VariantLink(FwData, "V", "B", null, "from B", Spelling);
        await Sync();

        MergeInFieldWorks(source, into);
        await SyncTwice();

        (await Entry(FwData, "V")).VariantOf.Single().Types.Select(t => t.Id).Should().BeEquivalentTo([Dialectal, Spelling]);
    }

    [Fact]
    public async Task WhatLiteAddedMeanwhile_GoesAlong()
    {
        await AddSense(Crdt, "A", Sense("new", "en"));
        await Crdt.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("ea2"), Sentence = { { "en", new RichString("x", "en") } } });
        await VariantLink(Crdt, "C", "A", "a1", "new link", Dialectal);
        await Component(Crdt, "C", "A");
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        // FieldWorks gives a word with a new component a type, and the next sync brings that
        await Sync();
        (await SyncTwice()).Should().Be("B(b1:eb:ea:ea2 b2 a2 new:en) C(c1:ec) C>B C~b1");
    }

    /// <summary>FieldWorks joined the old texts</summary>
    [Fact]
    public async Task TextsThatLiteChangedMeanwhile_AreKept()
    {
        await Edit(FwData, "A", e => e.Note["en"] = new RichString("A note", "en"));
        await Edit(FwData, "B", e => e.Note["en"] = new RichString("B note", "en"));
        await Sync();
        await Edit(Crdt, "A", e => (e.Note["en"], e.LiteralMeaning["en"], e.Senses[0].Gloss["en"]) = (new RichString("new A note", "en"), new RichString("new literal", "en"), "new a"));
        await Edit(Crdt, "B", e => (e.Note["en"], e.Senses[0].Gloss["en"]) = (new RichString("new B note", "en"), "new b"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        for (var i = 0; i < 2; i++)
        {
            await SyncTwice();
            var b = await Entry(FwData, "B");
            b.Note["en"].GetPlainText().Should().Be("new B note new A note");
            b.LiteralMeaning["en"].GetPlainText().Should().Be("new literal");
            b.Senses[0].Gloss["en"].Should().Be("new b; new a");
        }
    }

    /// <summary>Its meanings aren't: whoever merged it wanted to keep them</summary>
    [Fact]
    public async Task ATextOfAWordThatLiteDeleted_IsGone()
    {
        await Edit(Crdt, "A", e => e.Note["en"] = new RichString("deleted", "en"));
        await Crdt.DeleteEntry(Id("A"));
        MergeInFieldWorks("A", "B");

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec)");
        (await Entry(FwData, "B")).Note.Should().BeEmpty();
    }

    /// <summary>The second merge has to say that its author knew the first one, or it does nothing and the meaning is only deleted</summary>
    [Fact]
    public async Task MeaningsCombinedOneAfterTheOtherInFieldWorks()
    {
        await AddSense(FwData, "A", Sense("a3"));
        await Sync();
        FwData.Do(() => LexSense("a2").MergeObject(LexSense("a1"), true));
        (await SyncTwice()).Should().Be("A(a2:ea a3) B(b1:eb b2) C(c1:ec)");
        await Comment("a2", "ta2");
        FwData.Do(() => LexSense("a3").MergeObject(LexSense("a2"), true));

        (await SyncTwice()).Should().Be("A(a3:ea) B(b1:eb b2) C(c1:ec)");
        (await SubjectOf("ta2")).Should().Be("a3");
    }

    /// <summary>Without an example or picture, only the texts tell that it wasn't deleted</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatLiteAddedToAMeaningThatHadOnlyTexts_IsKept(bool withTheEntry)
    {
        await Crdt.CreateExampleSentence(Id("A"), Id("a2"), new() { Id = New("late"), Sentence = { { "en", new RichString("x", "en") } } });
        await Comment("a2", "ta2");
        if (withTheEntry) MergeInFieldWorks("A", "B", ("a2", "b2"));
        else FwData.Do(() => LexSense("a1").MergeObject(LexSense("a2"), true));

        (await SyncTwice()).Should().Be(withTheEntry ? "B(b1:eb b2:late a1:ea) C(c1:ec)" : "A(a1:ea:late) B(b1:eb b2) C(c1:ec)");
        (await SubjectOf("ta2")).Should().Be(withTheEntry ? "b2" : "a1");
    }

    /// <summary>Its words in another text don't make it a merge. Then what Lite wrote doesn't go there</summary>
    [Fact]
    public async Task WhatLiteAddedToAMeaningThatWasDeleted_DoesntGoToOneWithTheSameWords()
    {
        await Crdt.CreateExampleSentence(Id("A"), Id("a2"), new() { Id = New("late"), Sentence = { { "en", new RichString("x", "en") } } });
        await Edit(Crdt, "A", e => e.Senses[1].Gloss["en"] = "a2 edited");
        await FwData.DeleteSense(Id("A"), Id("a2"));
        await Edit(FwData, "A", e => e.Senses[0].Gloss["en"] = "not a2");

        (await SyncTwice()).Should().Be("A(a1:ea) B(b1:eb b2) C(c1:ec)");
        (await Entry(FwData, "A")).Senses[0].Gloss["en"].Should().Be("not a2");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CombinedWithAMeaningThatIsNew(bool isKilled)
    {
        await AddSense(FwData, "B", Sense("n1", "en"));
        await Crdt.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("late"), Sentence = { { "en", new RichString("x", "en") } } });
        await Comment("a1", "ta1");
        await AddPicture(FwData, "n1", "p");
        MergeInFieldWorks("A", "B", ("a1", "n1"));
        // Before the snapshot
        if (isKilled) await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());

        (await SyncTwice()).Should().Be("B(b1:eb b2 n1:en:ea:late+p a2) C(c1:ec)");
        (await SubjectOf("ta1")).Should().Be("n1");
    }

    [Fact]
    public async Task UndoneInLite_AfterTheSync()
    {
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await SyncTwice();

        await Crdt.UndoMergeEntries(Id("A"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb b2) C(c1:ec)");
    }

    /// <summary>LibLCM would leave the remaining word there twice, and the undo then only adds the other one</summary>
    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public async Task AComplexFormOfBothWords_HasEachOnceAgainAfterTheUndo(string first, string second)
    {
        await Component(FwData, "C", first);
        await Component(FwData, "C", second);
        await SyncTwice();
        await MergeInLite("A", "B");
        await SyncTwice();
        Components().Should().Equal(Id("B"));

        await Crdt.UndoMergeEntries(Id("A"));
        await SyncTwice();

        Components().Should().BeEquivalentTo([Id("A"), Id("B")]);

        Guid[] Components() => [.. LexEntry("C").ComplexFormEntryRefs.SelectMany(r => r.ComponentLexemesRS).Select(c => c.Guid)];
    }

    /// <summary>The order of the components is part of the word: "sun flower" isn't "flower sun"</summary>
    [Theory]
    [InlineData("A", "D", "B")]
    [InlineData("B", "D", "A")]
    [InlineData("A", "B", "D")]
    [InlineData("D", "A", "B")]
    public async Task AComplexFormOfBothWords_HasTheOtherComponentsInTheSameOrderInBoth(params string[] order)
    {
        await FwData.CreateEntry(new Entry { Id = New("D"), LexemeForm = { ["en"] = "D" } });
        foreach (var name in order) await Component(FwData, "C", name);
        await SyncTwice();
        await MergeInLite("A", "B");
        await SyncTwice();

        var inFieldWorks = LexEntry("C").ComplexFormEntryRefs.SelectMany(r => r.ComponentLexemesRS).Select(c => c.Guid).ToArray();
        inFieldWorks.Should().BeEquivalentTo([Id("B"), Id("D")]);
        (await Entry(Crdt, "C")).Components.Select(c => c.ComponentEntryId).Should().Equal(inFieldWorks);
    }

    [Fact]
    public async Task AChainInFieldWorks()
    {
        await Comment("A", "tA");
        await Comment("B", "tB");
        MergeInFieldWorks("A", "B");
        MergeInFieldWorks("B", "C");

        (await SyncTwice()).Should().Be("C(c1:ec b1:eb b2 a1:ea a2)");
        (await SubjectOf("tA")).Should().Be("C");
        (await SubjectOf("tB")).Should().Be("C");
    }

    [Fact]
    public async Task MergedIntoAWordThatIsNew()
    {
        await Comment("A", "tA");
        await CreateEntry(FwData, "N", Sense("n1", "en"));
        MergeInFieldWorks("A", "N", ("a1", "n1"));

        (await SyncTwice()).Should().Be("B(b1:eb b2) C(c1:ec) N(n1:en:ea a2)");
        (await SubjectOf("tA")).Should().Be("N");
    }

    /// <summary>
    /// Someone dragged meanings over and deleted the word. What Lite changed in that word meanwhile is deleted with it:
    /// B was never merged with it, so it must not get its texts and links.
    /// </summary>
    [Theory]
    [InlineData(true, "B", "A")]
    [InlineData(false, "B", "A")]
    // FLEx's "Move Sense to a New Entry" copies the headword
    [InlineData(false, "A", "A")]
    public async Task MovesAndADelete_ArentAMerge(bool withEveryMeaning, string headwordOfB, string headwordOfA)
    {
        await Edit(FwData, "B", e => (e.LexemeForm["en"], e.Note["en"]) = (headwordOfB, new RichString("B note", "en")));
        await Edit(FwData, "A", e => e.LexemeForm["en"] = headwordOfA);
        await Sync();
        await Comment("A", "tA");
        await Edit(Crdt, "A", e => (e.Note["en"], e.LiteralMeaning["en"], e.Senses[1].Gloss["en"]) = (new RichString("new note", "en"), new RichString("new literal", "en"), "new a2"));
        await Component(Crdt, "C", "A");
        await VariantLink(Crdt, "C", "A");
        FwData.Do(() =>
        {
            LexEntry("B").SensesOS.Add(LexSense("a2"));
            if (withEveryMeaning) LexEntry("B").SensesOS.Add(LexSense("a1"));
        });
        await FwData.DeleteEntry(Id("A"));

        (await SyncTwice()).Should().Be($"B(b1:eb b2 a2{(withEveryMeaning ? " a1:ea" : "")}) C(c1:ec)");
        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Be("B note");
        b.LiteralMeaning.Should().BeEmpty();
        b.Senses.Single(s => s.Id == Id("a2")).Gloss["en"].Should().Be("new a2");
        (await MergedInto("A")).Should().BeNull();
        (await SubjectOf("tA")).Should().Be("A");
    }

    /// <summary>A merge keeps these texts, so without them B is just a word with the same headword</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovesToAHomographAndADelete_ArentAMerge_WhenATextIsGone(bool isNote)
    {
        await Edit(FwData, "B", e => SetText(e, "B text").LexemeForm["en"] = "A");
        await Edit(FwData, "A", e => SetText(e, "A text"));
        await Sync();
        await Edit(Crdt, "A", e => SetText(e, "new A text"));
        FwData.Do(() =>
        {
            foreach (var name in new[] { "a1", "a2" }) LexEntry("B").SensesOS.Add(LexSense(name));
        });
        await FwData.DeleteEntry(Id("A"));

        await SyncTwice();

        TextOf(await Entry(FwData, "B"))["en"].GetPlainText().Should().Be("B text");

        RichMultiString TextOf(Entry entry) => isNote ? entry.Note : entry.LiteralMeaning;
        Entry SetText(Entry entry, string text)
        {
            TextOf(entry)["en"] = new RichString(text, "en");
            return entry;
        }
    }

    /// <summary>The same for a meaning: a merge would have joined the glosses</summary>
    [Fact]
    public async Task AnExampleMovedAndItsMeaningDeleted_IsntAMerge()
    {
        await Comment("a1", "ta1");
        await Edit(Crdt, "A", e => (e.Senses[0].Gloss["en"], e.Senses[0].Definition["en"]) = ("new a1", new RichString("new definition", "en")));
        await VariantLink(Crdt, "C", "A", "a1");
        FwData.Do(() => LexSense("b1").ExamplesOS.Add(LexSense("a1").ExamplesOS[0]));
        await FwData.DeleteSense(Id("A"), Id("a1"));

        (await SyncTwice()).Should().Be("A(a2) B(b1:eb:ea b2) C(c1:ec)");
        var b1 = (await Entry(FwData, "B")).Senses[0];
        b1.Gloss["en"].Should().Be("b1");
        b1.Definition.Should().BeEmpty();
        (await SubjectOf("ta1")).Should().Be("a1");
    }

    /// <summary>
    /// An admin puts back an older FieldWorks project. With the snapshot of that time, the delete is repeated there, and must not become a merge.
    /// With the newest one, the word came back in FieldWorks.
    /// </summary>
    [Theory]
    [InlineData(true, "B(b1:eb b2 a2) C(c1:ec)")]
    [InlineData(false, "A(a1:ea a2) B(b1:eb b2) C(c1:ec)")]
    public async Task MovesAndADelete_ArentAMerge_InAnOlderFieldWorksProject(bool withItsSnapshot, string expected)
    {
        await Edit(FwData, "A", e => e.Note["en"] = new RichString("A note", "en"));
        await Edit(FwData, "B", e => e.Note["en"] = new RichString("B note", "en"));
        await Sync();
        var snapshot = await SavedSnapshot();
        FwData.Do(() => LexEntry("B").SensesOS.Add(LexSense("a2")));
        await FwData.DeleteEntry(Id("A"));
        await Sync();
        await FwData.DeleteSense(Id("B"), Id("a2"));
        await FwData.CreateEntry(snapshot.Entries.Single(e => e.Id == Id("A")));
        (await Show(FwData)).Should().Be("A(a1:ea a2) B(b1:eb b2) C(c1:ec)");

        await Fixture.SyncService.Sync(Crdt, FwData, withItsSnapshot ? snapshot : await SavedSnapshot());
        await Fixture.RegenerateAndGetSnapshot();

        (await ShouldBeInSync()).Should().Be(expected);
        (await Entry(FwData, "B")).Note["en"].GetPlainText().Should().Be("B note");
        Allomorphs(LexEntry("B")).Should().BeEmpty();
    }

    /// <summary>liblcm fills up the headword then, instead of making an allomorph</summary>
    [Fact]
    public async Task MergedInFieldWorks_WithoutAHeadwordInTheFirstWritingSystem()
    {
        var other = "de";
        if ((await FwData.GetWritingSystems()).Vernacular.All(ws => ws.WsId != other))
            await FwData.CreateWritingSystem(new() { Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = other, Name = "German", Abbreviation = "De", Font = "" });
        await Edit(FwData, "A", e =>
        {
            e.LexemeForm[other] = "A";
            e.LexemeForm["en"] = "";
        });
        await Sync();
        // The font of a new writing system
        await Sync();
        await Comment("A", "tA");
        MergeInFieldWorks("A", "B");

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec)");
        Allomorphs(LexEntry("B")).Should().BeEmpty();
        (await SubjectOf("tA")).Should().Be("B");
    }

    [Fact]
    public async Task MeaningsThatWentToTwoWords_ArentAMerge()
    {
        FwData.Do(() =>
        {
            LexEntry("B").SensesOS.Add(LexSense("a1"));
            LexEntry("C").SensesOS.Add(LexSense("a2"));
        });
        await FwData.DeleteEntry(Id("A"));

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea) C(c1:ec a2)");
        (await MergedInto("A")).Should().BeNull();
    }

    [Fact]
    public async Task AWordThatWasOnlyDeleted_IsDeleted()
    {
        await FwData.DeleteEntry(Id("A"));

        (await SyncTwice()).Should().Be("B(b1:eb b2) C(c1:ec)");
        (await MergedInto("A")).Should().BeNull();
    }

    /// <summary>FieldWorks doesn't refuse a merge that closes a loop</summary>
    [Fact]
    public async Task AMergeThatClosesALoop()
    {
        await Component(FwData, "A", "C");
        await Component(FwData, "C", "B");
        await Sync();
        await Comment("A", "tA");
        MergeInFieldWorks("A", "B");

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec) C>B");
        (await SubjectOf("tA")).Should().Be("B");
    }

    /// <summary>liblcm throws for one that it would have to add. The next sync would then fail in the same way</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkMadeInFieldWorksMeanwhile_ClosesALoop(bool toTheMergedWord)
    {
        if (toTheMergedWord) await Component(FwData, "B", "C");
        else await Component(FwData, "C", "B");
        await Sync();
        await MergeInLite("A", "B");
        if (toTheMergedWord) await Component(FwData, "C", "A");
        else await Component(FwData, "A", "C");

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec) " + (toTheMergedWord ? "B>C" : "C>B"));
    }

    [Fact]
    public async Task ADryRun_SaysWhatItWouldMerge()
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        var fromLite = await Fixture.SyncService.SyncDryRun(Crdt, FwData, await SavedSnapshot());
        fromLite.FwDataDryRunRecords.Select(r => r.Method).Should().Equal(nameof(IMiniLcmWriteApi.MergeEntries));
        fromLite.CrdtDryRunRecords.Should().BeEmpty();
        await SyncTwice();

        MergeInFieldWorks("C", "B");
        var fromFieldWorks = await Fixture.SyncService.SyncDryRun(Crdt, FwData, await SavedSnapshot());
        fromFieldWorks.CrdtDryRunRecords.Select(r => r.Method).Should().Equal(nameof(IMiniLcmWriteApi.MergeEntries));
        fromFieldWorks.FwDataDryRunRecords.Should().BeEmpty();
        (await MergedInto("C")).Should().BeNull("it was a dry run");
    }

    #endregion

    #region On both sides

    /// <summary>
    /// Somebody deletes B in FieldWorks, and the sync writes that to the CRDT. Then a merge of A into B arrives that was made earlier, offline.
    /// Whoever deleted B still saw A beside it, so A is there again.
    /// </summary>
    [Fact]
    public async Task DeletedInFieldWorks_BeforeAnEarlierMergeArrives()
    {
        await Sync();
        await Task.Delay(100);
        await FwData.DeleteEntry(Id("B"));
        await Sync();
        await using var db = await Fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var delete = (await db.Set<ChangeEntity<IChange>>().Where(c => c.EntityId == Id("B")).ToArrayAsync()).Single(c => c.Change is DeleteChange<Entry>);
        var deleteTime = (await db.Set<Commit>().SingleAsync(c => c.Id == delete.CommitId)).HybridDateTime.DateTime;
        var dataModel = Fixture.Services.GetRequiredService<DataModel>();
        await ((ISyncable)dataModel).AddRangeFromSync([LcmCrdt.Tests.Utils.SyncedCommit.Create(deleteTime.AddMilliseconds(-20), new MergeChange<Entry>(Id("A"), Id("B")))]);
        (await Show(Crdt)).Should().Be("A(a1:ea a2) C(c1:ec)");

        (await SyncTwice()).Should().Be("A(a1:ea a2) C(c1:ec)");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OppositeMerges_LeaveOneWord(bool combine)
    {
        await MergeInLite("A", "B", result => result.Note["en"] = new RichString("chosen", "en"), combine ? [("a1", "b1")] : []);
        MergeInFieldWorks("B", "A", combine ? [("b1", "a1")] : []);
        await AddSense(FwData, "A", Sense("late"));

        // In FieldWorks it came after b2, which has other neighbours now
        var synced = await SyncTwice();
        synced.Should().Contain("b2 ").And.Contain(" late");
        synced.Replace(" late", "").Should().Be(combine ? "B(b1:eb:ea b2 a2) C(c1:ec)" : "B(b1:eb b2 a1:ea a2) C(c1:ec)");
        (await Entry(FwData, "B")).Note["en"].GetPlainText().Should().Be("chosen");
        LexEntry("B").LexemeFormOA.Form.VernacularDefaultWritingSystem.Text.Should().Be("B");
        Allomorphs(LexEntry("B")).Should().Equal("A");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FieldWorksMergedTheRemainingWordIntoAThird(bool combine)
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        MergeInFieldWorks("B", "C", combine ? [("b1", "c1")] : []);

        (await SyncTwice()).Should().Be(combine ? "C(c1:ec:eb:ea b2 a2)" : "C(c1:ec b1:eb:ea b2 a2)");
        Allomorphs(LexEntry("C")).Should().BeEquivalentTo("A", "B");
    }

    [Fact]
    public async Task FieldWorksDeletedTheRemainingWord()
    {
        await MergeInLite("A", "B", result => result.Note["en"] = new RichString("chosen", "en"), ("a1", "b1"));
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");
        (await Entry(FwData, "B")).Note["en"].GetPlainText().Should().Be("chosen");
        Allomorphs(LexEntry("B")).Should().Equal("A");
    }

    [Fact]
    public async Task FieldWorksDeletedTheRemainingWord_WithWhatCameFromANewOne()
    {
        await CreateEntry(Crdt, "N", Sense("n1", "en"));
        await MergeInLite("N", "B", ("n1", "b1"));
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb:en b2) C(c1:ec)");
    }

    [Fact]
    public async Task FieldWorksDeletedTheRemainingWord_AfterItsMeaningsWentToTwoWords()
    {
        await CreateEntry(FwData, "D", Sense("d1"));
        await Sync();
        await MergeInLite("A", "B");
        await FwData.MoveSense(Id("C"), Id("b1"), new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.MoveSense(Id("D"), Id("b2"), new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("B(a1:ea a2) C(c1:ec b1:eb) D(d1 b2)");
    }

    [Fact]
    public async Task FieldWorksDeletedTheRemainingWord_AfterOneMeaningWentElsewhere()
    {
        await MergeInLite("A", "B");
        await FwData.MoveSense(Id("C"), Id("b2"), new BetweenPosition(null, null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("B(b1:eb a1:ea a2) C(c1:ec b2)");
    }

    [Fact]
    public async Task FieldWorksDeletedTheRemainingWord_ItsLinksStay()
    {
        await VariantLink(FwData, "C", "B", "b1", "a comment", Dialectal);
        await Component(FwData, "C", "B");
        await Component(FwData, "A", "C");
        await Sync();
        await CreateEntry(FwData, "D", Sense("d1"));
        await VariantLink(FwData, "B", "D", null, null, Spelling);
        await Sync();
        await MergeInLite("D", "B");
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb b2 d1) C(c1:ec) A>C C>B C~b1");
        (await Entry(FwData, "C")).VariantOf.Single().Comment["en"].GetPlainText().Should().Be("a comment");
    }

    [Fact]
    public async Task FieldWorksDeletedTheRemainingMeaning_AfterItsExamplesWentElsewhere()
    {
        await FwData.CreateExampleSentence(Id("B"), Id("b1"), new() { Id = New("eb2"), Sentence = { { "en", new RichString("x", "en") } } });
        await Sync();
        await MergeInLite("A", "B", ("a1", "b1"));
        FwData.Do(() =>
        {
            LexSense("b2").ExamplesOS.Add(LexSense("b1").ExamplesOS[1]);
            LexSense("c1").ExamplesOS.Add(LexSense("b1").ExamplesOS[0]);
        });
        await FwData.DeleteSense(Id("B"), Id("b1"));

        (await SyncTwice()).Should().Be("B(b1:ea b2:eb2 a2) C(c1:ec:eb)");
    }

    [Fact]
    public async Task ARemainingWordThatLiteDeleted_IsDeletedWithTheMergedOne()
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        await Crdt.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("C(c1:ec)");
    }

    [Fact]
    public async Task FieldWorksDeletedTheRemainingMeaning()
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        await FwData.DeleteSense(Id("B"), Id("b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");
    }

    /// <summary>The merged word was only in Lite, so the last snapshot doesn't know it</summary>
    [Fact]
    public async Task FieldWorksDeletedAWord_IntoWhichANewOneWasMerged()
    {
        await CreateEntry(Crdt, "N", Sense("n1", "en"));
        await MergeInLite("N", "B");
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb b2 n1:en) C(c1:ec)");
    }

    /// <summary>Only what is new counts, or such a word could never be deleted again</summary>
    [Fact]
    public async Task AWordWithAnOlderMerge_CanBeDeleted()
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        await SyncTwice();
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("C(c1:ec)");
    }

    /// <summary>The meanings belong to the other word by then</summary>
    [Fact]
    public async Task FieldWorksDeletedTheMergedWord()
    {
        await MergeInLite("A", "B", ("a1", "b1"));
        await FwData.DeleteEntry(Id("A"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");
    }

    [Fact]
    public async Task FieldWorksMergedTheMergedWordElsewhere()
    {
        await MergeInLite("A", "B");
        MergeInFieldWorks("A", "C");

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec)");
    }

    [Fact]
    public async Task FieldWorksMergedTheMergedWordElsewhere_AndDeletedTheOther()
    {
        await MergeInLite("A", "B");
        MergeInFieldWorks("A", "C");
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec)");
    }

    [Fact]
    public async Task FieldWorksMergedTheMergedWordElsewhere_AndDeletedTheOther_WithEveryMeaningCombined()
    {
        await MergeInLite("A", "B", ("a1", "b1"), ("a2", "b1"));
        MergeInFieldWorks("A", "C");
        await FwData.DeleteEntry(Id("B"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2) C(c1:ec)");
    }

    [Fact]
    public async Task FieldWorksMovedAMeaningAway_ThatWasCombined()
    {
        var noun = await FwData.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "noun" } } });
        await FwData.SetSensePartOfSpeech(Id("a1"), noun.Id);
        FwData.Do(() => LexSense("b1").MorphoSyntaxAnalysisRA = null);
        await Sync();
        await MergeInLite("A", "B", ("a1", "b1"));
        await FwData.MoveSense(Id("C"), Id("a1"), new BetweenPosition(null, null), MoveKind.Reparent);

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");
        LexSense("b1").MorphoSyntaxAnalysisRA.Owner.Should().Be(LexEntry("B"), "grammatical info belongs to an entry");
    }

    /// <summary>liblcm throws when a word would become a variant of its own meaning</summary>
    [Fact]
    public async Task FieldWorksMovedAMeaningAway_ThatWasCombinedInItsVariant()
    {
        await VariantLink(FwData, "C", "A", "a1");
        await Sync();
        await MergeInLite("A", "C", ("a1", "c1"));
        await FwData.MoveSense(Id("B"), Id("a1"), new BetweenPosition(null, null), MoveKind.Reparent);

        (await SyncTwice()).Should().Be("B(b1:eb b2) C(c1:ec:ea a2)");
    }

    [Fact]
    public async Task TheSameMergeOnBothSides()
    {
        await MergeInLite("A", "B", result => result.Note["en"] = new RichString("chosen", "en"), ("a1", "b1"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");
        (await Entry(FwData, "B")).Note["en"].GetPlainText().Should().Be("chosen");
    }

    /// <summary>FieldWorks joins glosses and definitions with a semicolon, and the others with a space. In Lite the user chose the texts</summary>
    [Theory]
    [InlineData("; ")]
    [InlineData(" ")]
    [InlineData(" and ")]
    public async Task TheSameMergeOnBothSides_WithJoinedTexts(string separator)
    {
        foreach (var (entry, sense) in new[] { ("A", "a1"), ("B", "b1") })
        {
            await Edit(FwData, entry, e => (e.Note["en"], e.LiteralMeaning["en"], e.Senses[0].Definition["en"]) =
                (new RichString(entry + " note", "en"), new RichString(entry + " literal", "en"), new RichString(sense + " def", "en")));
        }
        await Sync();
        string Joined(string end) => $"B {end}{separator}A {end}";
        await MergeInLite("A", "B", result =>
        {
            (result.Note["en"], result.LiteralMeaning["en"]) = (new RichString(Joined("note"), "en"), new RichString(Joined("literal"), "en"));
            (result.Senses[0].Gloss["en"], result.Senses[0].Definition["en"]) = ($"b1{separator}a1", new RichString($"b1 def{separator}a1 def", "en"));
        }, ("a1", "b1"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        await SyncTwice();

        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Be(Joined("note"));
        b.LiteralMeaning["en"].GetPlainText().Should().Be(Joined("literal"));
        b.Senses[0].Gloss["en"].Should().Be($"b1{separator}a1");
        b.Senses[0].Definition["en"].GetPlainText().Should().Be($"b1 def{separator}a1 def");
    }

    /// <summary>Someone who hadn't got the merge yet edited the word, and Send/Receive kept that edit</summary>
    [Fact]
    public async Task AMergedWordThatCameBackInFieldWorks_IsBackInLite()
    {
        await MergeInLite("A", "B");
        await SyncTwice();
        var id = Id("A");
        await FwData.CreateEntry(new() { Id = id, LexemeForm = { { "en", "A edited" } }, Senses = [Sense("a3")] });

        (await SyncTwice()).Should().Be("A(a3) B(b1:eb b2 a1:ea a2) C(c1:ec)");
        (await Entry(Crdt, "A")).LexemeForm["en"].Should().Be("A edited");
    }

    /// <summary>Lite has only one level</summary>
    [Fact]
    public async Task ASubsense_StaysOne()
    {
        FwData.Do(() => LexSense("a1").SensesOS.Add(LexSense("a2")));
        await Sync();
        await MergeInLite("A", "B");

        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec)");
        LexSense("a2").Owner.Should().Be(LexSense("a1"));
    }

    [Fact]
    public async Task FieldWorksMergedIntoAWordThatLiteMerged()
    {
        await MergeInLite("B", "C");
        MergeInFieldWorks("A", "B");

        (await SyncTwice()).Should().Be("C(c1:ec b1:eb b2 a1:ea a2)");
        Allomorphs(LexEntry("C")).Should().BeEquivalentTo("A", "B");
    }

    [Fact]
    public async Task FieldWorksMergedIntoAWordThatLiteDeleted()
    {
        await Crdt.DeleteEntry(Id("B"));
        MergeInFieldWorks("A", "B");

        (await SyncTwice()).Should().Be("A(a1:ea a2) C(c1:ec)");
    }

    #endregion

    /// <summary>The other tests keep the project in memory</summary>
    [Fact]
    public async Task AProjectOnDisk_IsTheSameAfterItIsOpenedAgain()
    {
        var fixture = SyncFixture.Create(projectFolder: "MergeSyncOnDisk", mockFwProjectLoader: false);
        await fixture.InitializeAsync();
        await using var _ = Defer.Async(fixture.DisposeAsync);
        var (crdt, fwData) = (fixture.CrdtApi, fixture.FwDataApi);
        Entry[] words = [.. new[] { "A", "B", "C" }.Select(name => new Entry
        {
            Id = Guid.NewGuid(),
            LexemeForm = { { "en", name } },
            Senses = [Sense(name + "1", name + "e"), Sense(name + "2")]
        })];
        foreach (var word in words) await fwData.CreateEntry(word);
        await fixture.SyncService.Import(crdt, fwData);
        var snapshot = await fixture.RegenerateAndGetSnapshot();

        var target = (await crdt.GetEntry(words[1].Id))!;
        await crdt.MergeEntries((await crdt.GetEntry(words[0].Id))!, target, target, new Dictionary<Guid, Guid> { [Id("A1")] = Id("B1") });
        fwData.Do(() => fwData.EntriesRepository.GetObject(target.Id).MergeObject(fwData.EntriesRepository.GetObject(words[2].Id), true));
        await fixture.SyncService.Sync(crdt, fwData, snapshot);
        snapshot = await fixture.RegenerateAndGetSnapshot();

        var factory = fixture.Services.GetRequiredService<FwDataFactory>();
        await factory.CloseProjectAsync(fwData.Project);
        fwData = factory.GetFwDataMiniLcmApi(fwData.Project, false);

        SyncTests.AssertSnapshotsAreEquivalent(await fwData.TakeProjectSnapshot(), await crdt.TakeProjectSnapshot());
        var entry = await fwData.GetAllEntries().SingleAsync();
        entry.Senses.Select(s => Names[s.Id]).Should().BeEquivalentTo("B1", "B2", "C1", "C2", "A2");
        entry.Senses[0].ExampleSentences.Select(e => Names[e.Id]).Should().Equal("Be", "Ae");
        Allomorphs(fwData.EntriesRepository.GetObject(target.Id)).Should().BeEquivalentTo("A", "C");
        (await fixture.SyncService.Sync(crdt, fwData, snapshot)).Should().Be(new SyncResult(0, 0));
    }

    #region Killed halfway

    /// <summary>The changes are in both projects, but the snapshot is from before</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task KilledBeforeTheSnapshot(bool mergedInLite)
    {
        await Comment("A", "tA");
        if (mergedInLite) await MergeInLite("A", "B", result => result.LexemeForm["en"] = "A", ("a1", "b1"));
        else MergeInFieldWorks("A", "B", ("a1", "b1"));

        await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());

        (await SyncTwice()).Should().Be("B(b1:eb:ea b2 a2) C(c1:ec)");
        (await SubjectOf("tA")).Should().Be("B");
        Allomorphs(LexEntry("B")).Should().Equal(mergedInLite ? "B" : "A");
    }

    [Fact]
    public async Task KilledBeforeTheSnapshot_WithAWordThatIsNew()
    {
        await CreateEntry(FwData, "N", Sense("n1", "en"));
        MergeInFieldWorks("A", "N", ("a1", "n1"));

        await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());

        (await SyncTwice()).Should().Be("B(b1:eb b2) C(c1:ec) N(n1:en:ea a2)");
    }

    /// <summary>
    /// That sync brought the merge to FieldWorks, but stopped before the snapshot. Nobody can tell this from a merge that somebody made there after the undo.
    /// So FwHeadless has to finish a sync that stopped there, before it starts another one.
    /// </summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task UndoneAfterASyncThatWasKilled_IsMergedAgain(bool alsoMergedInFieldWorks)
    {
        if (alsoMergedInFieldWorks) MergeInFieldWorks("B", "A");
        await MergeInLite("A", "B");
        await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        await Crdt.UndoMergeEntries(Id("A"));
        (await SyncTwice()).Should().Be("B(b1:eb b2 a1:ea a2) C(c1:ec)");

        await Crdt.UndoMergeEntries(Id("A"));
        (await SyncTwice()).Should().Be("A(a1:ea a2) B(b1:eb b2) C(c1:ec)");
    }

    /// <summary>What somebody does in FieldWorks after the undo was synced has nothing to do with the old merge</summary>
    [Theory]
    [InlineData("merge", "B(b1:eb:ea b2 a2) C(c1:ec)")]
    [InlineData("delete", "B(b1:eb b2) C(c1:ec)")]
    [InlineData("move and delete", "B(b1:eb b2 a1:ea a2) C(c1:ec)")]
    [InlineData("move one and delete", "B(b1:eb b2 a2) C(c1:ec)")]
    public async Task AWordWhoseMergeWasUndoneBefore(string action, string expected)
    {
        await Edit(FwData, "A", e => e.Note["en"] = NoteText("a note that the merge leaves out"));
        await Sync();
        await MergeInLite("A", "B", ("a1", "b1"));
        await SyncTwice();
        await Crdt.UndoMergeEntries(Id("A"));
        await SyncTwice();

        if (action == "merge") MergeInFieldWorks("A", "B", ("a1", "b1"));
        else
        {
            string[] moved = action switch { "delete" => [], "move one and delete" => ["a2"], _ => ["a1", "a2"] };
            // The undo leaves this in FieldWorks, so what follows looks even more like a merge
            Allomorphs(LexEntry("B")).Should().Equal("A");
            foreach (var sense in moved) await FwData.MoveSense(Id("B"), Id(sense), new BetweenPosition(null, null), MoveKind.Reparent);
            await FwData.DeleteEntry(Id("A"));
        }

        (await SyncTwice()).Should().Be(expected);
    }

    #endregion

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FirstTextsOfBothWordsWrittenDuringAMerge_AreJoined(bool isMergedInLite)
    {
        if (isMergedInLite) await MergeInLite("A", "B");
        else MergeInFieldWorks("A", "B");
        var other = isMergedInLite ? FwData : (IMiniLcmApi)Crdt;
        await Edit(other, "A", e => (e.Note["en"], e.LiteralMeaning["en"]) = (new RichString("note of A", "en"), new RichString("literally A", "en")));
        await Edit(other, "B", e => e.Note["en"] = new RichString("note of B", "en"));

        await SyncTwice();

        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Contain("note of A").And.Contain("note of B");
        b.LiteralMeaning["en"].GetPlainText().Should().Be("literally A");
        (await Entry(Crdt, "B")).Note["en"].GetPlainText().Should().Be(b.Note["en"].GetPlainText());
    }

    /// <summary>The word that stays had no texts, so FieldWorks gave it those of the other one. Nobody took out what somebody wrote there in Lite</summary>
    [Fact]
    public async Task FirstTextsOfTheRemainingWord_WrittenDuringAMergeInFieldWorks_AreKept()
    {
        await Edit(FwData, "A", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("note of A"), NoteText("a1 def")));
        await Sync();
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Edit(Crdt, "B", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("note of B"), NoteText("b1 def")));

        await SyncTwice();

        foreach (IMiniLcmApi api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var b = await Entry(api, "B");
            b.Note["en"].GetPlainText().Should().Be("note of B; note of A");
            b.Senses[0].Definition["en"].GetPlainText().Should().Be("b1 def; a1 def");
        }
    }

    /// <summary>Both merged A into B, and FieldWorks X as well. It joins notes with a space</summary>
    [Fact]
    public async Task FirstTextsOfTheRemainingWord_MergedOnBothSides_AreThereOnce()
    {
        await Edit(FwData, "A", e => e.Note["en"] = NoteText("note of A"));
        await CreateEntry(FwData, "X", Sense("x1", "xe1"));
        await Edit(FwData, "X", e => e.Note["en"] = NoteText("note of X"));
        await Sync();
        MergeInFieldWorks("A", "B");
        MergeInFieldWorks("X", "B");
        await MergeInLite("A", "B");
        await Edit(Crdt, "B", e => e.Note["en"] = NoteText("note of A; new"));

        await SyncTwice();

        (await NoteOf(this, "B")).Should().Be("note of A; new; note of X");
        (await Entry(FwData, "B")).Note["en"].GetPlainText().Should().Be("note of A; new; note of X");
    }

    /// <summary>FieldWorks merged A into B, and Lite B into C. The first texts of B are in C by then, so they must not come along with those of A again</summary>
    [Fact]
    public async Task FirstTextsOfTheRemainingWord_ThatLiteMergedOn_AreThereOnce()
    {
        await Edit(FwData, "A", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("note of A"), NoteText("a1 def")));
        await CreateEntry(FwData, "X", Sense("x1", "xe1"));
        await Sync();
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Edit(Crdt, "B", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("note of B"), NoteText("b1 def")));
        await MergeInLite("B", "X", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("note of B"), NoteText("b1 def")), ("b1", "x1"));

        await SyncTwice();

        foreach (IMiniLcmApi api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var x = await Entry(api, "X");
            x.Note["en"].GetPlainText().Should().Be("note of B; note of A");
            x.Senses[0].Definition["en"].GetPlainText().Should().Be("b1 def; a1 def");
        }
    }

    private static RichString NoteText(string text) => new(text, "en");
    private static async Task<string> NoteOf(MergeSyncTests test, string entry) => (await test.Entry(test.Crdt, entry)).Note["en"].GetPlainText();

    /// <summary>Lite merged and gave B the note of A. In FieldWorks somebody wrote the first one of B, and nobody took out the other one</summary>
    [Fact]
    public async Task TheFirstTextOfTheRemainingWord_DoesntReplaceThatOfTheMergedOne()
    {
        await Edit(FwData, "A", e => (e.Note["en"], e.Senses[0].Gloss["en"]) = (NoteText("obsolete"), "one"));
        await Edit(FwData, "B", e => e.Senses[0].Gloss.Values.Remove("en"));
        await Sync();

        await MergeInLite("A", "B", result => (result.Note["en"], result.Senses[0].Gloss["en"]) = (NoteText("obsolete"), "one"), ("a1", "b1"));
        await Edit(FwData, "B", e => (e.Note["en"], e.Senses[0].Gloss["en"]) = (NoteText("not obsolete"), "two"));
        await SyncTwice();

        (await NoteOf(this, "B")).Should().Be("not obsolete; obsolete");
        (await Entry(FwData, "B")).Senses.Single(s => s.Id == Id("b1")).Gloss["en"].Should().Be("two; one");
    }

    /// <summary>The word that stays was made after the last sync, by the one who merged</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ATextThatChanged_TakesThePlaceOfTheOldOne_InANewWord(bool isMergedInLite)
    {
        await Edit(FwData, "A", e => e.Note["en"] = NoteText("one"));
        await Sync();

        await CreateEntry(isMergedInLite ? Crdt : FwData, "N", Sense("n1", "en"));
        if (isMergedInLite) await MergeInLite("A", "N", result => result.Note["en"] = NoteText("one"));
        else MergeInFieldWorks("A", "N");
        await Edit(isMergedInLite ? FwData : Crdt, "A", e => e.Note["en"] = NoteText("uno"));
        await SyncTwice();

        (await NoteOf(this, "N")).Should().Be("uno");
    }

    /// <summary>
    /// Then only the allomorph tells that FieldWorks merged the words, not the texts of the meanings. The meaning that comes back for Lite's merge
    /// must not have the example and picture that FieldWorks moved. B stays, so its own meanings come first
    /// </summary>
    [Fact]
    public async Task MergedTheOtherWayRound_AfterEditingTheTexts()
    {
        await AddPicture(FwData, "b1", "p");
        foreach (var name in new[] { "A", "B" }) await Edit(FwData, name, e => e.Senses[0].Definition["en"] = NoteText("old " + name));
        await Sync();

        await MergeInLite("A", "B", ("a1", "b1"));
        foreach (var name in new[] { "A", "B" }) await Edit(FwData, name, e => e.Senses[0].Definition["en"] = NoteText("new " + name));
        MergeInFieldWorks("B", "A", ("b1", "a1"));

        (await SyncTwice()).Should().Be("B(b1:ea:eb+p b2 a2) C(c1:ec)");
        (await Entry(FwData, "B")).Senses[0].Definition["en"].GetPlainText().Should().ContainAll("new A", "new B");
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task MergedTheOtherWayRound_NoTextIsThereTwice(bool ofASense)
    {
        await Edit(FwData, "A", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("one"), NoteText("one")));
        await Edit(FwData, "B", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("two"), NoteText("two")));
        await Sync();

        await MergeInLite("A", "B", result => (result.Note["en"], result.Senses[0].Definition["en"]) = (NoteText("two; one"), NoteText("two; one")), ("a1", "b1"));
        MergeInFieldWorks("B", "A", ("b1", "a1"));
        await SyncTwice();

        var entry = (await Crdt.GetAllEntries().ToArrayAsync()).Single(e => e.Id == Id("A") || e.Id == Id("B"));
        var text = ofASense ? entry.Senses.Single(s => s.Id == Id("a1") || s.Id == Id("b1")).Definition["en"] : entry.Note["en"];
        text.GetPlainText().Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries).Order().Should().Equal("one", "two");
    }

    /// <summary>Lite wrote the first text of A, and joined it in its own way when it merged the two. FieldWorks merged them as well, without knowing any text</summary>
    [Theory, InlineData("cat, dog"), InlineData("cat dog")]
    public async Task MergedOnBothSides_AFirstTextThatLiteJoined_IsThereOnce(string joined)
    {
        foreach (var name in new[] { "A", "B" })
        {
            await Edit(FwData, name, e =>
            {
                e.Senses[0].Gloss.Values.Remove("en");
                e.Senses[0].Definition["en"] = NoteText("the same");
            });
        }
        await Sync();

        await Edit(Crdt, "A", e => (e.Note["en"], e.Senses[0].Gloss["en"]) = (NoteText("dog"), "dog"));
        await MergeInLite("A", "B", result => (result.Note["en"], result.Senses[0].Gloss["en"]) = (NoteText(joined), joined), ("a1", "b1"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await SyncTwice();

        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Be(joined);
        b.Senses.Single(s => s.Id == Id("b1")).Gloss["en"].Should().Be(joined);
    }

    /// <summary>Lite merged A into C and that into B, so the texts of both sides are joined ones, in another order</summary>
    [Theory, InlineData("A", "B"), InlineData("B", "A")]
    public async Task MergedThroughAThirdWord_NoTextIsThereTwice(string source, string into)
    {
        foreach (var name in new[] { "A", "B", "C" }) await Edit(FwData, name, e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("text" + name), NoteText("text" + name)));
        await Sync();

        await MergeInLite("A", "C", result => (result.Note["en"], result.Senses[0].Definition["en"]) = (NoteText("textC; textA"), NoteText("textC; textA")), ("a1", "c1"));
        await MergeInLite("C", "B", result => (result.Note["en"], result.Senses[0].Definition["en"]) = (NoteText("textB; textC; textA"), NoteText("textB; textC; textA")), ("c1", "b1"));
        MergeInFieldWorks(source, into, (source.ToLowerInvariant() + "1", into.ToLowerInvariant() + "1"));
        await SyncTwice();

        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Be("textB; textC; textA");
        b.Senses.Single(s => s.Id == Id("b1")).Definition["en"].GetPlainText().Should().Be("textB; textC; textA");
    }

    /// <summary>Lite's merge of A into C says nothing about the text of B, also when FieldWorks merged both into B. So "cat" stays, though B's new text has that word</summary>
    [Theory, InlineData(false, "C"), InlineData(true, "C"), InlineData(true, "C, A"), InlineData(true, "A, C")]
    public async Task MergedIntoAThirdWord_AnEditDoesntReplaceTheTextsThatFieldWorksJoined(bool isMergedInLite, string mergedInFieldWorks)
    {
        foreach (var (name, text) in new[] { ("B", "dog"), ("C", "cat") }) await Edit(FwData, name, e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText(text), NoteText(text)));
        await Sync();

        if (isMergedInLite) await MergeInLite("A", "C", ("a1", "c1"));
        await Edit(Crdt, "B", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("dog, not cat"), NoteText("dog, not cat")));
        foreach (var name in mergedInFieldWorks.Split(", ")) MergeInFieldWorks(name, "B", (name.ToLowerInvariant() + "1", "b1"));
        await SyncTwice();

        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Be("dog, not cat cat");
        b.Senses.Single(s => s.Id == Id("b1")).Definition["en"].GetPlainText().Should().Be("dog, not cat; cat");
    }

    [Theory, InlineData("C"), InlineData("A, C")]
    public async Task MergedIntoAThirdWord_AnEditDoesntReplaceTheJoinedTexts_AlsoAfterASyncThatWasKilled(string mergedInFieldWorks)
    {
        foreach (var (name, text) in new[] { ("B", "dog"), ("C", "cat") }) await Edit(FwData, name, e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText(text), NoteText(text)));
        await Sync();
        await Edit(Crdt, "B", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("dog, not cat"), NoteText("dog, not cat")));
        foreach (var name in mergedInFieldWorks.Split(", ")) MergeInFieldWorks(name, "B", (name.ToLowerInvariant() + "1", "b1"));
        await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        await SyncTwice();
        var b = await Entry(FwData, "B");
        b.Note["en"].GetPlainText().Should().Be("dog, not cat cat");
        b.Senses.Single(s => s.Id == Id("b1")).Definition["en"].GetPlainText().Should().Be("dog, not cat; cat");
    }

    /// <summary>B had no text at the last sync. The side that merged wrote "dog" there, and the other one changed that of A</summary>
    [Theory, InlineData(false, false), InlineData(false, true), InlineData(true, false), InlineData(true, true)]
    public async Task AChangedText_ThatHasTheWordsOfTheRemainingOne_DoesntReplaceIt(bool isMergedInLite, bool isKilled)
    {
        await Edit(FwData, "A", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("cat"), NoteText("cat")));
        await Sync();

        await Edit(isMergedInLite ? FwData : Crdt, "A", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("dog food"), NoteText("dog food")));
        if (isMergedInLite)
        {
            await MergeInLite("A", "B", result => (result.Note["en"], result.Senses[0].Definition["en"]) = (NoteText("dog; cat"), NoteText("dog; cat")), ("a1", "b1"));
        }
        else
        {
            await Edit(FwData, "B", e => (e.Note["en"], e.Senses[0].Definition["en"]) = (NoteText("dog"), NoteText("dog")));
            MergeInFieldWorks("A", "B", ("a1", "b1"));
            // As a sync did that stopped after that
            if (isKilled) await MergeInLite("A", "B", ("a1", "b1"));
        }
        if (isMergedInLite && isKilled) await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        await SyncTwice();

        var b = await Entry(FwData, "B");
        foreach (var text in new[] { b.Note["en"], b.Senses.Single(s => s.Id == Id("b1")).Definition["en"] })
            text.GetPlainText().Should().BeOneOf("dog; dog food", "dog dog food"); // FieldWorks joins some with only a space
    }
}
