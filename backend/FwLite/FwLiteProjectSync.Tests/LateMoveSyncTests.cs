using System.Diagnostics.CodeAnalysis;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Changes;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Objects;
using LcmCrdt.Utils;
using LexCore.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Somebody deletes something in FieldWorks. After the sync, a device that was offline sends that a sense or example was moved into it in FW Lite.
/// </summary>
[Trait("Category", "Integration")]
public class LateMoveSyncTests(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    private readonly Dictionary<string, Guid> _ids = [];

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

    /// <summary>It used to be deleted on both sides, with everything in it. The move can be older or newer than the sync.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASenseStaysWhereFieldWorksHasIt(bool movedBeforeTheSync)
    {
        await Import("From(first moved:example last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync);

        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(first moved:example last)");
    }

    /// <summary>The device that made the new entry sent the move, but not yet the entry</summary>
    [Fact]
    public async Task ASenseThatWasMovedIntoAnEntryThatIsntHereYet_StaysUntilTheEntryArrives()
    {
        await Import("From(first moved:example last)");
        await Sync();
        var time = DateTimeOffset.UtcNow;
        await Receive(time.AddMilliseconds(1), (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(first moved:example last)");

        await Receive(time, (Id("Into"), new CreateEntryChange(new Entry { Id = Id("Into"), LexemeForm = { ["en"] = "Into" } })));
        await SyncShouldGive("From(first last) Into(moved:example)");
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AnExampleStaysWhereFieldWorksHasIt(bool movedBeforeTheSync, bool isWholeEntryDeleted)
    {
        await Import("From(sense:first:moved:last)", "Into(own:other)");
        var time = await DeleteInFieldWorks(() => isWholeEntryDeleted ? FwData.DeleteEntry(Id("Into")) : FwData.DeleteSense(Id("Into"), Id("own")), movedBeforeTheSync);

        await Receive(time, (Id("moved"), new MoveExampleSentenceToSenseChange(Id("moved"), Id("own"), 2)));

        await SyncShouldGive("From(sense:first:moved:last)" + (isWholeEntryDeleted ? "" : " Into()"));
    }

    /// <summary>What was moved out of the sense or deleted before isn't lost, and mustn't come back in it. What FieldWorks changed meanwhile still counts.</summary>
    [Fact]
    public async Task ExamplesThatWereMovedOrDeletedBefore_DontComeBackWithTheSense()
    {
        await Import("From(moved:example:gone:kept last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await FwData.UpdateExampleSentence(Id("From"), Id("moved"), Id("example"), new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], new RichString("edited", "en")));

        await Receive(time,
            (Id("example"), new MoveExampleSentenceToSenseChange(Id("example"), Id("last"), 1)),
            (Id("gone"), new DeleteChange<ExampleSentence>(Id("gone"))),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(moved:kept last:example)");
        (await Crdt.GetExampleSentence(Id("From"), Id("last"), Id("example")))!.Sentence["en"].GetPlainText().Should().Be("edited");
    }

    /// <summary>If the moves are older than the delete, the entry was still there</summary>
    [Theory]
    [InlineData("Other", true, "From(first last) Other(moved:example)")]
    [InlineData("Other", false, "From(first moved:example last) Other()")]
    [InlineData("From", true, "From(first moved:example last) Other()")]
    [InlineData("From", false, "From(first moved:example last) Other()")]
    public async Task ASenseThatWasMovedOnFromThere_StaysToo(string movedOnTo, bool movedBeforeTheSync, string expected)
    {
        await Import("From(first moved:example last)", "Into(own)", "Other()");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync);

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id(movedOnTo), 1.5)));

        await SyncShouldGive(expected);
    }

    [Fact]
    public async Task NeighboursKeepTheirOrder()
    {
        await Import("From(one two sense:first:second:third)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time,
            (Id("one"), new MoveSenseToEntryChange(Id("one"), Id("Into"), 2)),
            (Id("two"), new MoveSenseToEntryChange(Id("two"), Id("Into"), 3)),
            (Id("first"), new MoveExampleSentenceToSenseChange(Id("first"), Id("own"), 1)),
            (Id("second"), new MoveExampleSentenceToSenseChange(Id("second"), Id("own"), 2)));

        await SyncShouldGive("From(one two sense:first:second:third)");
    }

    /// <summary>FW Lite deleted the old place</summary>
    [Theory]
    [InlineData("Existing")]
    [InlineData("New")]
    public async Task WhatFieldWorksMovedElsewhereMeanwhile_StaysThere(string elsewhere)
    {
        await Import("From(moved:example sense:moved-example)", "Into(own)", "Existing(other)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        if (elsewhere == "New") await FwData.CreateEntry(new Entry { Id = Id("New"), LexemeForm = { ["en"] = "New" } });
        await FwData.MoveSense(Id(elsewhere), Id("moved"), new(null, null), MoveKind.Reparent);
        await FwData.MoveExampleSentence(Id("Existing"), Id("other"), Id("moved-example"), new(null, null), MoveKind.Reparent);

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("moved-example"), new MoveExampleSentenceToSenseChange(Id("moved-example"), Id("own"), 2)),
            (Id("From"), new DeleteChange<Entry>(Id("From"))));

        await SyncShouldGive(elsewhere == "New" ? "Existing(other:moved-example) New(moved:example)" : "Existing(other:moved-example moved:example)");
    }

    [Fact]
    public async Task ADeleteInFwLiteOfWhatItHadLeftBefore_DoesntMatter()
    {
        await Import("From(moved last)", "Into(own)", "Other(another)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Other"), 2)),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("Other"), new DeleteChange<Entry>(Id("Other"))));

        await SyncShouldGive("From(moved last)");
    }

    /// <summary>The other link was removed in FW Lite in the same time</summary>
    [Fact]
    public async Task TheComplexFormsOfTheSenseStay()
    {
        await Import("From(moved)", "Into(own)", "Complex()", "Unlinked()");
        foreach (var name in new[] { "Complex", "Unlinked" })
            await FwData.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = Id(name), ComponentEntryId = Id("From"), ComponentSenseId = Id("moved") });
        await Sync();
        var unlinked = (await Crdt.GetEntry(Id("Unlinked")))!.Components.Single().Id;
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time,
            (unlinked, new DeleteChange<ComplexFormComponent>(unlinked)),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("Complex() From(moved) Unlinked()");
        (await FwData.GetEntry(Id("From")))!.ComplexForms.Select(c => (c.ComplexFormEntryId, c.ComponentSenseId)).Should().Equal((Id("Complex"), Id("moved")));
    }

    /// <summary>The other link was removed in FW Lite in the same time</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheVariantsOfTheSenseStay(bool stoppedHalfway)
    {
        await Import("From(moved)", "Into(own)", "Variant()", "Unlinked()");
        foreach (var name in new[] { "Variant", "Unlinked" })
            await FwData.CreateVariant(new Variant { VariantEntryId = Id(name), MainEntryId = Id("From"), MainSenseId = Id("moved"), Comment = { ["en"] = new RichString("comment", "en") } });
        await Sync();
        var moved = (await Crdt.GetSense(Id("From"), Id("moved")))!;
        var unlinked = (await Crdt.GetEntry(Id("Unlinked")))!.VariantOf.Single().Id;
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await Receive(time,
            (unlinked, new DeleteChange<Variant>(unlinked)),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));
        if (stoppedHalfway) using (AsFwHeadless()) await Crdt.SubmitCreateSense(Id("From"), moved);

        await SyncShouldGive("From(moved) Unlinked() Variant()");
        foreach (var api in new[] { FwData, Crdt })
            (await api.GetEntry(Id("From")))!.Variants.Select(v => (v.VariantEntryId, v.MainSenseId, v.Comment["en"].GetPlainText())).Should().Equal((Id("Variant"), Id("moved"), "comment"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AVariantComesBackWithoutATypeThatIsDeletedSince(bool deletedInFieldWorks)
    {
        var type = await FwData.CreateVariantType(new VariantType { Id = Guid.NewGuid(), Name = new() { ["en"] = "deleted" } });
        await Import("From(moved)", "Into(own)", "Variant()");
        await FwData.CreateVariant(new Variant { VariantEntryId = Id("Variant"), MainEntryId = Id("From"), MainSenseId = Id("moved"), Types = [type.ToRef()] });
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: false);
        await Receive(time,
        [
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            .. deletedInFieldWorks ? [] : new (Guid, IChange)[] { (type.Id, new DeleteChange<VariantType>(type.Id)) },
        ]);
        if (deletedInFieldWorks) await FwData.DeleteVariantType(type.Id);

        await SyncShouldGive("From(moved) Variant()");
        foreach (var api in new[] { FwData, Crdt })
        {
            var variant = (await api.GetEntry(Id("From")))!.Variants.Should().ContainSingle().Subject;
            variant.MainSenseId.Should().Be(Id("moved"));
            // FieldWorks can't have a variant without a type, and gives it its standard one
            variant.Types.Select(t => t.Id).Should().NotContain(type.Id);
        }
    }

    /// <summary>Only FieldWorks can delete one. The values of list fields aren't synced.</summary>
    [Fact]
    public async Task ItComesBackWithoutTheTextOfACustomFieldThatIsDeletedSince()
    {
        fixture.FwDataApi.ReadCustomFieldValues = true;
        var field = new FieldDescription(fixture.FwDataApi.Cache) { Class = LexSenseTags.kClassId, Name = "Gone", Userlabel = "Gone", HelpString = "", Type = CellarPropertyType.String, WsSelector = -1 };
        fixture.FwDataApi.Do(field.UpdateCustomField);
        var fieldId = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, "String", "Gone");
        await Import("From(moved last)", "Into(own)");
        await FwData.SetCustomFieldTexts<Sense>(Id("From"), Id("moved"), [new(fieldId, "en", new RichString("text", "en"))]);
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: false);
        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));
        field = FieldDescription.FieldDescriptors(fixture.FwDataApi.Cache).Single(f => f.Name == "Gone");
        field.MarkForDeletion = true;
        fixture.FwDataApi.Do(field.UpdateCustomField);

        await SyncShouldGive("From(moved last)");
        foreach (var api in new[] { FwData, Crdt })
            ((await api.GetSense(Id("From"), Id("moved")))!.CustomFields?.Texts.ContainsKey(fieldId) ?? false).Should().BeFalse();
    }

    [Fact]
    public async Task ReversalEntriesAndCustomTextsOfTheSenseStay()
    {
        fixture.FwDataApi.ReadCustomFieldValues = true;
        var cache = fixture.FwDataApi.Cache;
        foreach (var name in new[] { "FromLite", "FromFlex" })
        {
            var field = new FieldDescription(cache) { Class = LexSenseTags.kClassId, Name = name, Userlabel = name, HelpString = "", Type = CellarPropertyType.String, WsSelector = -1 };
            fixture.FwDataApi.Do(field.UpdateCustomField);
        }
        await Import("From(moved last)", "Into(own)");
        await FwData.SetCustomFieldTexts<Sense>(Id("From"), Id("moved"), [Text("FromLite", "old"), Text("FromFlex", "old")]);
        IReversalIndexEntry reversal = null!;
        fixture.FwDataApi.Do(() =>
        {
            var index = cache.ServiceLocator.GetInstance<IReversalIndexFactory>().Create();
            cache.LangProject.LexDbOA.ReversalIndexesOC.Add(index);
            index.WritingSystem = "en";
            index.EntriesOC.Add(reversal = cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create());
            reversal.SensesRS.Add(fixture.FwDataApi.SenseRepository.GetObject(Id("moved")));
        });
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await FwData.SetCustomFieldTexts<Sense>(Id("From"), Id("moved"), [Text("FromFlex", "new")]);

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("moved"), new SetCustomFieldTextChange<Sense>(Id("moved"), FieldId("FromLite"), "en", new RichString("new", "en"))));

        await SyncShouldGive("From(moved last)");
        foreach (var api in new[] { FwData, Crdt })
            (await api.GetSense(Id("From"), Id("moved")))!.CustomFields!.Texts.Values.Select(t => t["en"].GetPlainText()).Should().Equal("new", "new");
        reversal.SensesRS.Select(s => s.Guid).Should().Equal(Id("moved"));
        (await Crdt.GetReversalEntriesForSense(Id("moved")).ToArrayAsync()).Select(r => r.Id).Should().Equal(reversal.Guid);

        static Guid FieldId(string name) => CustomFieldDefinition.MakeId(CustomFieldClass.Sense, "String", name);
        static CustomFieldText Text(string name, string text) => new(FieldId(name), "en", new RichString(text, "en"));
    }

    /// <summary>FW Lite shows a subsense as one more sense, so it can be moved without the one above it, or left behind</summary>
    [Theory]
    [InlineData("moved")]
    [InlineData("sub")]
    [InlineData("moved,sub")]
    public async Task SubsensesStayWhereFieldWorksHasThem(string movedOnes)
    {
        await Import("From(first moved last)", "Into(own)");
        var cache = fixture.FwDataApi.Cache;
        ILexSense LexSense(string name) => fixture.FwDataApi.SenseRepository.GetObject(Id(name));
        fixture.FwDataApi.Do(() => cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(Id("sub"), LexSense("moved")).Gloss.set_String(cache.DefaultAnalWs, "sub"));
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time, [.. movedOnes.Split(',').Select((name, index) => (Id(name), (IChange)new MoveSenseToEntryChange(Id(name), Id("Into"), 2 + index)))]);

        await SyncShouldGive("From(first moved sub last)");
        LexSense("sub").Owner.Should().Be(LexSense("moved"));
    }

    [Fact]
    public async Task ADryRunChangesNothing()
    {
        await Import("From(moved last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(fixture.FwDataApi.Project);
        var result = await fixture.SyncService.SyncDryRun(fixture.CrdtApi, fixture.FwDataApi, snapshot!);

        (result.CrdtChanges, result.FwdataChanges).Should().Be((1, 0));
        (await Show(Crdt)).Should().Be("From(last)");
    }

    [Fact]
    public async Task WhatWasDeletedInFwLiteAfterTheMove_StaysDeleted()
    {
        await Import("From(moved:example last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("moved"), new DeleteChange<Sense>(Id("moved"))));

        await SyncShouldGive("From(last)");
    }

    /// <summary>Whoever deleted the word in FW Lite didn't know that FieldWorks had taken the sense out of it, for example with a merge. It used to be deleted there on both sides</summary>
    [Theory]
    [InlineData("Into", false)]
    [InlineData("Into", true)]
    [InlineData("New", false)]
    [InlineData("New", true)]
    public async Task WhatFieldWorksTookOutOfAnEntryThatFwLiteDeleted_Stays(string into, bool isMoveSyncedFirst)
    {
        await Import("Complex()", "From(moved:example last)", "Into(own)");
        await FwData.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = Id("Complex"), ComponentEntryId = Id("From"), ComponentSenseId = Id("moved") });
        await Sync();
        await Task.Delay(10);
        var time = DateTimeOffset.UtcNow;
        await Task.Delay(10);
        if (into == "New") await FwData.CreateEntry(new Entry { Id = Id("New"), LexemeForm = { ["en"] = "New" } });
        await FwData.MoveSense(Id(into), Id("moved"), new(null, null), MoveKind.Reparent);
        if (isMoveSyncedFirst) await Sync();

        await Receive(time, (Id("From"), new DeleteChange<Entry>(Id("From"))));

        await SyncShouldGive(into == "New" ? "Complex() Into(own) New(moved:example)" : "Complex() Into(own moved:example)");
        (await FwData.GetEntry(Id(into)))!.ComplexForms.Select(c => (c.ComplexFormEntryId, c.ComponentSenseId)).Should().Equal((Id("Complex"), Id("moved")));
    }

    /// <summary>One person deletes the word, another one still writes in its sense, and FieldWorks has moved that. What was written used to be lost</summary>
    [Theory]
    [InlineData("Into")]
    [InlineData("New")]
    public async Task WhatFwLiteWroteInASenseThatFieldWorksTookOutOfADeletedEntry_Stays(string into)
    {
        await Import("From(moved:example)", "Into(own)");
        await Task.Delay(10);
        var time = DateTimeOffset.UtcNow;
        if (into == "New") await FwData.CreateEntry(new Entry { Id = Id("New"), LexemeForm = { ["en"] = "New" } });
        await FwData.MoveSense(Id(into), Id("moved"), new(null, null), MoveKind.Reparent);
        await FwData.UpdateSense(Id(into), Id("moved"), new UpdateObjectInput<Sense>().Set(s => s.Gloss["fr"], "FieldWorks"));

        var added = new ExampleSentence { Id = Id("added"), SenseId = Id("moved"), Order = 2, Sentence = { ["en"] = new RichString("added", "en") } };
        await Receive(time,
            (Id("From"), new DeleteChange<Entry>(Id("From"))),
            (Id("moved"), new JsonPatchChange<Sense>(Id("moved"), new SystemTextJsonPatch.JsonPatchDocument<Sense>()
                .Replace(s => s.Definition["en"], new RichString("Lite", "en")).Replace(s => s.Gloss["fr"], "Lite"))),
            (Id("example"), new LcmCrdt.Changes.CustomJsonPatches.JsonPatchExampleSentenceChange(Id("example"), new SystemTextJsonPatch.JsonPatchDocument<ExampleSentence>()
                .Replace(e => e.Sentence["en"], new RichString("Lite", "en")))),
            (Id("added"), new CreateExampleSentenceChange(added, Id("moved"))));

        await Sync();
        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var sense = (await api.GetEntry(Id(into)))!.Senses.Single(s => s.Id == Id("moved"));
            sense.Definition["en"].GetPlainText().Should().Be("Lite");
            sense.Gloss["fr"].Should().Be("FieldWorks", "both wrote one");
            sense.ExampleSentences.Select(e => e.Sentence["en"].GetPlainText()).Should().Equal("Lite", "added");
        }
    }

    /// <summary>The same when FieldWorks took only the example out, or the sense and then the example out of that</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task WhatFwLiteWroteInAnExampleThatFieldWorksTookOut_Stays(bool fieldWorksMovedTheSenseToo, bool onlyTheSenseIsDeleted)
    {
        await Import("From(moved:example)", "Into(own)", "Other()");
        await FwData.AddTranslation(Id("From"), Id("moved"), Id("example"), new Translation { Id = Id("translation"), Text = { ["en"] = new RichString("old", "en") } });
        await Sync();
        await Task.Delay(10);
        var time = DateTimeOffset.UtcNow;
        if (fieldWorksMovedTheSenseToo) await FwData.MoveSense(Id("Other"), Id("moved"), new(null, null), MoveKind.Reparent);
        await FwData.MoveExampleSentence(Id("Into"), Id("own"), Id("example"), new(null, null), MoveKind.Reparent);

        await Receive(time,
            onlyTheSenseIsDeleted ? (Id("moved"), new DeleteChange<Sense>(Id("moved"))) : (Id("From"), new DeleteChange<Entry>(Id("From"))),
            (Id("example"), new JsonPatchExampleSentenceChange(Id("example"), new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], new RichString("Lite", "en")).Patch)),
            (Id("example"), new UpdateTranslationChange(Id("example"), Id("translation"), new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("Lite", "en")).Patch)));

        await Sync();
        foreach (var api in new[] { FwData, Crdt })
        {
            var example = (await api.GetEntry(Id("Into")))!.Senses.Single().ExampleSentences.Single();
            example.Id.Should().Be(Id("example"));
            example.Sentence["en"].GetPlainText().Should().Be("Lite");
            example.Translations.Single().Text["en"].GetPlainText().Should().Be("Lite");
        }
    }

    /// <summary>The same for everything that isn't a text of the sense or example itself</summary>
    [Fact]
    public async Task WhatFwLitePutInASenseThatFieldWorksTookOutOfADeletedEntry_Stays()
    {
        fixture.FwDataApi.ReadCustomFieldValues = true;
        foreach (var name in new[] { "Taken", "WrittenByBoth" })
        {
            var field = new FieldDescription(fixture.FwDataApi.Cache) { Class = LexSenseTags.kClassId, Name = name, Userlabel = name, HelpString = "", Type = CellarPropertyType.String, WsSelector = -1 };
            fixture.FwDataApi.Do(field.UpdateCustomField);
        }
        static Guid FieldId(string name) => CustomFieldDefinition.MakeId(CustomFieldClass.Sense, "String", name);
        var partOfSpeech = await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "Lite" } });
        var domains = new List<SemanticDomain>();
        foreach (var name in new[] { "removed", "Lite", "FieldWorks" })
            domains.Add(await FwData.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = $"9.{name}", Abbreviation = { ["en"] = name }, Name = { ["en"] = name } }));
        await Import("From(moved:example)", "Into(own)");
        await FwData.AddSemanticDomainToSense(Id("moved"), domains[0]);
        foreach (var name in new[] { "removedPicture", "keptPicture" })
            await FwData.CreatePicture(Id("From"), Id("moved"), new Picture { Id = Id(name), MediaUri = new MediaUri(Guid.NewGuid(), "localhost"), Caption = { ["en"] = new RichString("old", "en") } });
        foreach (var name in new[] { "changed", "removedTranslation" })
            await FwData.AddTranslation(Id("From"), Id("moved"), Id("example"), new Translation { Id = Id(name), Text = { ["en"] = new RichString("old", "en") } });
        await Sync();
        await Task.Delay(10);
        var time = DateTimeOffset.UtcNow;
        await FwData.MoveSense(Id("Into"), Id("moved"), new(null, null), MoveKind.Reparent);
        await FwData.AddSemanticDomainToSense(Id("moved"), domains[2]);
        await FwData.SetCustomFieldTexts<Sense>(Id("Into"), Id("moved"), [new(FieldId("WrittenByBoth"), "en", new RichString("FieldWorks", "en"))]);

        await Receive(time,
            (Id("From"), new DeleteChange<Entry>(Id("From"))),
            (Id("moved"), new SetPartOfSpeechChange(Id("moved"), partOfSpeech.Id)),
            (Id("moved"), new AddSemanticDomainChange(domains[1], Id("moved"))),
            (Id("moved"), new RemoveSemanticDomainChange(domains[0].Id, Id("moved"))),
            (Id("moved"), new SetCustomFieldTextChange<Sense>(Id("moved"), FieldId("Taken"), "en", new RichString("Lite", "en"))),
            (Id("moved"), new SetCustomFieldTextChange<Sense>(Id("moved"), FieldId("WrittenByBoth"), "fr", new RichString("Lite", "fr"))),
            (Id("moved"), new RemoveSensePictureChange(Id("removedPicture"), Id("moved"))),
            (Id("moved"), new UpdateSensePictureChange(Id("keptPicture"), Id("moved"), new UpdateObjectInput<Picture>().Set(p => p.Caption["en"], new RichString("Lite", "en")).Patch)),
            (Id("moved"), new CreateSensePictureChange(new Picture { Id = Id("addedPicture"), MediaUri = new MediaUri(Guid.NewGuid(), "localhost") }, Id("moved"))),
            (Id("example"), new RemoveTranslationChange(Id("example"), Id("removedTranslation"))),
            (Id("example"), new UpdateTranslationChange(Id("example"), Id("changed"), new UpdateObjectInput<Translation>().Set(t => t.Text["en"], new RichString("Lite", "en")).Patch)),
            (Id("example"), new AddTranslationChange(Id("example"), new Translation { Id = Id("addedTranslation"), Text = { ["en"] = new RichString("added", "en") } })));

        await Sync();
        foreach (var api in new[] { FwData, Crdt })
        {
            var sense = (await api.GetEntry(Id("Into")))!.Senses.Single(s => s.Id == Id("moved"));
            sense.PartOfSpeechId.Should().Be(partOfSpeech.Id);
            sense.SemanticDomains.Select(d => d.Id).Should().BeEquivalentTo([domains[1].Id, domains[2].Id]);
            sense.CustomFields!.Texts[FieldId("Taken")]["en"].GetPlainText().Should().Be("Lite");
            sense.CustomFields.Texts[FieldId("WrittenByBoth")].Should().ContainSingle().Which.Value.GetPlainText().Should().Be("FieldWorks");
            sense.Pictures.Select(p => p.Id).Should().Equal(Id("keptPicture"), Id("addedPicture"));
            sense.Pictures[0].Caption["en"].GetPlainText().Should().Be("Lite");
            sense.ExampleSentences.Single().Translations.Select(t => t.Text["en"].GetPlainText()).Should().BeEquivalentTo("Lite", "added");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatFwLiteDeletedByItself_StaysDeletedWhereFieldWorksTookIt(bool isMoveSyncedFirst)
    {
        await Import("From(moved:example:gone also-gone:kept)", "Into(own)");
        await Task.Delay(10);
        var time = DateTimeOffset.UtcNow;
        await Task.Delay(10);
        await FwData.MoveSense(Id("Into"), Id("moved"), new(null, null), MoveKind.Reparent);
        await FwData.MoveSense(Id("Into"), Id("also-gone"), new(null, null), MoveKind.Reparent);
        if (isMoveSyncedFirst) await Sync();

        await Receive(time,
            (Id("gone"), new DeleteChange<ExampleSentence>(Id("gone"))),
            (Id("also-gone"), new DeleteChange<Sense>(Id("also-gone"))),
            (Id("From"), new DeleteChange<Entry>(Id("From"))));

        await SyncShouldGive("Into(own moved:example)");
    }

    /// <summary>Whoever deleted the entry in FW Lite saw the sense in it</summary>
    /// <summary>FieldWorks took it to where it was, and that is synced. Who moved it on and deleted that saw it there</summary>
    [Fact]
    public async Task WhatFieldWorksHadMovedEarlier_StaysDeletedWithWhatFwLiteMovedItInto()
    {
        await Import("A(s a:e)", "B(b)", "C(c)", "K(k)");
        await FwData.MoveSense(Id("B"), Id("s"), new(null, null), MoveKind.Reparent);
        await FwData.MoveExampleSentence(Id("B"), Id("b"), Id("e"), new(null, null), MoveKind.Reparent);
        await Sync();
        await Task.Delay(10);

        await Receive(DateTimeOffset.UtcNow,
            (Id("s"), new MoveSenseToEntryChange(Id("s"), Id("C"), 2)),
            (Id("e"), new MoveExampleSentenceToSenseChange(Id("e"), Id("c"), 2)),
            (Id("C"), new DeleteChange<Entry>(Id("C"))));

        await SyncShouldGive("A(a) B(b) K(k)");
    }

    /// <summary>Nobody did anything on the other side. The examples, pictures and part of speech used to go with the old word</summary>
    [Theory]
    [InlineData(true, "From")]
    [InlineData(true, "A")]
    [InlineData(false, "From")]
    [InlineData(false, "A")]
    public async Task WhatWasTakenOutOfAWordThatIsDeletedInTheSameSync_KeepsAllItHas(bool inFieldWorks, string from)
    {
        var partOfSpeech = await FwData.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { ["en"] = "noun " + Guid.NewGuid() } });
        await Import($"{from}(moved:one:two left:out)", "Into(own)");
        await FwData.SetSensePartOfSpeech(Id("moved"), partOfSpeech.Id);
        await FwData.CreatePicture(Id(from), Id("moved"), new Picture { Id = Id("picture"), MediaUri = new(Guid.NewGuid(), "localhost") });
        await Sync();

        var api = inFieldWorks ? FwData : Crdt;
        await api.MoveSense(Id("Into"), Id("moved"), new(Id("own"), null), MoveKind.Reparent);
        await api.MoveExampleSentence(Id("Into"), Id("own"), Id("out"), new(null, null), MoveKind.Reparent);
        await api.DeleteEntry(Id(from));

        await SyncShouldGive("Into(own:out moved:one:two)");
        await ShouldHaveAll(Id("Into"), partOfSpeech);
    }

    /// <summary>The same when both took it out, to different words. FieldWorks wins, as always</summary>
    [Theory]
    [InlineData("From")]
    [InlineData("A")]
    public async Task WhatBothTookOutOfAWordThatFwLiteThenDeletes_KeepsAllItHas(string from)
    {
        var partOfSpeech = await FwData.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { ["en"] = "noun " + Guid.NewGuid() } });
        await Import($"{from}(moved:one:two last)", "Into(own)", "Third(other)");
        await FwData.SetSensePartOfSpeech(Id("moved"), partOfSpeech.Id);
        await FwData.CreatePicture(Id(from), Id("moved"), new Picture { Id = Id("picture"), MediaUri = new(Guid.NewGuid(), "localhost") });
        await Sync();

        await FwData.MoveSense(Id("Into"), Id("moved"), new(Id("own"), null), MoveKind.Reparent);
        await Crdt.MoveSense(Id("Third"), Id("moved"), new(Id("other"), null), MoveKind.Reparent);
        await Crdt.DeleteEntry(Id(from));

        await SyncShouldGive("Into(own moved:one:two) Third(other)");
        await ShouldHaveAll(Id("Into"), partOfSpeech);
    }

    /// <summary>The move and the delete arrive together, from another device</summary>
    [Theory]
    [InlineData(false, "Into(own) Third(other moved:one:two)")]
    [InlineData(true, "Into(own moved:one:two) Third(other)")]
    public async Task WhatAnotherDeviceTookOutOfAWordBeforeItDeletedThat_KeepsItsExamples(bool movedByFieldWorks, string expected)
    {
        await Import("From(moved:one:two last)", "Into(own)", "Third(other)");
        await Task.Delay(10);
        var time = DateTimeOffset.UtcNow;
        await Task.Delay(10);
        if (movedByFieldWorks)
        {
            await FwData.MoveSense(Id("Into"), Id("moved"), new(Id("own"), null), MoveKind.Reparent);
            await Sync();
        }

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Third"), 2)),
            (Id("From"), new DeleteChange<Entry>(Id("From"))));

        await SyncShouldGive(expected);
    }

    private async Task ShouldHaveAll(Guid entryId, PartOfSpeech partOfSpeech)
    {
        foreach (var side in new[] { FwData, Crdt })
        {
            var moved = (await side.GetSense(entryId, Id("moved")))!;
            moved.PartOfSpeechId.Should().Be(partOfSpeech.Id);
            moved.Pictures.Select(p => p.Id).Should().Equal(Id("picture"));
        }
    }

    /// <summary>
    /// FieldWorks had moved it there before, and somebody in FW Lite moved it back. Who deletes the word then doesn't know that FieldWorks has moved it there again.
    /// A sync that was killed before it saved its snapshot would look the same, but FwHeadless finishes such a one first, see MergeInForkTests.
    /// </summary>
    [Fact]
    public async Task WhatFieldWorksTookOutASecondTime_StaysToo()
    {
        await Import("From(moved:example last)", "Into(own)");
        await FwData.MoveSense(Id("Into"), Id("moved"), new(Id("own"), null), MoveKind.Reparent);
        await Sync();
        await Crdt.MoveSense(Id("From"), Id("moved"), new(null, Id("last")), MoveKind.Reparent);
        await SyncShouldGive("From(moved:example last) Into(own)");

        await FwData.MoveSense(Id("Into"), Id("moved"), new(Id("own"), null), MoveKind.Reparent);
        await Crdt.DeleteEntry(Id("From"));

        await SyncShouldGive("Into(own moved:example)");
    }

    /// <summary>FieldWorks moved it too, but not out of the word that FW Lite deleted</summary>
    /// <param name="movedOn">by somebody in FW Lite who hadn't heard of the delete</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatFwLiteMovedIntoAWordAndDeletedWithIt_StaysDeletedWhereverFieldWorksMovedIt(bool movedOn)
    {
        await Import("A(s a:e)", "B(b)", "C(c)", "D(d)", "K(k)");
        await Task.Delay(10);
        await FwData.MoveSense(Id("K"), Id("s"), new(null, null), MoveKind.Reparent);
        await FwData.MoveExampleSentence(Id("K"), Id("k"), Id("e"), new(null, null), MoveKind.Reparent);

        await Receive(DateTimeOffset.UtcNow,
            (Id("s"), new MoveSenseToEntryChange(Id("s"), Id("B"), 2)),
            (Id("e"), new MoveExampleSentenceToSenseChange(Id("e"), Id("c"), 2)),
            (Id("B"), new DeleteChange<Entry>(Id("B"))),
            (Id("C"), new DeleteChange<Entry>(Id("C"))));
        if (movedOn)
        {
            await Task.Delay(10);
            await Receive(DateTimeOffset.UtcNow, (Id("s"), new MoveSenseToEntryChange(Id("s"), Id("D"), 2)), (Id("e"), new MoveExampleSentenceToSenseChange(Id("e"), Id("d"), 2)));
        }

        await SyncShouldGive("A(a) D(d) K(k)");
    }

    /// <summary>FieldWorks did nothing with it, so there is nothing to bring back</summary>
    [Fact]
    public async Task WhatWasDeletedWithItsWordAndThenMovedInFwLite_StaysDeleted()
    {
        await Import("A(s a:e)", "B(b)");
        await Task.Delay(10);

        await Receive(DateTimeOffset.UtcNow,
            (Id("A"), new DeleteChange<Entry>(Id("A"))),
            (Id("s"), new MoveSenseToEntryChange(Id("s"), Id("B"), 2)),
            (Id("e"), new MoveExampleSentenceToSenseChange(Id("e"), Id("b"), 2)));

        await SyncShouldGive("B(b)");
    }

    /// <summary>FieldWorks only took it to somewhere else that FW Lite deleted as well</summary>
    [Theory]
    [InlineData("", "A", "B(b) K(k)", false)]
    [InlineData("", "A", "B(b) K(k)", true)]
    [InlineData("e>s2", "A", "B(b) K(k)", false)]
    [InlineData("e>s2", "A", "B(b) K(k)", true)]
    [InlineData("e>s2", "s2", "A(s) B(b) K(k)", false)]
    [InlineData("e>s2", "s2", "A(s) B(b) K(k)", true)]
    [InlineData("e>s2", "s s2", "A() B(b) K(k)", false)]
    [InlineData("e>s2", "s s2", "A() B(b) K(k)", true)]
    [InlineData("s>B", "A B", "K(k)", false)]
    [InlineData("s>B", "A B", "K(k)", true)]
    [InlineData("e>b", "A B", "K(k)", false)]
    [InlineData("e>b", "A B", "K(k)", true)]
    [InlineData("e>b", "A b", "B() K(k)", false)]
    [InlineData("e>b", "A b", "B() K(k)", true)]
    [InlineData("s>B e>k", "A B", "K(k:e)", false)]
    [InlineData("s>B e>k", "A B", "K(k:e)", true)]
    [InlineData("e>s2 s2>B", "A", "B(b s2:e2:e) K(k)", false)]
    [InlineData("e>s2 s2>B", "A", "B(b s2:e2:e) K(k)", true)]
    [InlineData("e>s2 s2>B", "A B", "K(k)", false)]
    [InlineData("e>s2 s2>B", "A B", "K(k)", true)]
    public async Task WhatFieldWorksTookToAPlaceThatFwLiteDeletedToo_StaysDeleted(string moves, string deletes, string expected, bool isMoveSyncedFirst)
    {
        await Import("A(s:e s2:e2)", "B(b)", "K(k)");
        await Task.Delay(10);
        var time = DateTimeOffset.UtcNow;
        await Task.Delay(10);
        foreach (var move in moves.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => m.Split('>')))
        {
            if (move[1].Length == 1 && char.IsUpper(move[1][0])) await FwData.MoveSense(Id(move[1]), Id(move[0]), new(null, null), MoveKind.Reparent);
            else await FwData.MoveExampleSentence((await FwData.GetAllEntries().ToArrayAsync()).Single(e => e.Senses.Any(s => s.Id == Id(move[1]))).Id, Id(move[1]), Id(move[0]), new(null, null), MoveKind.Reparent);
        }
        if (isMoveSyncedFirst) await Sync();
        await Receive(time, [.. deletes.Split(' ').Select(name => (Id(name), (IChange)(char.IsUpper(name[0]) ? new DeleteChange<Entry>(Id(name)) : new DeleteChange<Sense>(Id(name)))))]);

        await SyncShouldGive(expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatWasDeletedInFwLiteWithTheEntry_StaysDeleted(bool isAlsoDeletedInFieldWorks)
    {
        await Import("From(moved last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => isAlsoDeletedInFieldWorks ? FwData.DeleteEntry(Id("Into")) : Task.CompletedTask, movedBeforeTheSync: true);

        await Receive(time,
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("Into"), new DeleteChange<Entry>(Id("Into"))));

        await SyncShouldGive("From(last)");
    }

    [Fact]
    public async Task AnExampleThatWasDeletedInFwLiteWithTheEntryItWasMovedInto_StaysDeleted()
    {
        await Import("From(sense:moved)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time,
            (Id("moved"), new MoveExampleSentenceToSenseChange(Id("moved"), Id("own"), 2)),
            (Id("Into"), new DeleteChange<Entry>(Id("Into"))));

        await SyncShouldGive("From(sense)");
    }

    [Fact]
    public async Task ADeleteThatWasUndone_DoesntMatter()
    {
        await Import("From(moved last)", "Into(own)");
        var moved = (await Crdt.GetSense(Id("From"), Id("moved")))!;
        await Crdt.DeleteSense(Id("From"), Id("moved"));
        await Crdt.SubmitCreateSense(Id("From"), moved, new(null, Id("last")));
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(moved last)");
    }

    /// <summary>The server stopped after it had created the sense again, so the snapshot is still the old one</summary>
    [Fact]
    public async Task AfterAStopHalfway_TheRestStillComesBack()
    {
        await Import("From(first moved:example)", "Into(own)", "Complex()");
        await FwData.CreateComplexFormComponent(new ComplexFormComponent { ComplexFormEntryId = Id("Complex"), ComponentEntryId = Id("From"), ComponentSenseId = Id("moved") });
        await Sync();
        var moved = (await Crdt.GetSense(Id("From"), Id("moved")))!;
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));
        using (AsFwHeadless()) await Crdt.SubmitCreateSense(Id("From"), moved, new(Id("first"), null));

        await SyncShouldGive("Complex() From(first moved:example)");
        (await FwData.GetEntry(Id("From")))!.ComplexForms.Select(c => (c.ComplexFormEntryId, c.ComponentSenseId)).Should().Equal((Id("Complex"), Id("moved")));
    }

    /// <summary>FieldWorks edited it too. Where both changed the same, FieldWorks wins as always.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatFwLiteChangedInItMeanwhile_IsKept(bool movedBeforeTheSync)
    {
        await Import("From(moved:example)", "Into(own)");
        await FwData.CreatePicture(Id("From"), Id("moved"), new Picture { Id = Id("removed"), MediaUri = new MediaUri(Guid.NewGuid(), "localhost"), Caption = { ["en"] = new RichString("removed", "en") } });
        await FwData.CreatePicture(Id("From"), Id("moved"), new Picture { Id = Id("kept"), MediaUri = new MediaUri(Guid.NewGuid(), "localhost"), Caption = { ["en"] = new RichString("kept", "en") } });
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync);
        await FwData.UpdateSense(Id("From"), Id("moved"), new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], new RichString("FieldWorks", "en")).Set(s => s.Gloss["fr"], "FieldWorks"));

        await Receive(time,
        [
            (Id("moved"), new RemoveSensePictureChange(Id("removed"), Id("moved"))),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            .. new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "FW Lite").Set(s => s.Gloss["fr"], "FW Lite").Patch.ToChanges(Id("moved")).Select(c => (Id("moved"), c)),
            (Id("example"), new JsonPatchExampleSentenceChange(Id("example"), new UpdateObjectInput<ExampleSentence>().Set(e => e.Sentence["en"], new RichString("FW Lite", "en")).Patch)),
        ]);

        await SyncShouldGive("From(moved:example)");
        foreach (var api in new[] { FwData, Crdt })
        {
            var sense = (await api.GetSense(Id("From"), Id("moved")))!;
            sense.Gloss.Values.Values.Should().BeEquivalentTo("FW Lite", "FieldWorks");
            sense.Definition["en"].GetPlainText().Should().Be("FieldWorks");
            sense.Pictures.Select(p => p.Id).Should().Equal(Id("kept"));
            sense.ExampleSentences.Single().Sentence["en"].GetPlainText().Should().Be("FW Lite");
        }
    }

    [Theory]
    [InlineData("Existing")]
    [InlineData("New")]
    public async Task ExamplesThatWereDeletedOrMovedBefore_DontComeBackWithWhatFieldWorksMovedElsewhere(string elsewhere)
    {
        await Import("From(moved:example:gone:away sense:gone-too)", "Into(own)", "Existing(other)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        if (elsewhere == "New") await FwData.CreateEntry(new Entry { Id = Id("New"), LexemeForm = { ["en"] = "New" } });
        await FwData.MoveSense(Id(elsewhere), Id("moved"), new(null, null), MoveKind.Reparent);

        await Receive(time,
            (Id("gone"), new DeleteChange<ExampleSentence>(Id("gone"))),
            (Id("away"), new MoveExampleSentenceToSenseChange(Id("away"), Id("other"), 1)),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("From"), new DeleteChange<Entry>(Id("From"))));

        await SyncShouldGive(elsewhere == "New" ? "Existing(other:away) New(moved:example)" : "Existing(other:away moved:example)");
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var gone = Id("gone");
        (await db.Set<ChangeEntity<IChange>>().CountAsync(c => c.EntityId == gone)).Should().Be(2, "it isn't created again and deleted again: a stop in between would keep it");
    }

    /// <summary>But not what FieldWorks or FW Lite deleted</summary>
    [Fact]
    public async Task AnExampleThatWasAddedInFwLiteBeforeTheMove_StaysInTheSense()
    {
        await Import("From(moved:example:deleted-before:deleted-now)", "Into(own)");
        await FwData.DeleteExampleSentence(Id("From"), Id("moved"), Id("deleted-before"));
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await FwData.DeleteExampleSentence(Id("From"), Id("moved"), Id("deleted-now"));

        await Receive(time,
            (Id("deleted-in-lite"), new CreateExampleSentenceChange(new ExampleSentence { Id = Id("deleted-in-lite"), Order = 3 }, Id("moved"))),
            (Id("deleted-in-lite"), new DeleteChange<ExampleSentence>(Id("deleted-in-lite"))),
            (Id("added"), new CreateExampleSentenceChange(new ExampleSentence { Id = Id("added"), Order = 2, Sentence = { ["en"] = new RichString("added", "en") } }, Id("moved"))),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(moved:example:added)");
    }

    [Fact]
    public async Task ExamplesThatWereMovedInFwLiteBefore_StayWhereTheyWerePut()
    {
        await Import("From(moved:one:to-second:three:also-gone:four second:to-moved:two last:to-gone)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);

        await Receive(time,
            (Id("to-moved"), new MoveExampleSentenceToSenseChange(Id("to-moved"), Id("moved"), 1.5)),
            (Id("also-gone"), new MoveExampleSentenceToSenseChange(Id("also-gone"), Id("own"), 4)),
            (Id("to-second"), new MoveExampleSentenceToSenseChange(Id("to-second"), Id("second"), 3)),
            (Id("to-gone"), new MoveExampleSentenceToSenseChange(Id("to-gone"), Id("own"), 3)),
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            (Id("second"), new MoveSenseToEntryChange(Id("second"), Id("Into"), 3)));

        await SyncShouldGive("From(moved:one:to-moved:three:also-gone:four second:two:to-second last:to-gone)");
    }

    /// <summary>Deleted when the sense was gone already</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ItComesBackWithoutAPartOfSpeechOrDomainThatIsDeletedSince(bool setInFwLite, bool deletedInFieldWorks)
    {
        var partOfSpeech = await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "deleted" } });
        var domain = await FwData.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "9.9.9", Abbreviation = { ["en"] = "9.9.9" }, Name = { ["en"] = "deleted" } });
        await Import("From(moved last)", "Into(own)");
        if (!setInFwLite)
        {
            await FwData.SetSensePartOfSpeech(Id("moved"), partOfSpeech.Id);
            await FwData.AddSemanticDomainToSense(Id("moved"), domain);
        }
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: false);
        await Receive(time,
        [
            .. setInFwLite ? new (Guid, IChange)[] { (Id("moved"), new SetPartOfSpeechChange(Id("moved"), partOfSpeech.Id)), (Id("moved"), new AddSemanticDomainChange(domain, Id("moved"))) } : [],
            (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)),
            .. deletedInFieldWorks ? [] : new (Guid, IChange)[] { (partOfSpeech.Id, new DeleteChange<PartOfSpeech>(partOfSpeech.Id)), (domain.Id, new DeleteChange<SemanticDomain>(domain.Id)) },
        ]);
        if (deletedInFieldWorks)
        {
            await FwData.DeletePartOfSpeech(partOfSpeech.Id);
            await FwData.DeleteSemanticDomain(domain.Id);
        }

        await SyncShouldGive("From(moved last)");
        foreach (var api in new[] { FwData, Crdt })
        {
            var sense = (await api.GetSense(Id("From"), Id("moved")))!;
            (sense.PartOfSpeechId, sense.PartOfSpeech).Should().Be((null, null));
            sense.SemanticDomains.Should().BeEmpty();
        }
    }

    /// <summary>FieldWorks deletes the file along with the last picture that shows it. A file can also be missing by itself.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ItComesBackWhenThePictureFileIsDeletedSince(bool withThePicture)
    {
        await Import("From(moved last)", "Into(own)");
        var folder = Path.Combine(fixture.FwDataApi.Cache.LangProject.LinkedFilesRootDir, "Pictures");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{Guid.NewGuid()}.jpg");
        await File.WriteAllTextAsync(file, "picture");
        var uri = fixture.Services.GetRequiredService<IMediaAdapter>().MediaUriFromPath(file, fixture.FwDataApi.Cache);
        await FwData.CreatePicture(Id("From"), Id("moved"), new Picture { Id = Id("picture"), MediaUri = uri });
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: false);
        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));
        if (withThePicture) await FwData.DeletePicture(Id("From"), Id("moved"), Id("picture"));
        File.Delete(file);

        await SyncShouldGive("From(moved last)");
        foreach (var api in new[] { FwData, Crdt })
            (await api.GetSense(Id("From"), Id("moved")))!.Pictures.Select(p => p.Id).Should().Equal(withThePicture ? [] : [Id("picture")]);
    }

    [Fact]
    public async Task PicturesThatFieldWorksMovedOrDeletedMeanwhile_AreWhereItHasThem()
    {
        await Import("From(moved last)", "Into(own)");
        foreach (var name in new[] { "stays", "goes", "deleted" })
            await FwData.CreatePicture(Id("From"), Id("moved"), new Picture { Id = Id(name), MediaUri = new MediaUri(Guid.NewGuid(), "localhost") });
        await Sync();
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await FwData.MovePicture(Id("From"), Id("last"), Id("goes"), new(null, null), MoveKind.Reparent);
        await FwData.DeletePicture(Id("From"), Id("moved"), Id("deleted"));

        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(moved last)");
        foreach (var api in new[] { FwData, Crdt })
            (await api.GetEntry(Id("From")))!.Senses.Select(s => s.Pictures.Select(p => p.Id).Single()).Should().Equal(Id("stays"), Id("goes"));
    }

    /// <summary>A device that was offline for longer sends its part only after the sense is back</summary>
    [Fact]
    public async Task AMoveThatArrivesAfterItCameBack_ChangesNothingMore()
    {
        await Import("From(moved:example last)", "Into(own)", "Other()");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));
        await SyncShouldGive("From(moved:example last) Other()");

        await Receive(time.AddTicks(10), (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 3)));

        await SyncShouldGive("From(moved:example last) Other()");
    }

    public enum MoveArrives { BeforeTheRestore, AfterTheRestore, AfterASyncWithTheRestore, WithASyncBeforeTheRestore }
    public enum Repair { Never, BeforeTheSync, AfterTheSync }

    public static IEnumerable<object[]> RestoredCases() =>
        from what in new[] { "sense", "example", "component", "variant" }
        from movedBeforeTheDelete in new[] { true, false }
        from arrives in Enum.GetValues<MoveArrives>()
        from repair in Enum.GetValues<Repair>()
        where what is "sense" or "example" || (movedBeforeTheDelete && repair != Repair.BeforeTheSync)
        select new object[] { what, movedBeforeTheDelete, arrives, repair };

    /// <summary>
    /// Somebody restores in FW Lite what was deleted in FieldWorks. If they didn't know of the move, their device brings the part back later, or another one does,
    /// see <see cref="EntryRestoreService.RestoreLateParts"/>. FieldWorks must not lose it in the meantime, because it knows more about it than FW Lite.
    /// </summary>
    [Theory]
    [MemberData(nameof(RestoredCases))]
    public async Task WhatWasMovedIntoARestoredEntry_IsNeverDeleted(string what, bool movedBeforeTheDelete, MoveArrives arrives, Repair repair)
    {
        await Import("From(first moved:example last:second)", "Into(own:other)", "Linked()");
        if (what == "component") await FwData.CreateComplexFormComponent(new() { ComplexFormEntryId = Id("Linked"), ComponentEntryId = Id("From"), ComponentSenseId = Id("moved") });
        if (what == "variant") await FwData.CreateVariant(new() { VariantEntryId = Id("Linked"), MainEntryId = Id("From"), MainSenseId = Id("moved") });
        await Sync();
        var isExample = what == "example";
        var (cache, id) = (fixture.FwDataApi.Cache, Id(isExample ? "example" : "moved"));
        var inFieldWorks = cache.ServiceLocator.GetObject(id);
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheDelete);
        await Task.Delay(10);

        if (arrives is MoveArrives.BeforeTheRestore or MoveArrives.WithASyncBeforeTheRestore) await ReceiveMove();
        if (arrives is MoveArrives.WithASyncBeforeTheRestore) await Sync();
        await fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(Id("Into"));
        if (repair == Repair.Never) await RestoreIsFromAnotherDevice();
        if (arrives is MoveArrives.AfterASyncWithTheRestore) await Sync();
        if (arrives is MoveArrives.AfterTheRestore or MoveArrives.AfterASyncWithTheRestore) await ReceiveMove();
        if (repair == Repair.BeforeTheSync) await LaterRestore();
        await Sync();
        inFieldWorks.IsValidObject.Should().BeTrue("nobody deleted it");
        if (repair == Repair.AfterTheSync) await LaterRestore();
        await Sync();

        inFieldWorks.IsValidObject.Should().BeTrue("nobody deleted it");
        await SyncShouldGive((isExample, arrives) switch
        {
            // The first sync undid the move
            (_, MoveArrives.WithASyncBeforeTheRestore) => "From(first moved:example last:second) Into(own:other) Linked()",
            (true, _) => "From(first moved last:second) Into(own:other:example) Linked()",
            _ => "From(first last:second) Into(own:other moved:example) Linked()",
        });
        foreach (var api in new[] { FwData, Crdt })
        {
            var linked = (await api.GetEntry(Id("Linked")))!;
            linked.Components.Select(c => c.ComponentSenseId).Should().Equal(what == "component" ? [Id("moved")] : []);
            linked.VariantOf.Select(v => v.MainSenseId).Should().Equal(what == "variant" ? [Id("moved")] : []);
        }

        Task ReceiveMove() => Receive(time, (id, isExample ? new MoveExampleSentenceToSenseChange(id, Id("own"), 2) : new MoveSenseToEntryChange(id, Id("Into"), 2)));
        Task LaterRestore() => fixture.Services.GetRequiredService<EntryRestoreService>().RestoreLateParts();
    }

    [Fact]
    public async Task WhatFieldWorksDeletedItself_DoesntComeBackInARestoredEntry()
    {
        await Import("From(first moved:example last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(Id("Into"));
        await FwData.DeleteSense(Id("From"), Id("moved"));

        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));

        await SyncShouldGive("From(first last) Into(own)");
    }

    [Fact]
    public async Task ADryRunRestoresNothing_AndSaysSo()
    {
        await Import("From(first moved:example last)", "Into(own)");
        var time = await DeleteInFieldWorks(() => FwData.DeleteEntry(Id("Into")), movedBeforeTheSync: true);
        await fixture.Services.GetRequiredService<EntryRestoreService>().RestoreEntry(Id("Into"));
        await Receive(time, (Id("moved"), new MoveSenseToEntryChange(Id("moved"), Id("Into"), 2)));
        var (crdt, fwData) = (await Show(Crdt), await Show(FwData));
        var snapshot = await fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(fixture.FwDataApi.Project);

        var result = await fixture.SyncService.SyncDryRun(fixture.CrdtApi, fixture.FwDataApi, snapshot!);

        (await Show(Crdt)).Should().Be(crdt);
        (await Show(FwData)).Should().Be(fwData);
        result.CrdtDryRunRecords.Should().ContainSingle(r => r.Method == nameof(CrdtMiniLcmApi.RestoreEverybodysLateParts));
        result.FwDataDryRunRecords.Should().NotContain(r => r.Method.StartsWith("Delete"));
    }

    private async Task RestoreIsFromAnotherDevice()
    {
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        await db.Set<Commit>().OrderByDescending(c => c.HybridDateTime.DateTime).Take(1).ExecuteUpdateAsync(set => set.SetProperty(c => c.ClientId, Guid.NewGuid()));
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

    /// <returns>When the move is made</returns>
    private async Task<DateTimeOffset> DeleteInFieldWorks(Func<Task> delete, bool movedBeforeTheSync)
    {
        await Task.Delay(10);
        var before = DateTimeOffset.UtcNow;
        await Task.Delay(10);
        await delete();
        await Sync();
        await Task.Delay(10);
        return movedBeforeTheSync ? before : DateTimeOffset.UtcNow;
    }

    /// <summary>As from another device</summary>
    private Task Receive(DateTimeOffset time, params (Guid EntityId, IChange Change)[] changes) => Receive(fixture, time, changes);

    internal static async Task Receive(SyncFixture fixture, DateTimeOffset time, params (Guid EntityId, IChange Change)[] changes)
    {
        var clientId = Guid.NewGuid();
        await ((ISyncable)fixture.Services.GetRequiredService<DataModel>()).AddRangeFromSync(changes.Select((change, index) =>
        {
            var id = Guid.NewGuid();
            return new ReceivedCommit(id, new(time, index))
            {
                ClientId = clientId,
                ChangeEntities = [new ChangeEntity<IChange> { Index = 0, CommitId = id, EntityId = change.EntityId, Change = change.Change }],
            };
        }));
    }

    private class ReceivedCommit : Commit
    {
        [SetsRequiredMembers]
        public ReceivedCommit(Guid id, HybridDateTime time) : base(id, time) => HybridDateTime = time;
    }

    private IDisposable AsFwHeadless() =>
        fixture.Services.GetRequiredService<CommitMetadataInterceptor>().Intercept(metadata => metadata.AuthorName = CommitHelpers.FieldWorksAuthorName);

    private async Task<SyncResult> Sync()
    {
        using var stamp = AsFwHeadless();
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
        return string.Join(' ', (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => names[e.Id], StringComparer.Ordinal)
            .Select(e => $"{names[e.Id]}({string.Join(' ', e.Senses.Select(s => string.Join(':', s.ExampleSentences.Select(x => names[x.Id]).Prepend(names[s.Id]))))})"));
    }
}
