using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;
using Xunit.Abstractions;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Custom texts of words that are merged by one device or in FieldWorks, while another device or FieldWorks adds to them without knowing. Every combination
/// has words of its own, and all of them go through the same few syncs.
/// </summary>
[Trait("Category", "Integration")]
[Trait("Category", "Slow")]
public class CustomTextsOfConcurrentMergesTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly SwapSyncFixture _project = new();
    private SwapSyncFixture.Device _ann = null!, _ben = null!;

    private sealed record Case(CellarPropertyType Type, bool OfASense, bool IsNew, string Merger, string Editor, bool OfTarget, bool Before, string Undo, bool HadTexts)
    {
        public Guid A { get; } = Guid.NewGuid();
        public Guid B { get; } = Guid.NewGuid();
        public Guid A1 { get; } = Guid.NewGuid();
        public Guid B1 { get; } = Guid.NewGuid();
    }

    public async Task InitializeAsync()
    {
        await _project.InitializeAsync();
        _project.FieldWorks.ReadCustomFieldValues = true;
        foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId })
        foreach (var type in new[] { CellarPropertyType.String, CellarPropertyType.MultiUnicode })
        {
            var field = new FieldDescription(_project.FieldWorks.Cache) { Class = classId, Name = type.ToString(), Userlabel = type.ToString(), HelpString = "", Type = type, WsSelector = -1 };
            _project.InFieldWorks(field.UpdateCustomField);
        }
    }

    public Task DisposeAsync() => _project.DisposeAsync();

    private static Guid Field(Case c) => CustomFieldDefinition.MakeId(c.OfASense ? CustomFieldClass.Sense : CustomFieldClass.Entry, c.Type.ToString(), c.Type.ToString());

    private static async Task<string?> Read(IMiniLcmApi api, Case c, bool ofTarget)
    {
        var entry = await api.GetEntry(ofTarget ? c.B : c.A);
        var values = c.OfASense ? entry?.Senses.SingleOrDefault(s => s.Id == (ofTarget ? c.B1 : c.A1))?.CustomFields : entry?.CustomFields;
        return values?.Texts.GetValueOrDefault(Field(c))?.Values.SingleOrDefault()?.GetPlainText();
    }

    /// <summary>After what is there, as people do</summary>
    private static async Task Add(IMiniLcmApi api, Case c, bool ofTarget, string piece)
    {
        var before = await Read(api, c, ofTarget);
        CustomFieldText[] texts = [new(Field(c), "en", new RichString(before is null ? piece : $"{before}; {piece}", "en"))];
        var entryId = ofTarget ? c.B : c.A;
        if (c.OfASense) await api.SetCustomFieldTexts<Sense>(entryId, ofTarget ? c.B1 : c.A1, texts);
        else await api.SetCustomFieldTexts<Entry>(entryId, entryId, texts);
    }

    private async Task Merge(Case c)
    {
        if (c.Merger == "FieldWorks")
        {
            _project.InFieldWorks(() =>
            {
                _project.LexEntry(c.B).MergeObject(_project.LexEntry(c.A), true);
                var senses = _project.FieldWorks.SenseRepository;
                senses.GetObject(c.B1).MergeObject(senses.GetObject(c.A1), true);
            });
            return;
        }
        var target = await _ann.Open(c.B);
        await _ann.Api.MergeEntries(await _ann.Open(c.A), target, target.Copy(), new Dictionary<Guid, Guid> { [c.A1] = c.B1 });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NothingIsLost_AndTheNextSyncHasNothingToDo(bool repeatsMerges)
    {
        _project.RepeatsMerges = repeatsMerges;
        Case[] cases = [.. from ofASense in new[] { false, true }
            let type = ofASense ? CellarPropertyType.MultiUnicode : CellarPropertyType.String
            from isNew in new[] { false, true }
            from merger in new[] { "Lite", "FieldWorks" }
            from editor in new[] { "none", "Lite", "FieldWorks", "both" }
            from ofTarget in new[] { false, true }
            from before in new[] { false, true }
            from undo in new[] { "", "before", "after" }
            from hadTexts in new[] { false, true }
            where !(isNew && (merger == "FieldWorks" || editor is "FieldWorks" or "both"))
            where !(merger == "FieldWorks" && (undo == "before" || (editor is "FieldWorks" or "both" && !before && !ofTarget)))
            // Lite doesn't know of a merge that isn't repeated
            where repeatsMerges || !(merger == "FieldWorks" && undo == "after")
            where editor != "none" || (!ofTarget && before)
            select new Case(type, ofASense, isNew, merger, editor, ofTarget, before, undo, hadTexts)];
        async Task Create(IMiniLcmApi api, IEnumerable<Case> of)
        {
            foreach (var c in of)
            {
                foreach (var (id, senseId, name) in new[] { (c.A, c.A1, "a"), (c.B, c.B1, "b") })
                    await api.CreateEntry(new Entry { Id = id, LexemeForm = { ["en"] = name + id }, Senses = [new Sense { Id = senseId, Gloss = { ["en"] = name + senseId }, ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("e" + senseId, "en") } }] }] });
                if (!c.HadTexts) continue;
                await Add(api, c, false, "a.");
                await Add(api, c, true, "b.");
            }
        }
        await Create(_project.FieldWorks, cases.Where(c => !c.IsNew));
        await _project.FirstSync();
        _ann = await _project.AddDevice();
        _ben = await _project.AddDevice();
        await Create(_ann.Api, cases.Where(c => c.IsNew));
        await _ann.Sync();
        await _ben.Sync();

        async Task Edit(bool before)
        {
            foreach (var c in cases.Where(c => c.Before == before))
            {
                if (c.Editor is "Lite" or "both") await Add(_ben.Api, c, c.OfTarget, "x.");
                if (c.Editor is "FieldWorks" or "both") await Add(_project.FieldWorks, c, c.OfTarget, "y.");
            }
        }
        await Edit(true);
        foreach (var c in cases) await Merge(c);
        await Edit(false);
        await Everyone();
        foreach (var c in cases.Where(c => c.Undo == "before")) await _ann.Api.UndoMergeEntries(c.A);
        await Everyone();
        await _project.SyncWithFieldWorks();
        await Everyone();
        foreach (var c in cases.Where(c => c.Undo == "after")) await _ann.Api.UndoMergeEntries(c.A);
        await Everyone();
        await _project.SyncWithFieldWorks();
        (await _project.SyncWithFieldWorks()).Should().Be(new SyncResult(0, 0));
        await Everyone();

        List<string> problems = [];
        foreach (var c in cases)
        {
            var (a, b) = (await Read(_project.FieldWorks, c, false), await Read(_project.FieldWorks, c, true));
            foreach (var api in new IMiniLcmApi[] { _project.Server, _ann.Api, _ben.Api })
                if ((await Read(api, c, false), await Read(api, c, true)) != (a, b)) problems.Add($"differs {c}");
            HashSet<string> expected = [];
            if (c.HadTexts) expected.UnionWith(["a.", "b."]);
            if (c.Editor is "Lite" or "both") expected.Add("x.");
            if (c.Editor is "FieldWorks" or "both") expected.Add("y.");
            // Both changed the same text, and FieldWorks wins
            if (c.Editor == "both") expected.Remove("x.");
            // Two devices that knew nothing of each other: the later text wins, as for every other text, and the other one stays in the history.
            // Only when the merge wrote no text there, the sync brings the one along that it didn't know. Not to a word that is newer than the last sync
            if (c is { Merger: "Lite", Editor: "Lite" or "both" } && (c.HadTexts || c.IsNew)) expected.ExceptWith(c.OfTarget && !c.Before ? ["a."] : ["x."]);
            // After an undo the other word keeps a text that was changed since the merge
            var lost = expected.Where(p => !$"{a} {b}".Contains(p)).ToArray();
            var doubled = new[] { a, b }.OfType<string>().SelectMany(text => new[] { "a.", "b.", "x.", "y." }.Where(p => text.Split(p).Length > 2))
                // Both added to the same text of the merged word, so both are kept as they are
                .Except(c is { Merger: "FieldWorks", Editor: "both", OfTarget: false } ? ["a."] : []).ToArray();
            if (lost.Length + doubled.Length > 0) problems.Add($"lost [{string.Join(' ', lost)}], doubled [{string.Join(' ', doubled)}] in A: {a}, B: {b} of {c}");
        }
        problems.ForEach(output.WriteLine);
        problems.Should().BeEmpty();

        async Task Everyone()
        {
            foreach (var device in new[] { _ann, _ben, _ann }) await device.Sync();
        }
    }
}
