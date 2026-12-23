using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>Objects that FLEx embeds in a text refer to something by its id. A sync must never change that id.</summary>
public class RichTextObjectSyncTests : IAsyncLifetime
{
    private const string ObjectChar = "\uFFFC";
    // As UTF-16 these start with half a surrogate pair, which JSON can't hold (true for 1 in 5 random ids)
    private const string IdJsonCantHold = "d8001234-1234-4321-8765-123456789abc";
    private const string OrdinaryId = "3b88fba7-10c7-4e14-9ee0-3f0dda060a0d";
    // Postgres refuses \u0000 in JSON
    private const string IdWithZeros = "00001234-1234-4321-8765-123456789abc";

    private SyncFixture _fixture = null!;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;
    private CrdtMiniLcmApi Crdt => _fixture.CrdtApi;
    private ProjectSnapshotService Snapshots => _fixture.Services.GetRequiredService<ProjectSnapshotService>();
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _senseId = Guid.NewGuid();
    private readonly Guid _exampleId = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        _fixture = SyncFixture.Create(Guid.NewGuid().ToString("N"), nameof(RichTextObjectSyncTests));
        await _fixture.InitializeAsync();
        await FwData.CreateEntry(new Entry
        {
            Id = _entryId,
            LexemeForm = { { "en", "word" } },
            Senses =
            [
                new Sense { Id = _senseId, ExampleSentences = [new ExampleSentence { Id = _exampleId }] }
            ]
        });
    }

    public async Task DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Theory]
    [InlineData(IdJsonCantHold)]
    [InlineData(OrdinaryId)]
    [InlineData(IdWithZeros)]
    public async Task ObjectFromBeforeTheImport_KeepsItsId(string id)
    {
        SetFwDataTexts("see ", id);
        await Import();

        (await Sync()).Should().Be(new SyncResult(0, 0));

        AssertFwDataTexts("see " + ObjectChar, id);
    }

    [Theory]
    [InlineData(IdJsonCantHold)]
    [InlineData(OrdinaryId)]
    [InlineData(IdWithZeros)]
    public async Task ObjectAddedAfterTheImport_KeepsItsId(string id)
    {
        await Import();
        SetFwDataTexts("see ", id);

        (await Sync()).Should().Be(new SyncResult(2, 0));

        AssertFwDataTexts("see " + ObjectChar, id);
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData(IdJsonCantHold)]
    [InlineData(OrdinaryId)]
    [InlineData(IdWithZeros)]
    public async Task FirstSyncAfterUpgrade_ChangesNothing(string id)
    {
        SetFwDataTexts("see ", id);
        await Import();
        await SetCrdtTexts("see ", AsStoredByOldVersions(id));
        await SaveSnapshot();

        (await Sync()).Should().Be(new SyncResult(0, 0));

        AssertFwDataTexts("see " + ObjectChar, id);
    }

    [Theory]
    [InlineData(IdJsonCantHold)]
    [InlineData(OrdinaryId)]
    [InlineData(IdWithZeros)]
    public async Task FirstSyncAfterUpgrade_KeepsWaitingEditAndTheIdInFwData(string id)
    {
        SetFwDataTexts("see ", id);
        await Import();
        await SetCrdtTexts("see ", AsStoredByOldVersions(id));
        await SaveSnapshot();
        await SetCrdtTexts("edited ", AsStoredByOldVersions(id));

        (await Sync()).Should().Be(new SyncResult(0, 2));

        AssertFwDataTexts("edited " + ObjectChar, id);
        (await Crdt.GetSense(_entryId, _senseId))!.Definition["en"].GetPlainText().Should().Be("edited " + ObjectChar);
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    [Fact]
    public async Task FirstSyncAfterUpgrade_ChangesNothingWhenFwDataWasAlreadyDamaged()
    {
        var damaged = AsStoredByOldVersions(IdJsonCantHold);
        var damagedId = ToGuidText(damaged);
        SetFwDataTexts("see ", damagedId);
        await Import();
        await SetCrdtTexts("see ", damaged);
        await SaveSnapshot();

        (await Sync()).Should().Be(new SyncResult(0, 0));

        AssertFwDataTexts("see " + ObjectChar, damagedId);
    }

    [Fact]
    public async Task FwDataEditAfterUpgrade_RepairsTheIdInFwLite()
    {
        SetFwDataTexts("see ", IdJsonCantHold);
        await Import();
        await SetCrdtTexts("see ", AsStoredByOldVersions(IdJsonCantHold));
        await SaveSnapshot();
        SetFwDataTexts("edited ", IdJsonCantHold);

        (await Sync()).Should().Be(new SyncResult(2, 0));

        AssertFwDataTexts("edited " + ObjectChar, IdJsonCantHold);
        var crdtObject = (await Crdt.GetSense(_entryId, _senseId))!.Definition["en"].Spans[^1].ObjData;
        crdtObject.Should().Be((await FwData.GetSense(_entryId, _senseId))!.Definition["en"].Spans[^1].ObjData);
    }

    [Fact]
    public async Task TextTypedNextToAnObject_SurvivesSavingTheFwDataProject()
    {
        SetFwDataTexts("see ", IdJsonCantHold);
        await Import();
        // the viewer adds typed text to the span that the cursor is in
        var before = (await Crdt.GetSense(_entryId, _senseId))!;
        var definition = before.Definition["en"];
        var edited = new RichString([.. definition.Spans.SkipLast(1), definition.Spans[^1] with { Text = ObjectChar + " typed" }]);
        await Crdt.UpdateSense(_entryId, _senseId, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], edited));

        (await Sync()).Should().Be(new SyncResult(0, 1));

        AssertIsText(AsSavedAndLoaded(FwDataSense.Definition.get_String(FwData.Cache.DefaultAnalWs)),
            "see " + ObjectChar + " typed", IdJsonCantHold);
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    private ILexSense FwDataSense => FwData.Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(_senseId);

    /// <summary>A definition and an example's reference: the two are compared by different code</summary>
    private void SetFwDataTexts(string text, string objectId)
    {
        var ws = FwData.Cache.DefaultAnalWs;
        var builder = TsStringUtils.MakeStrBldr();
        builder.Replace(0, 0, text, TsStringUtils.PropsForWs(ws));
        TsStringUtils.InsertOrcIntoPara(new Guid(objectId), FwObjDataTypes.kodtNameGuidHot, builder, text.Length, text.Length, ws);
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("change", "undo", FwData.Cache.ActionHandlerAccessor, () =>
        {
            FwDataSense.Definition.set_String(ws, builder.GetString());
            FwDataSense.ExamplesOS[0].Reference = builder.GetString();
        });
    }

    private void AssertFwDataTexts(string text, string objectId)
    {
        AssertIsText(FwDataSense.Definition.get_String(FwData.Cache.DefaultAnalWs), text, objectId);
        AssertIsText(FwDataSense.ExamplesOS[0].Reference, text, objectId);
    }

    private static void AssertIsText(ITsString actual, string text, string objectId)
    {
        actual.Text.Should().Be(text);
        var ids = Enumerable.Range(0, actual.RunCount)
            .Select(run => TsStringUtils.GetGuidFromRun(actual, run))
            .Where(id => id != Guid.Empty);
        ids.Should().Equal(new Guid(objectId));
    }

    private ITsString AsSavedAndLoaded(ITsString text)
    {
        var writingSystems = FwData.Cache.WritingSystemFactory;
        return TsStringSerializer.DeserializeTsStringFromXml(TsStringSerializer.SerializeTsStringToXml(text, writingSystems), writingSystems);
    }

    private async Task SetCrdtTexts(string text, string objectValue)
    {
        var richText = new RichString([
            new RichSpan { Text = text, Ws = "en" },
            new RichSpan
            {
                Text = ObjectChar,
                Ws = "en",
                ObjData = new RichTextObjectData { Type = RichTextObjectDataType.NameGuid, Value = objectValue }
            }
        ]);
        await Crdt.UpdateSense(_entryId, _senseId, new UpdateObjectInput<Sense>().Set(s => s.Definition["en"], richText));
        await Crdt.UpdateExampleSentence(_entryId, _senseId, _exampleId, new UpdateObjectInput<ExampleSentence>().Set(e => e.Reference, richText));
    }

    /// <summary>The 8 UTF-16 units, as they come out of JSON</summary>
    private static string AsStoredByOldVersions(string id)
    {
        var raw = SIL.LCModel.Utils.MiscUtils.GetObjDataFromGuid(new Guid(id));
        return string.Concat(raw.Select(c => char.IsSurrogate(c) ? '\uFFFD' : c));
    }

    private static string ToGuidText(string raw)
    {
        return SIL.LCModel.Utils.MiscUtils.GetGuidFromObjData(raw).ToString();
    }

    private async Task Import()
    {
        await _fixture.SyncService.Import(Crdt, FwData);
        await SaveSnapshot();
    }

    private Task SaveSnapshot()
    {
        return Snapshots.RegenerateProjectSnapshot(Crdt, FwData.Project, keepBackup: false);
    }

    private async Task<SyncResult> Sync()
    {
        var result = await _fixture.SyncService.Sync(Crdt, FwData, (await Snapshots.GetProjectSnapshot(FwData.Project))!);
        await SaveSnapshot();
        return result;
    }
}
