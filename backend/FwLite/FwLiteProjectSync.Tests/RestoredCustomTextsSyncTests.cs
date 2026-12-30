using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// "Restore this version" takes the custom texts out that the version didn't have, also in FieldWorks and also those that came with a merge.
/// Only what the person saw going: a text they didn't know yet stays, and undoing the restore brings the others back.
/// </summary>
[Trait("Category", "Integration")]
public class RestoredCustomTextsSyncTests : IAsyncLifetime
{
    private readonly SwapSyncFixture _project = new();
    private SwapSyncFixture.Device _ann = null!, _ben = null!;

    /// <param name="Known">whether Ann had the text, and the merge, when she restored</param>
    private sealed record Case(bool OfASense, string Writer, string Merger, bool Known)
    {
        /// <summary>The word that gets the text, and the one it is merged into</summary>
        public Entry Source { get; } = NewEntry();
        public Entry Target { get; } = NewEntry();
        public Guid Id => OfASense ? Target.Senses[0].Id : Target.Id;
        public string Text { get; } = $"text of {(OfASense ? "a sense" : "a word")} from {Writer}, {(Known ? "known" : "not known")}, merged by {Merger}";

        private static Entry NewEntry() => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" }, Senses = [new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "old" } }] };
    }

    public async Task InitializeAsync()
    {
        await _project.InitializeAsync();
        _project.FieldWorks.ReadCustomFieldValues = true;
        foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId })
        {
            var field = new FieldDescription(_project.FieldWorks.Cache) { Class = classId, Name = "Text", Userlabel = "Text", HelpString = "", Type = CellarPropertyType.String, WsSelector = -1 };
            _project.InFieldWorks(field.UpdateCustomField);
        }
    }

    public Task DisposeAsync() => _project.DisposeAsync();

    [Fact]
    public async Task OnlyTheTextsThatWereShownGo_AndTheyComeBackWithAnUndo()
    {
        Case[] cases = [.. from ofASense in new[] { false, true }
            from writer in new[] { "FieldWorks", "Ben" }
            from merger in new[] { "nobody", "FieldWorks", "Ben" }
            from known in new[] { true, false }
            select new Case(ofASense, writer, merger, known)];
        foreach (var c in cases)
        {
            await _project.FieldWorks.CreateEntry(c.Target);
            await _project.FieldWorks.CreateEntry(c.Source);
        }
        await _project.FirstSync();
        (_ann, _ben) = (await _project.AddDevice(), await _project.AddDevice());
        foreach (var c in cases)
        {
            await _ben.Edit(c.Target.Id, e =>
            {
                e.LiteralMeaning = new() { ["en"] = new RichString("new", "en") };
                e.Senses[0].Gloss["en"] = "new";
            });
        }
        await SyncAll();

        foreach (var known in new[] { true, false })
        {
            var some = cases.Where(c => c.Known == known).ToArray();
            foreach (var c in some) await Write(c);
            // The other side has to know the text before it merges
            await _ben.Sync();
            (await _project.SyncWithFieldWorks()).Should().NotBe(new SyncResult(0, 0));
            await _ben.Sync();
            foreach (var c in some) await Merge(c);
            if (known) await SyncAll();
        }

        List<string> failures = [];
        Dictionary<Case, Guid> restores = [];
        foreach (var c in cases)
        {
            var restore = await Restore(c, (await History(c))[0], undo: false);
            Text(restore.Current).Should().Be(c.Known ? c.Text : null, c.Text);
            Text(restore.Restored).Should().BeNull(c.Text);
            restores[c] = (await History(c))[^1];
        }
        await SyncAll();
        await Check(c => c.Known ? null : c.Text, "after the restore");

        foreach (var c in cases) await Restore(c, restores[c], undo: true);
        await SyncAll();
        await Check(c => c.Text, "after the undo");
        failures.Should().BeEmpty();

        async Task Check(Func<Case, string?> expected, string when)
        {
            foreach (var (who, api) in new (string, IMiniLcmApi)[] { ("FieldWorks", _project.FieldWorks), ("Lexbox", _project.Server), ("Ann", _ann.Api), ("Ben", _ben.Api) })
            {
                foreach (var c in cases)
                {
                    var entry = await api.GetEntry(c.Target.Id);
                    var text = Text(c.OfASense ? entry!.Senses.Single(s => s.Id == c.Id) : entry!);
                    if (text != expected(c)) failures.Add($"{when}, {who} has '{text}' for: {c.Text}");
                }
            }
        }
    }

    private async Task Write(Case c)
    {
        var entry = c.Merger == "nobody" ? c.Target : c.Source;
        var field = CustomFieldDefinition.MakeId(c.OfASense ? CustomFieldClass.Sense : CustomFieldClass.Entry, "String", "Text");
        CustomFieldText[] texts = [new(field, "en", new RichString(c.Text, "en"))];
        IMiniLcmApi api = c.Writer == "FieldWorks" ? _project.FieldWorks : _ben.Api;
        if (c.OfASense) await api.SetCustomFieldTexts<Sense>(entry.Id, entry.Senses[0].Id, texts);
        else await api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, texts);
    }

    private async Task Merge(Case c)
    {
        if (c.Merger == "FieldWorks")
        {
            _project.InFieldWorks(() =>
            {
                _project.LexEntry(c.Target.Id).MergeObject(_project.LexEntry(c.Source.Id), true);
                var senses = _project.FieldWorks.SenseRepository;
                senses.GetObject(c.Target.Senses[0].Id).MergeObject(senses.GetObject(c.Source.Senses[0].Id), true);
            });
        }
        else if (c.Merger == "Ben")
        {
            var target = await _ben.Open(c.Target.Id);
            await _ben.Api.MergeEntries(await _ben.Open(c.Source.Id), target, target.Copy(), new Dictionary<Guid, Guid> { [c.Source.Senses[0].Id] = c.Target.Senses[0].Id });
        }
    }

    private async Task<Guid[]> History(Case c) => [.. (await _ann.Get<HistoryService>().GetHistory(c.Id)).Select(h => h.CommitId)];

    private async Task<VersionRestore> Restore(Case c, Guid commitId, bool undo)
    {
        var service = _ann.Get<VersionRestoreService>();
        var restores = await service.GetVersionRestores(commitId, c.Id);
        var restore = (undo ? restores.Undo : restores.Restore)!;
        (await service.RestoreVersion(commitId, c.Id, undo, restore.CurrentSnapshotId)).Should().BeTrue();
        return restore;
    }

    private async Task SyncAll()
    {
        await _ben.Sync();
        await _ann.Sync();
        await _project.SyncWithFieldWorks();
        (await _project.SyncWithFieldWorks()).Should().Be(new SyncResult(0, 0));
        await _ben.Sync();
        await _ann.Sync();
    }

    private static string? Text(IObjectWithId obj) => ((IHasCustomFields)obj).CustomFields?.Texts.Values.SingleOrDefault()?.Values.SingleOrDefault()?.GetPlainText();
}
