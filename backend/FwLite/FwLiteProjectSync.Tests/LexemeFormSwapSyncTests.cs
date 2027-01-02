using FwLiteProjectSync.Tests.Fixtures;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// "Swap Lexeme Form with Allomorph" in FieldWorks puts another form, with its own id, in the lexeme form's place.
/// In every test "sing" is the lexeme form and "sang" the allomorph at first.
/// </summary>
public class LexemeFormSwapSyncTests : IAsyncLifetime
{
    private readonly SwapSyncFixture _project = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private IMoForm _sing = null!;
    private IMoForm _sang = null!;
    private SwapSyncFixture.Device _device = null!;

    public async Task InitializeAsync()
    {
        await _project.InitializeAsync();
        _sing = await _project.CreateWord(_entryId, "sing");
        _sang = _project.AddAllomorph(_entryId, "sang");
        await _project.FirstSync();
        await _project.SyncWithFieldWorks();
        _device = await _project.AddDevice();
    }

    public Task DisposeAsync() => _project.DisposeAsync();

    /// <summary>Uploads, merges and downloads, and checks that another sync finds nothing to do</summary>
    private async Task Sync(params SwapSyncFixture.Device[] devices)
    {
        if (devices is []) devices = [_device];
        foreach (var device in devices) await device.Sync();
        await _project.SyncWithFieldWorks();
        foreach (var device in devices) await device.Sync();
        var lexemeForm = _project.LexEntry(_entryId).LexemeFormOA;
        foreach (var ws in (string[])["en", "fr"])
        {
            (await devices[0].Open(_entryId)).LexemeForm[ws].Should().Be(_project.Text(lexemeForm, ws), "Lite shows the lexeme form of FieldWorks");
        }

        var texts = Texts();
        (await _project.SyncWithFieldWorks()).Should().Be(new LexCore.Sync.SyncResult(0, 0));
        Texts().Should().Equal(texts);
    }

    private string[] Texts() => [.. _project.LexEntry(_entryId).AllAllomorphs.SelectMany(f => new[] { _project.Text(f), _project.Text(f, "fr") })];

    [Fact]
    public async Task WithoutASwap_AnOfflineEditReachesTheLexemeForm()
    {
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
    }

    [Fact]
    public async Task ASwap_SyncsWithoutChangingEitherForm()
    {
        _project.Swap(_entryId, _sang);
        await Sync();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");
    }

    public enum Typed { BeforeTheSync, BeforeTheSyncButArrivesLater, AfterTheSync }

    [Theory]
    [InlineData(Typed.BeforeTheSync, false)]
    [InlineData(Typed.BeforeTheSyncButArrivesLater, false)]
    [InlineData(Typed.AfterTheSync, false)]
    [InlineData(Typed.BeforeTheSync, true)]
    [InlineData(Typed.BeforeTheSyncButArrivesLater, true)]
    [InlineData(Typed.AfterTheSync, true)]
    public async Task ACorrectionOfTheOldLexemeForm_ReachesThatForm(Typed typed, bool theAllomorphIsNew)
    {
        if (theAllomorphIsNew) _sang = _project.AddAllomorph(_entryId, "sung");
        var other = _project.Text(_sang);
        if (typed != Typed.AfterTheSync) await _device.Type(_entryId, "sing-corrected");
        if (typed == Typed.BeforeTheSync) await _device.Sync();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        if (typed == Typed.AfterTheSync) await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(_sang).Should().Be(other, "nobody edited this form");
        _project.Text(_sing).Should().Be("sing-corrected");
    }

    [Fact]
    public async Task ACorrectionOfTheNewLexemeForm_ReachesThatForm()
    {
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.Type(_entryId, "sang-corrected");
        await Sync();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang-corrected");
    }

    [Fact]
    public async Task CorrectionsOfBothForms_ReachBoth()
    {
        var offline = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.Type(_entryId, "sang-corrected");
        await offline.Type(_entryId, "sing-corrected");
        await Sync(_device, offline);

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang-corrected");
    }

    /// <summary>The correction of the old form arrives first. Then the sync gives Lite the new lexeme form again, later than the other correction was typed.</summary>
    [Fact]
    public async Task ACorrectionOfTheNewLexemeForm_CountsWhenItArrivesAfterOneOfTheOldForm()
    {
        var offline = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.Type(_entryId, "sang-corrected");
        await offline.Type(_entryId, "sing-corrected");
        await Sync(offline);
        await Sync(_device);

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang-corrected");
    }

    [Fact]
    public async Task ACorrectionThatArrivesAfterTheFormWasSwappedBack_StillCounts()
    {
        var offline = await _project.AddDevice();
        await offline.Type(_entryId, "sing-corrected");
        _project.Swap(_entryId, _sang);
        await Sync();
        _project.Swap(_entryId, _sing);
        await Sync();
        await Sync(offline);

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
    }

    [Fact]
    public async Task SwappedTwiceBetweenTwoSyncs_ACorrectionReachesTheFormThatWasShown()
    {
        var sung = _project.AddAllomorph(_entryId, "sung");
        _project.Swap(_entryId, _sang);
        _project.Swap(_entryId, sung);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
        _project.Text(sung).Should().Be("sung");
    }

    [Fact]
    public async Task SwappedBack_EachCorrectionReachesTheFormThatWasShown()
    {
        var offline = await _project.AddDevice();
        var alsoOffline = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.Type(_entryId, "sang-corrected");
        await alsoOffline.Type(_entryId, "sing-corrected");
        await alsoOffline.Sync();
        _project.Swap(_entryId, _sing);
        await _project.SyncWithFieldWorks();
        await Sync();
        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang-corrected");

        await offline.Type(_entryId, "sing-corrected-again");
        await Sync(offline, _device);

        _project.Text(_sing).Should().Be("sing-corrected-again");
        _project.Text(_sang).Should().Be("sang-corrected");
    }

    [Theory]
    [InlineData(Typed.BeforeTheSync)]
    [InlineData(Typed.BeforeTheSyncButArrivesLater)]
    [InlineData(Typed.AfterTheSync)]
    public async Task ALanguageThatIsEmptyInBothForms_IsFilledInTheOneThatWasShown(Typed typed)
    {
        if (typed != Typed.AfterTheSync) await _device.Type(_entryId, "chanter", "fr");
        if (typed == Typed.BeforeTheSync) await _device.Sync();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        if (typed == Typed.AfterTheSync) await _device.Type(_entryId, "chanter", "fr");
        await Sync();

        _project.Text(_sing, "fr").Should().Be("chanter");
        _project.Text(_sang, "fr").Should().Be("");
    }

    [Fact]
    public async Task ALanguageThatIsEmptyInBothForms_IsFilledInTheNewLexemeFormOnceItIsShown()
    {
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.Type(_entryId, "chanter", "fr");
        await Sync();

        _project.Text(_sing, "fr").Should().Be("");
        _project.Text(_sang, "fr").Should().Be("chanter");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALanguageThatOnlyOneFormHas_StaysThere(bool theOldFormHasIt)
    {
        _project.SetText(theOldFormHasIt ? _sing : _sang, "chante", "fr");
        await Sync();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "chanter", "fr");
        await Sync();

        _project.Text(_sing, "fr").Should().Be("chanter");
        _project.Text(_sang, "fr").Should().Be(theOldFormHasIt ? "" : "chante");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FormsWithTheSameTexts_AreToldApart(bool seenTheSwap)
    {
        _project.SetText(_sang, "sing");
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        if (seenTheSwap) await _device.Sync();
        await _device.Type(_entryId, "corrected");
        await Sync();

        _project.Text(_sing).Should().Be(seenTheSwap ? "sing" : "corrected");
        _project.Text(_sang).Should().Be(seenTheSwap ? "corrected" : "sing");
    }

    [Fact]
    public async Task AnEditorThatWasOpenWhenTheSwapArrived_CorrectsTheFormItShows()
    {
        var shown = await _device.Open(_entryId);
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.Save(shown, e => e.LexemeForm["en"] = "sing-corrected");
        await Sync();

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
    }

    /// <summary>The text on the screen fits two forms, but not the lexeme form</summary>
    [Fact]
    public async Task AnOpenEditorWithATextOfTwoFormerForms_ChangesNone()
    {
        _project.SetText(_sang, "sing");
        _project.Swap(_entryId, _sang);
        await Sync();
        var shown = await _device.Open(_entryId);
        var sung = _project.AddAllomorph(_entryId, "sung");
        _project.Swap(_entryId, sung);
        await Sync();
        await _device.Save(shown, e => e.LexemeForm["en"] = "corrected");
        await Sync();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sing");
        _project.Text(sung).Should().Be("sung");
    }

    /// <summary>The new form has the very text that was on the screen. The old one had it only beside a text from another device.</summary>
    [Fact]
    public async Task ACorrectionOfATextThatTheNewFormHasToo_ReachesTheFormThatWasShown()
    {
        var other = await _project.AddDevice();
        _project.SetText(_sang, "same");
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await other.Type(_entryId, "chanter", "fr");
        await _device.Type(_entryId, "same");
        await _device.Type(_entryId, "corrected");
        await Sync(_device, other);

        _project.Text(_sing).Should().Be("corrected");
        _project.Text(_sing, "fr").Should().Be("chanter");
        _project.Text(_sang).Should().Be("same");
    }

    /// <summary>The old form had both texts that are on the screen, but never together. An editor that was open for long could show it like that.</summary>
    [Fact]
    public async Task ACorrectionOfATextThatTheOldFormOnceHad_BesideALateTextOfThatForm_ChangesNone()
    {
        await _device.Type(_entryId, "sang");
        await _device.Type(_entryId, "sing");
        await Sync();
        var offline = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await Sync();
        await offline.Type(_entryId, "chanter", "fr");
        await offline.Sync();
        await _device.Sync();
        await _device.Type(_entryId, "sang-corrected");
        await Sync();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sing, "fr").Should().Be("chanter");
        _project.Text(_sang).Should().Be("sang");
        _project.Text(_sang, "fr").Should().Be("");
    }

    [Fact]
    public async Task ALateCorrectionBesideATextOfTheNewForm_CanBeCorrectedAgain()
    {
        _project.SetText(_sang, "chante", "fr");
        var offline = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await Sync();
        await offline.Type(_entryId, "sing-corrected");
        await offline.Sync();
        await _device.Sync();
        (await _device.Open(_entryId)).LexemeForm.Values.Should().BeEquivalentTo(
            new Dictionary<WritingSystemId, string> { ["en"] = "sing-corrected", ["fr"] = "chante" }, "until the next merge, both are shown");
        await _device.Type(_entryId, "sing-corrected-again");
        await _device.Type(_entryId, "chanter", "fr");
        await Sync();

        _project.Text(_sing).Should().Be("sing-corrected-again");
        _project.Text(_sang).Should().Be("sang");
        _project.Text(_sang, "fr").Should().Be("chanter");
    }

    /// <summary>FieldWorks doesn't get morph types from FW Lite yet, so only the lexeme form has to stay right</summary>
    [Fact]
    public async Task AMorphTypeChangedBeforeTheSwapWasSeen_ChangesNoForm()
    {
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Edit(_entryId, e =>
        {
            e.MorphType = MorphTypeKind.BoundStem;
            e.LexemeForm["en"] = "sing-corrected";
        });
        await Sync();

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
        (await _project.InLite(_entryId))!.MorphType.Should().Be(MorphTypeKind.Stem);
    }

    /// <summary>
    /// A known limit: the correction is only in the history, as it was before. The form is now an allomorph of the other word,
    /// or gone if both words had the same.
    /// </summary>
    [Theory]
    [InlineData("other")]
    [InlineData("sing")]
    public async Task AWordMergedIntoAnother_KeepsFieldWorksTexts(string otherWord)
    {
        var otherId = Guid.NewGuid();
        var otherForm = await _project.CreateWord(otherId, otherWord);
        await Sync();
        _project.InFieldWorks(() => _project.LexEntry(otherId).MergeObject(_project.LexEntry(_entryId), true));
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await _device.Sync();
        await _project.SyncWithFieldWorks();

        _project.LexEntry(otherId).LexemeFormOA.Should().Be(otherForm);
        _project.LexEntry(otherId).AllAllomorphs.Select(f => _project.Text(f)).Distinct()
            .Should().BeEquivalentTo(((string[])[otherWord, "sing", "sang"]).Distinct());
        (await _project.SyncWithFieldWorks()).Should().Be(new LexCore.Sync.SyncResult(0, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStemThatBecomesAnAffix_StaysTheSameFormIfItsTextStays(bool textChanged)
    {
        var form = _project.Convert(_entryId);
        if (textChanged) _project.SetText(form, "ing");
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(form).Should().Be(textChanged ? "ing" : "sing-corrected", "with another text it could just as well be a new form");
        _project.Text(_sang).Should().Be("sang");
        await _device.Type(_entryId, "seen");
        await Sync();
        _project.Text(form).Should().Be("seen");
    }

    /// <summary>FieldWorks doesn't get the morph type from FW Lite, so somebody changes it there too. That isn't a swap.</summary>
    [Fact]
    public async Task AStemThatBecomesAnAffixInFwLiteFirst_StaysTheSameForm()
    {
        var other = await _project.AddDevice();
        await _device.Edit(_entryId, e => e.MorphType = MorphTypeKind.Suffix);
        await _device.Sync();
        await _project.SyncWithFieldWorks();
        var form = _project.Convert(_entryId);
        await _project.SyncWithFieldWorks();
        await other.Type(_entryId, "sing-corrected");
        await Sync(other);

        _project.Text(form).Should().Be("sing-corrected");
    }

    [Fact]
    public async Task AfterASwap_AStemThatBecomesAnAffix_StaysTheSameForm()
    {
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.Type(_entryId, "sang-corrected");
        var form = _project.Convert(_entryId);
        await _project.SyncWithFieldWorks();
        await Sync();

        _project.Text(form).Should().Be("sang-corrected");
        _project.Text(_sing).Should().Be("sing");
    }

    [Fact]
    public async Task AfterASwapAndAnAffixFromTheNewForm_ACorrectionStillReachesTheOldForm()
    {
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        var form = _project.Convert(_entryId);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(form).Should().Be("sang");
        _project.Text(_sing).Should().Be("sing-corrected");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AStemThatBecomesAnAffixAndIsSwappedInOneGo_IsNotTakenForTheNewLexemeForm(bool textAdded)
    {
        var affix = _project.Convert(_entryId);
        if (textAdded) _project.SetText(affix, "chanter", "fr");
        var other = _project.AddAllomorph(_entryId, "sung");
        _project.Swap(_entryId, other);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(other).Should().Be("sung");
        _project.Text(affix).Should().Be("sing", "a known limit: nothing says that this was the lexeme form, so the correction is only in the history");
    }

    [Fact]
    public async Task OnceAWordWasSwapped_TheLaterOfTwoOfflineEditsWins()
    {
        var other = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await Sync(_device, other);
        await _device.Type(_entryId, "earlier");
        await other.Type(_entryId, "later");
        await Sync(other);
        await Sync(_device);

        _project.Text(_sang).Should().Be("later");
        _project.Text(_sing).Should().Be("sing");
    }

    /// <summary>FieldWorks stores accents decomposed. FW Lite should too, but has some words from before it did.</summary>
    [Fact]
    public async Task CorrectionsWithComposedAccents_AllReachTheOldForm()
    {
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing\u00e9");
        await _device.Type(_entryId, "sing\u00e9s");
        await _device.Sync();
        await _project.SyncWithFieldWorks();
        _project.Text(_sing).Normalize().Should().Be("sing\u00e9s");
        await _device.Type(_entryId, "sing\u00e9es");
        await Sync();

        _project.Text(_sing).Normalize().Should().Be("sing\u00e9es");
        _project.Text(_sang).Should().Be("sang");
    }

    [Fact]
    public async Task TheLaterOfTwoCorrectionsOfTheOldForm_Wins()
    {
        var other = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "earlier");
        await other.Type(_entryId, "later");
        await Sync(other);
        await Sync(_device);

        _project.Text(_sing).Should().Be("later");
        _project.Text(_sang).Should().Be("sang");
    }

    [Fact]
    public async Task OnceAWordWasSwapped_AClearedLanguageStaysCleared()
    {
        _project.SetText(_sang, "chante", "fr");
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.Edit(_entryId, e => e.LexemeForm.Values.Remove("fr"));
        await Sync();

        _project.Text(_sang, "fr").Should().BeEmpty();
        _project.Text(_sang).Should().Be("sang");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClearingTheOldForm_ChangesNoForm(bool bothHaveTheLanguage)
    {
        _project.SetText(_sing, "chanter", "fr");
        if (bothHaveTheLanguage) _project.SetText(_sang, "chante", "fr");
        await Sync();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Edit(_entryId, e => e.LexemeForm.Values.Remove("fr"));
        await Sync();

        _project.Text(_sing, "fr").Should().Be("chanter");
        _project.Text(_sang, "fr").Should().Be(bothHaveTheLanguage ? "chante" : "");
    }

    /// <summary>The cleared text wasn't carried over, so it must not disappear when the form comes back either</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClearingTheOldForm_DoesNotClearItOnceItIsSwappedBack(bool theOtherFormHasTheLanguage)
    {
        _project.SetText(_sing, "chanter", "fr");
        if (theOtherFormHasTheLanguage) _project.SetText(_sang, "chante", "fr");
        await Sync();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Edit(_entryId, e => e.LexemeForm.Values.Remove("fr"));
        await Sync();
        _project.Swap(_entryId, _sing);
        await Sync();

        _project.Text(_sing, "fr").Should().Be("chanter");
        _project.Text(_sang, "fr").Should().Be(theOtherFormHasTheLanguage ? "chante" : "");
    }

    /// <summary>An affix takes the stem's place, and then the stem comes back and the affix is deleted. That isn't an affix that became a stem.</summary>
    [Fact]
    public async Task SwappedBackFromAnAffixThatIsDeletedThen_KeepsItsText()
    {
        var affix = _project.AddAllomorph(_entryId, "ing", isAffix: true);
        _project.Swap(_entryId, affix);
        await Sync();
        await _device.Type(_entryId, "ing-corrected");
        await Sync();
        _project.Swap(_entryId, _sing);
        _project.InFieldWorks(() => _project.LexEntry(_entryId).AlternateFormsOS.Remove(affix));
        await _project.SyncWithFieldWorks();
        _project.Text(_sing).Should().Be("sing");
        await _device.Type(_entryId, "ing-corrected-again");
        await Sync();

        _project.Text(_sing).Should().Be("sing");
    }

    /// <summary>Also if both have the same text, because the snapshot says that the affix was an allomorph</summary>
    [Theory]
    [InlineData("ing")]
    [InlineData("sing")]
    public async Task AStemSwappedWithAnAffixAndDeletedInOneGo_DoesNotGiveTheAffixItsText(string text)
    {
        var affix = _project.AddAllomorph(_entryId, text, isAffix: true);
        await Sync();
        _project.Swap(_entryId, affix);
        _project.InFieldWorks(() => _project.LexEntry(_entryId).AlternateFormsOS.Remove(_sing));
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(affix).Should().Be(text);
    }

    /// <summary>
    /// Until the next merge, the new form is shown without the text that someone cleared in the old one.
    /// Neither form is empty there in FieldWorks, so what is filled in stays in the history.
    /// </summary>
    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    public async Task ALanguageOfTheOldFormThatWasClearedLate_IsNotFilledInThere(string ws)
    {
        var offline = await _project.AddDevice();
        _project.SetText(_sing, "chanter", "fr");
        _project.SetText(_sang, "chante", "fr");
        await Sync(_device, offline);
        _project.Swap(_entryId, _sang);
        await Sync();
        await offline.Edit(_entryId, e => e.LexemeForm.Values.Remove("fr"));
        await offline.Sync();
        await _device.Sync();
        (await _device.Open(_entryId)).LexemeForm.Values.Should().BeEquivalentTo(new Dictionary<WritingSystemId, string> { ["en"] = "sang" });
        await _device.Type(_entryId, "corrected", ws);
        await Sync();

        Texts().Should().Equal(ws == "en" ? ["corrected", "chante", "sing", "chanter"] : ["sang", "chante", "sing", "chanter"]);
    }

    /// <summary>The word on the screen is the old form, but the empty text beside it is from the new one</summary>
    [Theory]
    [InlineData("")]
    [InlineData("chanter")]
    public async Task AnEmptyLanguageBesideALateCorrection_IsFilledInOnlyIfTheOldFormHasNone(string french)
    {
        var offline = await _project.AddDevice();
        _project.SetText(_sing, french, "fr");
        await Sync(_device, offline);
        _project.Swap(_entryId, _sang);
        await Sync();
        await offline.Type(_entryId, "sing-corrected");
        await offline.Sync();
        await _device.Sync();
        (await _device.Open(_entryId)).LexemeForm.Values.Should().BeEquivalentTo(new Dictionary<WritingSystemId, string> { ["en"] = "sing-corrected" });
        await _device.Type(_entryId, "corrected", "fr");
        await Sync();

        Texts().Should().Equal("sang", "", "sing-corrected", french == "" ? "corrected" : french);
    }

    /// <summary>
    /// A late change of the old form is shown beside a text that both forms have. Then nothing says which form is meant,
    /// so FieldWorks keeps its texts.
    /// </summary>
    [Theory]
    [InlineData("chanter-late", "en")]
    [InlineData("chanter-late", null)]
    [InlineData("", "en")]
    [InlineData("", "fr")]
    public async Task ACorrectionThatFitsBothForms_ChangesNone(string lateFrench, string? ws)
    {
        var offline = await _project.AddDevice();
        _project.SetText(_sang, "sing");
        _project.SetText(_sing, "chanter", "fr");
        _project.SetText(_sang, "chante", "fr");
        await Sync(_device, offline);
        _project.Swap(_entryId, _sang);
        await Sync();
        await offline.Edit(_entryId, e =>
        {
            if (lateFrench == "") e.LexemeForm.Values.Remove("fr");
            else e.LexemeForm["fr"] = lateFrench;
        });
        await offline.Sync();
        await _device.Sync();
        if (ws is not null) await _device.Type(_entryId, "corrected", ws);
        // Restoring writes the texts again that are on the screen
        else
        {
            var word = await _device.Open(_entryId);
            await _device.Api.DeleteEntry(_entryId);
            await _device.Api.CreateEntry(word, CreateEntryOptions.WithMainPublication with { AllowExistingIds = true });
        }
        await Sync();

        Texts().Should().BeEquivalentTo("sing", "chante", "sing", lateFrench == "" ? "chanter" : lateFrench);
    }

    /// <summary>All between two syncs, so it looks like a stem that became an affix and got another text</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("chanter")]
    public async Task AStemReplacedByANewAffixAndDeletedInOneGo_DoesNotGiveTheAffixItsText(string? french)
    {
        if (french is not null) _project.SetText(_sing, french, "fr");
        await Sync();
        var affix = _project.AddAllomorph(_entryId, "ing", french, isAffix: true);
        _project.Swap(_entryId, affix);
        _project.InFieldWorks(() => _project.LexEntry(_entryId).AlternateFormsOS.Remove(_sing));
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(affix).Should().Be("ing");
    }

    [Fact]
    public async Task ASwappedWordThatIsDeletedAndRestored_CanBeEditedAgain()
    {
        _project.Swap(_entryId, _sang);
        await Sync();
        var word = await _device.Open(_entryId);
        await _device.Api.DeleteEntry(_entryId);
        await _device.Sync();
        await _project.SyncWithFieldWorks();
        await _device.Api.CreateEntry(word, CreateEntryOptions.WithMainPublication with { AllowExistingIds = true });
        await Sync();
        await _device.Type(_entryId, "first");
        await Sync();
        await _device.Type(_entryId, "second");
        await Sync();

        _project.Text(_project.LexEntry(_entryId).LexemeFormOA).Should().Be("second");
    }

    /// <summary>Restoring writes the whole word again, with the form that the device had</summary>
    [Fact]
    public async Task AWordDeletedAndRestoredBeforeTheSwapWasSeen_KeepsBothForms()
    {
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        var word = await _device.Open(_entryId);
        await _device.Api.DeleteEntry(_entryId);
        await _device.Api.CreateEntry(word, CreateEntryOptions.WithMainPublication with { AllowExistingIds = true });
        await Sync();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");
    }

    /// <summary>Restoring writes all texts that the device shows. Those can come from two forms, or lack one that another device added.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWordRestoredWithACorrectionOfTheOldForm_KeepsTheNewForm(bool theOldFormHasAnotherText)
    {
        _project.SetText(_sing, "chanter", "fr");
        if (!theOldFormHasAnotherText) _project.SetText(_sing, "", "fr");
        await Sync();
        var other = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        if (!theOldFormHasAnotherText) await other.Type(_entryId, "chanter", "fr");
        // now the device shows the correction beside the French of the new form, which is empty
        await _device.Sync();
        var word = await _device.Open(_entryId);
        word.LexemeForm.Values.Should().BeEquivalentTo(new Dictionary<WritingSystemId, string> { ["en"] = "sing-corrected" });
        await _device.Api.DeleteEntry(_entryId);
        await _device.Api.CreateEntry(word, CreateEntryOptions.WithMainPublication with { AllowExistingIds = true });
        await Sync(_device, other);

        _project.Text(_sang).Should().Be("sang");
        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sing, "fr").Should().Be(theOldFormHasAnotherText ? "chanter" : "", "as for any word, restoring it replaces what was typed before");
    }

    [Fact]
    public async Task AWordRestoredWithCorrectionsOfTwoOldForms_ChangesNoOtherForm()
    {
        var sung = _project.AddAllomorph(_entryId, "sung");
        var sawSing = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        var sawSang = await _project.AddDevice();
        _project.Swap(_entryId, sung);
        await Sync();
        await sawSing.Type(_entryId, "sing-corrected");
        await sawSang.Type(_entryId, "chanter", "fr");
        await sawSing.Sync();
        await sawSang.Sync();
        await _device.Sync();
        var word = await _device.Open(_entryId);
        word.LexemeForm.Values.Should().BeEquivalentTo(new Dictionary<WritingSystemId, string> { ["en"] = "sing-corrected", ["fr"] = "chanter" });
        await _device.Api.DeleteEntry(_entryId);
        await _device.Api.CreateEntry(word, CreateEntryOptions.WithMainPublication with { AllowExistingIds = true });
        await Sync();

        string[] texts = [_project.Text(_sing), _project.Text(_sing, "fr"), _project.Text(_sang), _project.Text(_sang, "fr"), _project.Text(sung), _project.Text(sung, "fr")];
        texts.Should().Equal("sing-corrected", "", "sang", "chanter", "sung", "");
    }

    /// <summary>A newer app can restore a word without writing its texts again. When an older one does that too, later, Harmony ignores it</summary>
    [Fact]
    public async Task AWordRestoredTwice_KeepsTheCorrectionFromBetween()
    {
        var other = await _project.AddDevice();
        var word = await _device.Open(_entryId);
        await _device.Api.DeleteEntry(_entryId);
        await _device.Sync();
        await other.Sync();
        await _device.Undelete(_entryId);
        await _device.Type(_entryId, "sing-corrected");
        await other.Api.CreateEntry(word, CreateEntryOptions.WithMainPublication with { AllowExistingIds = true });
        await other.Sync();
        await _device.Sync();
        (await _project.InLite(_entryId))!.LexemeForm["en"].Should().Be("sing-corrected");
        _project.Swap(_entryId, _sang);
        await Sync();

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
    }

    [Fact]
    public async Task ADeviceWhoseClockIsAhead_CorrectsTheFormItShows()
    {
        var other = await _project.AddDevice();
        await _device.AddCommitInTheFuture();
        await Sync(_device);
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await other.Type(_entryId, "sing-corrected");
        await _device.Type(_entryId, "sing-corrected-too");
        await Sync(other);
        await Sync(_device);
        await _device.Type(_entryId, "sang-corrected");
        await Sync();

        _project.Text(_sing).Should().Be("sing-corrected-too");
        _project.Text(_sang).Should().Be("sang-corrected");
    }

    [Fact]
    public async Task FieldWorksChangedTheOldFormToo_ItsTextStays()
    {
        _project.Swap(_entryId, _sang);
        _project.SetText(_sing, "singe");
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(_sing).Should().Be("singe");
        _project.Text(_sang).Should().Be("sang");
    }

    [Fact]
    public async Task FieldWorksUndidACorrection_ItIsNotMadeAgain()
    {
        await _device.Type(_entryId, "sing-corrected");
        await Sync();
        _project.SetText(_sing, "sing");
        _project.Swap(_entryId, _sang);
        await Sync();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheOldFormWasDeleted_TheNewOneStays(bool beforeTheSync)
    {
        _project.Swap(_entryId, _sang);
        if (!beforeTheSync) await _project.SyncWithFieldWorks();
        _project.InFieldWorks(() => _project.LexEntry(_entryId).AlternateFormsOS.Remove(_sing));
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await Sync();

        _project.Text(_sang).Should().Be("sang");
    }

    [Theory]
    [InlineData(null)]
    // names a merge that we don't have, and no text
    [InlineData("""{"Seen":"SEEN","Shown":{"ENTRY":{"LexemeForm":{}}}}""")]
    public async Task AnUnclearEditFromBeforeTheSwap_ReachesTheOldForm(string? note)
    {
        await _device.TypeWithNote(_entryId, "sing-corrected", note?.Replace("SEEN", Guid.NewGuid().ToString()).Replace("ENTRY", _entryId.ToString()));
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await Sync();

        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
    }

    /// <summary>A known limit, as before: an app without the note doesn't say which form was on the screen, and by its time it's the new one</summary>
    [Fact]
    public async Task AnOldAppsEditFromAfterTheSwap_CountsForTheNewLexemeForm()
    {
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.TypeWithNote(_entryId, "sang-corrected", note: null);
        await Sync();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang-corrected");
    }

    [Theory]
    [InlineData("""{"Seen":"SEEN","Shown":{"ENTRY":{"LexemeForm":{"en":"sing"},"MorphType":"Stem"}}}""", true)]
    // from a newer app
    [InlineData("""{"Seen":null,"Shown":{"ENTRY":{"LexemeForm":{"en":"sing"},"MorphType":"NewType","New":1}},"New":1}""", true)]
    // nothing to go by, so it counts as an edit of the lexeme form
    [InlineData("""{"Seen":"SEEN","Shown":{}}""", false)]
    [InlineData("{", false)]
    [InlineData("""{"Seen":"SEEN","Shown":{"ENTRY":{"LexemeForm":{"not a language!":"sing"}}}}""", false)]
    [InlineData("""{"Seen":"SEEN","Shown":{"ENTRY":{"LexemeForm":{"":"sing"}}}}""", false)]
    [InlineData("""{"Seen":"SEEN","Shown":{"ENTRY":{"LexemeForm":{"en":null}}}}""", null)]
    [InlineData("""{"Seen":"SEEN","Shown":{"ENTRY":null}}""", false)]
    [InlineData("""{"Seen":"no id","Shown":{"ENTRY":{"LexemeForm":{"en":"sing"}}}}""", false)]
    [InlineData("null", false)]
    public async Task UnusualNotes_AreUsedAsFarAsPossible(string note, bool? showsTheOldForm)
    {
        var unknownCommit = Guid.NewGuid().ToString();
        _project.Swap(_entryId, _sang);
        await Sync();
        await _device.TypeWithNote(_entryId, "corrected", note.Replace("SEEN", unknownCommit).Replace("ENTRY", _entryId.ToString()));
        await Sync();

        _project.Text(_sing).Should().Be(showsTheOldForm is true ? "corrected" : "sing");
        _project.Text(_sang).Should().Be(showsTheOldForm is false ? "corrected" : "sang");
    }

    [Fact]
    public async Task ASnapshotWithoutTheRecord_StartsWithTheLexemeFormsAsTheyAre()
    {
        await _project.SaveSnapshot(null);
        _project.Swap(_entryId, _sang);
        await Sync();
        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");

        _project.Swap(_entryId, _sing);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sang-corrected");
        await Sync();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang-corrected");
    }

    [Fact]
    public async Task ADryRunWritesNothing()
    {
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Type(_entryId, "sing-corrected");
        await _device.Sync();
        var result = await _project.SyncDryRun();

        result.FwDataDryRunRecords.Should().ContainSingle();
        result.CrdtDryRunRecords.Should().ContainSingle();
        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");
        (await _project.InLite(_entryId))!.LexemeForm["en"].Should().Be("sing-corrected");
    }
}
