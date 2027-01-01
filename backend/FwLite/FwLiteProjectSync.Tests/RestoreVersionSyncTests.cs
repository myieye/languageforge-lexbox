using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Media;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Tests;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

public class RestoreVersionSyncTests : IAsyncLifetime
{
    private readonly SyncFixture _fixture = new();
    private IMiniLcmApi Crdt => _fixture.CrdtApi;
    private FwDataMiniLcmApi FwData => _fixture.FwDataApi;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    private static RichMultiString Rich(string text) => new() { ["en"] = new RichString(text, "en") };

    private ProjectSnapshot? _lastSync;

    private async Task<(int CrdtChanges, int FwDataChanges)> Sync()
    {
        var result = await _fixture.SyncService.Sync(Crdt, FwData, _lastSync ?? await _fixture.RegenerateAndGetSnapshot());
        _lastSync = await _fixture.RegenerateAndGetSnapshot();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private async Task<Entry> Edit(IMiniLcmApi api, Guid id, Action<Entry> edit)
    {
        var before = (await api.GetEntry(id))!;
        var after = before.Copy();
        edit(after);
        return await api.UpdateEntry(before, after);
    }

    /// <summary>Goes back to the first version of the entry, its sense and its example.</summary>
    private async Task RestoreAll(Entry entry)
    {
        var history = _fixture.Services.GetRequiredService<HistoryService>();
        var service = _fixture.Services.GetRequiredService<VersionRestoreService>();
        foreach (var id in new[] { entry.Id, entry.Senses[0].Id, entry.Senses[0].ExampleSentences[0].Id })
        {
            var first = (await history.GetHistory(id).ToArrayAsync())[0].CommitId;
            var restore = (await service.GetVersionRestores(first, id)).Restore!;
            restore.LeftOut.Should().BeEmpty();
            (await service.RestoreVersion(first, id, undo: false, restore.CurrentSnapshotId)).Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RestoredVersion_ReachesFieldWorksAsOrdinaryEdits(bool editedInFieldWorks, bool pictureFileIsGone)
    {
        var picturePath = Path.Join(Path.GetFullPath(FwData.Project.ProjectFolder), "LinkedFiles", "Pictures", "old.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(picturePath)!);
        await File.WriteAllTextAsync(picturePath, "picture");
        var mediaUri = _fixture.Services.GetRequiredService<IMediaAdapter>().MediaUriFromPath(picturePath, FwData.Cache);
        // e with an accent as one character: FieldWorks stores it as two
        const string old = "caf\u00e9";
        var (id, senseId) = (Guid.NewGuid(), Guid.NewGuid());
        var noun = await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        var verb = await FwData.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "verb" } });
        var domain = await FwData.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "9.9.9", Abbreviation = { ["en"] = "9.9.9" }, Name = { ["en"] = "domain" } });
        var publication = await FwData.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { ["en"] = "school" } });
        await FwData.CreateEntry(new Entry
        {
            Id = id,
            LexemeForm = { ["en"] = old },
            CitationForm = { ["en"] = old },
            LiteralMeaning = Rich(old),
            Note = Rich(old),
            PublishIn = [publication],
            Senses =
            [
                new Sense
                {
                    Id = senseId,
                    Gloss = { ["en"] = old },
                    Definition = Rich(old),
                    PartOfSpeechId = noun.Id,
                    SemanticDomains = [domain],
                    Pictures = [new Picture { Id = Guid.NewGuid(), MediaUri = mediaUri, Caption = Rich(old) }],
                    ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich(old), Reference = new RichString(old, "en"), Translations = [new Translation { Id = Guid.NewGuid(), Text = Rich(old) }] }],
                }
            ],
        });
        await _fixture.SyncService.Import(Crdt, FwData);
        (await Sync()).Should().Be((0, 0));
        var before = (await Crdt.GetEntry(id))!;

        await Edit(editedInFieldWorks ? FwData : Crdt, id, e =>
        {
            e.LexemeForm["en"] = "new";
            e.CitationForm = new();
            e.LiteralMeaning = Rich("new");
            e.Note = new();
            e.PublishIn = [];
            var s = e.Senses[0];
            s.Gloss["en"] = "new";
            s.Definition = new();
            (s.PartOfSpeechId, s.PartOfSpeech) = (verb.Id, verb);
            s.SemanticDomains = [];
            s.Pictures.Clear();
            s.ExampleSentences[0].Sentence = Rich("new");
            s.ExampleSentences[0].Reference = null;
            s.ExampleSentences[0].Translations[0].Text = Rich("new");
        });
        await Sync();
        var added = await Crdt.CreateSense(id, new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "added since" } });
        (await Sync()).FwDataChanges.Should().BePositive();

        if (pictureFileIsGone) File.Delete(picturePath);
        await RestoreAll(before);
        var changes = await Sync();

        changes.CrdtChanges.Should().Be(0);
        changes.FwDataChanges.Should().BePositive();
        if (pictureFileIsGone)
        {
            // FieldWorks says that the file is missing, as for any picture without one. The picture itself is back.
            (await Sync()).Should().Be((1, 0));
            before.Senses[0].Pictures[0].MediaUri = MediaUri.NotFound;
        }
        (await Sync()).Should().Be((0, 0));
        before.Senses.Add(added);
        (await Crdt.GetEntry(id)).Should().BeEquivalentTo(before, SyncTests.SyncExclusions);
        (await FwData.GetEntry(id)).Should().BeEquivalentTo(before, SyncTests.SyncExclusions);
    }

    /// <summary>FieldWorks doesn't take a morph type from FW Lite, so a restored one would change back at the next sync.</summary>
    [Fact]
    public async Task MorphTypeChangedInFieldWorks_StaysWhenAnOlderVersionIsRestored()
    {
        var id = Guid.NewGuid();
        await FwData.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = "old" }, MorphType = MorphTypeKind.Root });
        await _fixture.SyncService.Import(Crdt, FwData);
        await Sync();
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("morph type", "undo", FwData.Cache.ActionHandlerAccessor, () =>
        {
            var form = FwData.Cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(id).LexemeFormOA;
            form.MorphTypeRA = FwData.Cache.ServiceLocator.GetInstance<IMoMorphTypeRepository>().GetObject(MoMorphTypeTags.kguidMorphBoundRoot);
            form.Form.set_String(FwData.Cache.DefaultVernWs, "new");
        });
        (await Sync()).CrdtChanges.Should().BePositive();
        (await Crdt.GetEntry(id))!.MorphType.Should().Be(MorphTypeKind.BoundRoot);

        var first = (await _fixture.Services.GetRequiredService<HistoryService>().GetHistory(id).ToArrayAsync())[0].CommitId;
        var service = _fixture.Services.GetRequiredService<VersionRestoreService>();
        var restore = (await service.GetVersionRestores(first, id)).Restore!;
        (await service.RestoreVersion(first, id, undo: false, restore.CurrentSnapshotId)).Should().BeTrue();
        await Sync();

        (await Sync()).Should().Be((0, 0));
        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var entry = (await api.GetEntry(id))!;
            (entry.LexemeForm["en"], entry.MorphType).Should().Be(("old", MorphTypeKind.BoundRoot));
        }
    }

    [Fact]
    public async Task UndoneChange_ReachesFieldWorks_AndNewerEditsThereStay()
    {
        var id = Guid.NewGuid();
        await FwData.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = "word" }, Note = Rich("old") });
        await _fixture.SyncService.Import(Crdt, FwData);
        await Sync();
        await Edit(Crdt, id, e => e.Note = Rich("typed over"));
        var change = (await _fixture.Services.GetRequiredService<HistoryService>().GetHistory(id).ToArrayAsync())[^1].CommitId;
        await Sync();
        await Edit(FwData, id, e => e.CitationForm["en"] = "newer");
        await Sync();

        var service = _fixture.Services.GetRequiredService<VersionRestoreService>();
        var undo = (await service.GetVersionRestores(change, id)).Undo!;
        (await service.RestoreVersion(change, id, undo: true, undo.CurrentSnapshotId)).Should().BeTrue();

        (await Sync()).Should().Be((0, 1));
        (await Sync()).Should().Be((0, 0));
        foreach (var api in new IMiniLcmApi[] { Crdt, FwData })
        {
            var entry = (await api.GetEntry(id))!;
            (entry.Note["en"].GetPlainText(), entry.CitationForm["en"]).Should().Be(("old", "newer"));
        }
    }
}
