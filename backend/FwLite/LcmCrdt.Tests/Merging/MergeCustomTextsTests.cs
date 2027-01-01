using LcmCrdt.Changes;
using LcmCrdt.Changes.Merging;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Merging;

/// <summary>A project without FieldWorks has the custom texts only here, so a merge must not leave them on what it deletes</summary>
public class MergeCustomTextsTests(MergeDevices devices) : IClassFixture<MergeDevices>, IAsyncLifetime
{
    private const string Audio = "en-Zxxx-x-audio";
    private static readonly string[] Types = [CustomFieldType.SingleText, CustomFieldType.PlainMultiText, CustomFieldType.RichMultiText];

    private Entry _source = null!;
    private Entry _target = null!;

    private static IMiniLcmApi Api(MergeDevices.Device device) => device.Fixture.Api;
    private IMiniLcmApi Ann => Api(devices.Ann);
    private IMiniLcmApi Ben => Api(devices.Ben);

    private static Guid Field(bool ofASense, string type) => CustomFieldDefinition.MakeId(ofASense ? CustomFieldClass.Sense : CustomFieldClass.Entry, type, type);

    public async Task InitializeAsync()
    {
        var known = await Ann.GetCustomFieldDefinitions().Select(f => f.Id).ToHashSetAsync();
        foreach (var @class in new[] { CustomFieldClass.Entry, CustomFieldClass.Sense })
        foreach (var type in Types)
        {
            var id = CustomFieldDefinition.MakeId(@class, type, type);
            if (known.Contains(id)) continue;
            await devices.Ann.Commit(devices.Now(), new CreateCustomFieldDefinitionChange(id, @class, type, type, type, null, -1, null, null, true));
        }

        _source = await Ann.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "source" } }, Senses = [Sense("s1"), Sense("s2")] });
        _target = await Ann.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "target" } }, Senses = [Sense("t1"), Sense("t2")] });
        await devices.SyncAll();

        static Sense Sense(string gloss) => new() { Id = Guid.NewGuid(), Gloss = { { "en", gloss } } };
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static RichString Text(string text, string ws = "en") => new(text, ws);

    private async Task Set(IMiniLcmApi api, IObjectWithId obj, string type, string? text, string ws = "en")
    {
        if (obj is Sense sense) await api.SetCustomFieldTexts<Sense>(sense.EntryId, sense.Id, [new(Field(true, type), ws, text is null ? null : Text(text, ws))]);
        else await api.SetCustomFieldTexts<Entry>(obj.Id, obj.Id, [new(Field(false, type), ws, text is null ? null : Text(text, ws))]);
    }

    /// <summary>As an app does it that shows both words, but not their custom fields</summary>
    private async Task<Entry> Merge(IMiniLcmApi api, Entry source, Entry target, Action<Entry>? choose, params (Sense Sense, Sense Into)[] combine)
    {
        var (from, into) = ((await api.GetEntry(source.Id))!, (await api.GetEntry(target.Id))!);
        var result = into.Copy();
        choose?.Invoke(result);
        return await api.MergeEntries(from, into, result, combine.ToDictionary(c => c.Sense.Id, c => c.Into.Id));
    }

    private Task<Entry> Merge(Action<Entry>? choose = null, params (Sense Sense, Sense Into)[] combine) => Merge(Ann, _source, _target, choose, combine);

    private static string Show(IHasCustomFields obj, string type)
    {
        var texts = obj.CustomFields!.Texts.GetValueOrDefault(Field(obj is Sense, type)) ?? [];
        return string.Join(" | ", texts.OrderBy(t => t.Key.Code, StringComparer.Ordinal).Select(t => $"{t.Key.Code}: {t.Value.GetPlainText()}"));
    }

    /// <summary>The same on all devices and after a full replay</summary>
    private async Task<string> Everywhere(Guid entryId)
    {
        await devices.SyncAll();
        return await devices.ShouldAgree(async device => await Api(device).GetEntry(entryId) is { } entry
            ? string.Join("\n", new IHasCustomFields[] { entry }.Concat(entry.Senses).Select(o => string.Join(" / ", Types.Select(t => Show(o, t)))))
            : "gone");
    }

    [Fact]
    public async Task TheTextsOfBoth_AreJoined()
    {
        var kinds = new[] { (From: (IObjectWithId)_source, Into: (IObjectWithId)_target), (_source.Senses[0], _target.Senses[0]) };
        foreach (var type in Types)
        foreach (var (from, into) in kinds)
        {
            await Set(Ann, from, type, "one");
            await Set(Ann, into, type, "two");
        }

        var merged = await Merge(null, (_source.Senses[0], _target.Senses[0]));

        foreach (var type in Types) (Show(merged, type), Show(merged.Senses[0], type)).Should().Be(("en: two; one", "en: two; one"), type);
        await Everywhere(_target.Id);
    }

    /// <summary>Two words with the same text are merged into one, and then the first merge is undone. The text is from the other one too</summary>
    [Theory]
    [InlineData(CustomFieldType.SingleText)]
    [InlineData(CustomFieldType.PlainMultiText)]
    [InlineData(CustomFieldType.RichMultiText)]
    public async Task ATextOfBothMergedWords_StaysWhenOneMergeIsUndone(string type)
    {
        var other = await Ann.CreateEntry(new Entry { LexemeForm = { ["en"] = "other" } });
        await Set(Ann, _source, type, "same");
        await Set(Ann, other, type, "same");
        foreach (var source in new[] { _source, other }) await Merge(Ann, (await Ann.GetEntry(source.Id))!, (await Ann.GetEntry(_target.Id))!, null);

        await devices.Ann.Fixture.Api.UndoMergeEntries(_source.Id);

        Show((await Ann.GetEntry(_target.Id))!, type).Should().Contain("same");
        Show((await Ann.GetEntry(_source.Id))!, type).Should().Contain("same");
    }

    [Fact]
    public async Task ManyMeaningsInOne_InTheirOrder()
    {
        foreach (var sense in _source.Senses.Concat(_target.Senses)) await Set(Ann, sense, CustomFieldType.RichMultiText, sense.Gloss["en"]);

        var merged = await Merge(null, (_source.Senses[1], _target.Senses[1]), (_source.Senses[0], _target.Senses[1]), (_target.Senses[0], _target.Senses[1]));

        Show(merged.Senses.Single(), CustomFieldType.RichMultiText).Should().Be("en: t2; t1; s1; s2");
    }

    [Theory]
    [InlineData(CustomFieldType.SingleText, "en: two; un")]
    [InlineData(CustomFieldType.PlainMultiText, "en: two | fr: un")]
    [InlineData(CustomFieldType.RichMultiText, "en: two | fr: un")]
    public async Task ATextInAnotherLanguage(string type, string expected)
    {
        await Set(Ann, _source, type, "un", "fr");
        await Set(Ann, _target, type, "two");

        var merged = await Merge();

        Show(merged, type).Should().Be(expected);
        merged.CustomFields!.Texts[Field(false, type)].SelectMany(t => t.Value.Spans).Select(s => s.Ws.Code).Distinct().Should().BeEquivalentTo("en", "fr");
    }

    /// <summary>The text is the name of a file. With room for only one, a text goes before a recording: the file is still there without it</summary>
    [Theory]
    [InlineData(CustomFieldType.SingleText, Audio, Audio, Audio + ": two")]
    [InlineData(CustomFieldType.SingleText, Audio, "en", "en: two")]
    [InlineData(CustomFieldType.SingleText, "en", Audio, "en: one")]
    [InlineData(CustomFieldType.RichMultiText, Audio, Audio, Audio + ": two")]
    public async Task ARecording_IsNeverJoined(string type, string sourceWs, string targetWs, string expected)
    {
        await Set(Ann, _source, type, "one", sourceWs);
        await Set(Ann, _target, type, "two", targetWs);

        Show(await Merge(), type).Should().Be(expected);
    }

    [Fact]
    public async Task WhatTheUserChose_Wins()
    {
        foreach (var type in Types) await Set(Ann, _source, type, "one");
        foreach (var type in Types) await Set(Ann, _target, type, "two");

        var merged = await Merge(result =>
        {
            result.CustomFields!.Texts[Field(false, CustomFieldType.SingleText)] = new() { ["fr"] = Text("trois", "fr") };
            result.CustomFields!.Texts[Field(false, CustomFieldType.PlainMultiText)]["en"] = Text("one, two");
            result.CustomFields!.Texts.Remove(Field(false, CustomFieldType.RichMultiText));
        });

        Types.Select(type => Show(merged, type)).Should().Equal("fr: trois", "en: one, two", "");
        await Ann.UndoMergeEntries(_source.Id);
        Types.Select(type => Show(Ann.GetEntry(_target.Id).Result!, type)).Should().Equal("en: two", "en: two", "en: two");
    }

    /// <summary>A screen that shows the texts of both sends the result as it is to be, also where that is what the remaining one had</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhereTheUserSawTheTexts_NothingIsAdded(bool sourceIsUnknown)
    {
        foreach (var type in Types)
        {
            await Set(Ann, _source, type, "one");
            await Set(Ann, _target, type, "two");
            await Set(Ann, _source.Senses[0], type, "one");
            await Set(Ann, _target.Senses[0], type, "two");
        }
        var (from, into) = ((await Ann.GetEntry(_source.Id))!, (await Ann.GetEntry(_target.Id))!);
        // Then the user didn't see it
        if (sourceIsUnknown) from.CustomFields = from.Senses[0].CustomFields = null;
        var result = into.Copy();
        foreach (IHasCustomFields obj in new IHasCustomFields[] { result, result.Senses[0] })
            obj.CustomFields!.Texts[Field(obj is Sense, CustomFieldType.RichMultiText)]["en"] = Text("two, one");

        var merged = await Ann.MergeEntries(from, into, result, new Dictionary<Guid, Guid> { [_source.Senses[0].Id] = _target.Senses[0].Id }, customTextsChosen: true);

        var other = sourceIsUnknown ? "en: two; one" : "en: two";
        foreach (var obj in new IHasCustomFields[] { merged, merged.Senses[0] })
            Types.Select(type => Show(obj, type)).Should().Equal(other, other, "en: two, one");
        await Ann.UndoMergeEntries(_source.Id);
        var entries = new[] { (await Ann.GetEntry(_source.Id))!, (await Ann.GetEntry(_target.Id))! };
        entries.SelectMany(e => new[] { Show(e, CustomFieldType.SingleText), Show(e.Senses[0], CustomFieldType.RichMultiText) })
            .Should().Equal("en: one", "en: one", "en: two", "en: two");
    }

    /// <summary>What the user saw isn't a choice</summary>
    [Fact]
    public async Task ATextThatSomebodyChanged_SinceTheUserSawIt_Stays()
    {
        foreach (var type in Types) await Set(Ann, _source, type, "one");
        foreach (var type in Types) await Set(Ann, _target, type, "two");
        var (from, into) = ((await Ann.GetEntry(_source.Id))!, (await Ann.GetEntry(_target.Id))!);
        foreach (var type in Types) await Set(Ann, _target, type, "newer");

        var merged = await Ann.MergeEntries(from, into, into.Copy());

        Types.Select(type => Show(merged, type)).Should().AllBe("en: newer; one");
    }

    [Fact]
    public async Task WhatTheUserChoseForAMeaning_Wins()
    {
        foreach (var sense in _source.Senses.Concat(_target.Senses)) await Set(Ann, sense, CustomFieldType.SingleText, sense.Gloss["en"]);
        var field = Field(true, CustomFieldType.SingleText);

        var merged = await Merge(result =>
        {
            result.Senses[0].CustomFields!.Texts[field]["en"] = Text("chosen");
            var ofSource = Ann.GetSense(_source.Id, _source.Senses[1].Id).Result!;
            ofSource.CustomFields!.Texts.Remove(field);
            result.Senses.Add(ofSource);
        }, (_source.Senses[0], _target.Senses[0]));

        merged.Senses.Select(s => Show(s, CustomFieldType.SingleText)).Should().Equal("en: chosen", "en: t2", "");
    }

    /// <summary>There is room for only one, so putting the old one back would delete the new one</summary>
    [Fact]
    public async Task Undo_KeepsALaterEdit_InAThirdLanguage()
    {
        await Set(Ann, _target, CustomFieldType.SingleText, "two");
        await Merge(result => result.CustomFields!.Texts[Field(false, CustomFieldType.SingleText)] = new() { ["fr"] = Text("trois", "fr") });
        await Set(Ann, _target, CustomFieldType.SingleText, "vier", "de");

        await Ann.UndoMergeEntries(_source.Id);

        Show((await Ann.GetEntry(_target.Id))!, CustomFieldType.SingleText).Should().Be("de: vier");
    }

    [Fact]
    public async Task Undo_LeavesATextEmpty_ThatSomebodyClearedSince()
    {
        foreach (var type in Types)
        {
            await Set(Ann, _source, type, "one");
            await Set(Ann, _target, type, "two");
        }
        await Merge();
        foreach (var type in Types) await Set(Ann, _target, type, null);

        await Ann.UndoMergeEntries(_source.Id);

        var target = (await Ann.GetEntry(_target.Id))!;
        Types.Select(type => Show(target, type)).Should().Equal("", "", "");
    }

    /// <summary>A long text is stored again only where it becomes another one</summary>
    [Fact]
    public async Task OnlyWhatBecomesDifferent_IsWritten()
    {
        var text = new string('x', 100_000);
        await Set(Ann, _target, CustomFieldType.SingleText, text);
        await Set(Ann, _target, CustomFieldType.PlainMultiText, text);
        await Set(Ann, _source, CustomFieldType.PlainMultiText, text);
        await Set(Ann, _target, CustomFieldType.RichMultiText, text);
        await Set(Ann, _source, CustomFieldType.RichMultiText, "one", "fr");
        await Set(Ann, _source.Senses[0], CustomFieldType.RichMultiText, text);
        await Set(Ann, _target.Senses[0], CustomFieldType.RichMultiText, "short; " + text);

        await Merge(null, (_source.Senses[0], _target.Senses[0]));

        var written = Written();
        written.Should().ContainSingle();
        written[0].Text!.GetPlainText().Should().Be("one");

        await Ann.UndoMergeEntries(_source.Id);
        Written().Should().ContainSingle().Which.Text.Should().BeNull();

        CustomFieldText[] Written()
        {
            var changes = devices.Ann.Fixture.DbContext.Set<ChangeEntity<IChange>>().AsNoTracking().ToArray();
            var last = devices.Ann.Fixture.DbContext.Set<Commit>().AsNoTracking().DefaultOrder().Last().Id;
            var edits = changes.Where(c => c.CommitId == last).SelectMany(c => c.Change switch
            {
                MergeChange<Entry> merge => merge.Edits,
                UndoMergeChange<Entry> undo => undo.Edits,
                _ => null
            } ?? []);
            return [.. edits.SelectMany(c => c switch
            {
                SetCustomFieldTextChange<Entry> e => [new CustomFieldText(e.FieldId, e.Ws, e.Text)],
                SetCustomFieldTextChange<Sense> s => [new CustomFieldText(s.FieldId, s.Ws, s.Text)],
                _ => Array.Empty<CustomFieldText>()
            })];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Undo_PutsBackWhatBothHad(bool onAnotherDevice)
    {
        IObjectWithId[] all = [_source, _source.Senses[0], _target, _target.Senses[0], _target.Senses[1]];
        foreach (var (i, obj) in all.Index())
        foreach (var type in Types) await Set(Ann, obj, type, "text " + i);
        // Only the source has this
        await Set(Ann, _source, CustomFieldType.RichMultiText, "un", "fr");
        await Set(Ann, _target, CustomFieldType.SingleText, null);
        var before = (await Everywhere(_source.Id), await Everywhere(_target.Id));

        await Merge(null, (_source.Senses[0], _target.Senses[0]), (_target.Senses[1], _target.Senses[0]));
        (await Everywhere(_target.Id)).Should().NotBe(before.Item2);
        await (onAnotherDevice ? Ben : Ann).UndoMergeEntries(_source.Id);

        (await Everywhere(_source.Id), await Everywhere(_target.Id)).Should().Be(before);
    }

    /// <summary>One meaning was only moved, the other combined. Both went with the remaining word</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Undo_AfterTheRemainingWordWasDeleted_BringsTheTextsBack(bool onAnotherDevice)
    {
        IObjectWithId[] all = [_source, _source.Senses[0], _source.Senses[1], _target, _target.Senses[0]];
        foreach (var (i, obj) in all.Index())
        foreach (var type in Types) await Set(Ann, obj, type, "text " + i);
        var before = await Everywhere(_source.Id);
        await Merge(null, (_source.Senses[0], _target.Senses[0]));
        await Ann.DeleteEntry(_target.Id);
        await devices.SyncAll();

        await (onAnotherDevice ? Ben : Ann).UndoMergeEntries(_source.Id);

        (await Everywhere(_source.Id), await Everywhere(_target.Id)).Should().Be((before, "gone"));
    }

    /// <summary>The meaning of the deleted word can't come back, so what is left of it stays in the one it was combined with, as its gloss does</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(CustomFieldType.SingleText)]
    [InlineData(CustomFieldType.PlainMultiText)]
    [InlineData(CustomFieldType.RichMultiText)]
    public async Task Undo_KeepsTheTextsOfAMeaningThatCantComeBack(string? leftOut)
    {
        foreach (var type in Types)
        {
            await Set(Ann, _source.Senses[0], type, "one");
            await Set(Ann, _target.Senses[0], type, "two");
        }
        await Merge(result =>
        {
            var kept = Ann.GetSense(_source.Id, _source.Senses[0].Id).Result!;
            kept.Gloss["en"] = "s1; t1";
            if (leftOut is not null) kept.CustomFields!.Texts.Remove(Field(true, leftOut));
            result.Senses = [kept, result.Senses[1]];
        }, (_target.Senses[0], _source.Senses[0]));
        await Ann.DeleteEntry(_target.Id);

        await Ann.UndoMergeEntries(_source.Id);

        var sense = (await Ann.GetEntry(_source.Id))!.Senses[0];
        sense.Gloss["en"].Should().Be("s1; t1");
        // What the merge took out comes back, as in any undo
        foreach (var type in Types) Show(sense, type).Should().Be(type == leftOut ? "en: one" : "en: one; two", type);
        await Everywhere(_source.Id);
    }

    [Theory]
    [InlineData(CustomFieldType.SingleText, "fr", "fr: later")]
    [InlineData(CustomFieldType.SingleText, "en", "en: later")]
    [InlineData(CustomFieldType.RichMultiText, "fr", "en: two | fr: later")]
    [InlineData(CustomFieldType.RichMultiText, "en", "en: later")]
    public async Task Undo_KeepsALaterEdit(string type, string ws, string expected)
    {
        await Set(Ann, _source, type, "one");
        await Set(Ann, _target, type, "two");
        await Merge();
        await devices.SyncAll();
        await Set(Ben, _target, type, "later", ws);
        await devices.SyncAll();

        await Ann.UndoMergeEntries(_source.Id);

        Show((await Ann.GetEntry(_target.Id))!, type).Should().Be(expected);
        Show((await Ann.GetEntry(_source.Id))!, type).Should().Be("en: one");
        await Everywhere(_target.Id);
    }

    /// <summary>Nobody knew of the other. The first merge wins, and it has the texts</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoMerges_AllDevicesAgree(bool opposite)
    {
        foreach (var (entry, text) in new[] { (_source, "one"), (_target, "two") })
        {
            await Set(Ann, entry, CustomFieldType.RichMultiText, text);
            await Set(Ann, entry.Senses[0], CustomFieldType.RichMultiText, text);
        }
        await devices.SyncAll();

        await Merge(null, (_source.Senses[0], _target.Senses[0]));
        if (opposite) await Merge(Ben, _target, _source, null, (_target.Senses[0], _source.Senses[0]));
        else await Merge(Ben, _source, _target, null, (_source.Senses[0], _target.Senses[0]));

        var texts = new[] { await Everywhere(_target.Id), await Everywhere(_source.Id) };
        var left = texts.Should().ContainSingle(t => t != "gone").Subject;
        left.Split("\n")[..2].Should().OnlyContain(t => t.Contains("one") && t.Contains("two"));
        if (!opposite) left.Should().NotContain("one; one");
    }

    /// <summary>
    /// The field and its texts come from a sync that Ben hasn't got yet. His merge can't take texts along that he doesn't know, but every device
    /// has to make the same of it, they stay on the merged one for the next sync, and an undo brings them back.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeviceMergesThatDoesNotKnowTheField(bool mergedFirst)
    {
        var id = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, CustomFieldType.RichMultiText, $"unknown {mergedFirst}");
        if (mergedFirst) await Merge(Ben, _source, _target, null, (_source.Senses[0], _target.Senses[0]));
        await devices.Ann.Commit(devices.Now(), new CreateCustomFieldDefinitionChange(id, CustomFieldClass.Entry, CustomFieldType.RichMultiText, "unknown", "unknown", null, -1, null, null, true));
        await Ann.SetCustomFieldTexts<Entry>(_source.Id, _source.Id, [new(id, "en", Text("one"))]);
        await Ann.SetCustomFieldTexts<Entry>(_target.Id, _target.Id, [new(id, "en", Text("two"))]);
        if (!mergedFirst) await Merge(Ben, _source, _target, null, (_source.Senses[0], _target.Senses[0]));

        (await TextsOf(_target.Id)).Should().Be("two");
        (await Ann.GetEntry(_source.Id)).Should().BeNull();
        var merged = (Entry)(await devices.Server.Latest(_source.Id))!;
        merged.CustomFields!.Texts[id]["en"].GetPlainText().Should().Be("one");

        await Ann.UndoMergeEntries(_source.Id);

        (await TextsOf(_source.Id), await TextsOf(_target.Id)).Should().Be(("one", "two"));

        async Task<string> TextsOf(Guid entryId)
        {
            await devices.SyncAll();
            return await devices.ShouldAgree(async device => (await Api(device).GetEntry(entryId))!.CustomFields!.Texts[id].Single().Value.GetPlainText());
        }
    }

    [Fact]
    public async Task AChain_HasTheTextsOfAll()
    {
        var last = await Ann.CreateEntry(new() { Id = Guid.NewGuid(), LexemeForm = { { "en", "last" } } });
        foreach (var (entry, text) in new[] { (_source, "one"), (_target, "two"), (last, "three") }) await Set(Ann, entry, CustomFieldType.SingleText, text);

        await Merge();
        Show(await Merge(Ann, _target, last, null), CustomFieldType.SingleText).Should().Be("en: three; two; one");

        await Ann.UndoMergeEntries(_target.Id);
        Show((await Ann.GetEntry(last.Id))!, CustomFieldType.SingleText).Should().Be("en: three");
        Show((await Ann.GetEntry(_target.Id))!, CustomFieldType.SingleText).Should().Be("en: two; one");
    }

    /// <summary>Its texts went with it, on every device</summary>
    [Fact]
    public async Task AFieldThatWasDeleted_StopsNothing()
    {
        var id = CustomFieldDefinition.MakeId(CustomFieldClass.Entry, CustomFieldType.SingleText, "deleted");
        await devices.Ann.Commit(devices.Now(), new CreateCustomFieldDefinitionChange(id, CustomFieldClass.Entry, CustomFieldType.SingleText, "deleted", "deleted", null, -1, null, null, true));
        await Ann.SetCustomFieldTexts<Entry>(_source.Id, _source.Id, [new(id, "en", Text("one"))]);
        await Merge();
        (await Ann.GetEntry(_target.Id))!.CustomFields!.Texts.Should().ContainKey(id);
        await devices.Ann.Commit(devices.Now(), new DeleteChange<CustomFieldDefinition>(id));

        await Ann.UndoMergeEntries(_source.Id);

        (await Ann.GetEntry(_target.Id))!.CustomFields!.Texts.Should().BeEmpty();
        await Everywhere(_target.Id);
    }
}
