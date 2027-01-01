using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>Swapped lexeme forms together with merged words. The word "sing" gets the lexeme form "sang", and "swim" and "dive" are other words.</summary>
public class SwapAndMergeTests : IAsyncLifetime
{
    private readonly SwapSyncFixture _project = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _otherId = Guid.NewGuid();
    private readonly Guid _thirdId = Guid.NewGuid();
    private IMoForm _sing = null!, _sang = null!, _swim = null!;
    private SwapSyncFixture.Device _device = null!, _offline = null!;

    public async Task InitializeAsync()
    {
        await _project.InitializeAsync();
        _sing = await _project.CreateWord(_entryId, "sing");
        _sang = _project.AddAllomorph(_entryId, "sang");
        _swim = await _project.CreateWord(_otherId, "swim");
        await _project.CreateWord(_thirdId, "dive");
        await _project.FirstSync();
        await _project.SyncWithFieldWorks();
        _device = await _project.AddDevice();
        _offline = await _project.AddDevice();
        _project.Swap(_entryId, _sang);
        await _project.SyncWithFieldWorks();
        await _device.Sync();
    }

    public Task DisposeAsync() => _project.DisposeAsync();

    /// <summary>The offline device stays away until it has something to send, so it doesn't see the swap</summary>
    private bool _typed;

    private async Task Settle()
    {
        await _device.Sync();
        if (_typed) await _offline.Sync();
        await _project.SyncWithFieldWorks();
        (await _project.SyncWithFieldWorks()).Should().Be(new SyncResult(0, 0));
    }

    [Theory]
    [InlineData(true, "sang")]
    [InlineData(true, "swim")]
    [InlineData(false, "sang")]
    [InlineData(false, "swim")]
    public async Task MergedInLite(bool intoSwapped, string chosen)
    {
        var (s, t) = intoSwapped ? (_otherId, _entryId) : (_entryId, _otherId);
        var source = await _device.Open(s); var target = await _device.Open(t);
        var result = target.Copy(); result.LexemeForm["en"] = chosen;
        await _device.Api.MergeEntries(source, target, result);
        await Settle();
        _typed = true;
        await _offline.Type(_entryId, "sing-corrected");
        await Settle();
        _project.Text(_sang).Should().BeOneOf("sang", "");
        await _device.Sync();
        await _device.Type(t, "headword");
        await Settle();
        _project.Text(_project.LexEntry(t).LexemeFormOA).Should().Be("headword");
    }

    /// <summary>The merge of the other word holds the edit of this one</summary>
    [Fact]
    public async Task MergedInLite_ByADeviceThatDoesNotKnowTheSwap()
    {
        _typed = true;
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = "swum";
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await Settle();

        _project.Text(_sing).Should().Be("swum");
        _project.Text(_sang).Should().Be("sang");
        _project.LexEntry(_entryId).LexemeFormOA.Should().Be(_sang);
        (await _project.InLite(_entryId))!.LexemeForm["en"].Should().Be("sang");
    }

    /// <summary>The headword of the merged word. FieldWorks takes it along as a form of its own, so the former one keeps its text</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AMergeThatChoseTheOtherHeadword_ByADeviceThatDoesNotKnowTheSwap_KeepsAllForms(bool isChain, bool undo)
    {
        _typed = true;
        string[] others = ["swim"];
        if (isChain)
        {
            others = ["swim", "dive"];
            var middle = await _offline.Open(_otherId);
            var chosen = middle.Copy(); chosen.LexemeForm["en"] = "dive";
            await _offline.Api.MergeEntries(await _offline.Open(_thirdId), middle, chosen);
        }
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = others[^1];
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await Settle();

        Forms().Should().BeEquivalentTo(["sing", .. others]);
        _project.Text(_project.LexEntry(_entryId).LexemeFormOA).Should().Be("sang");
        if (!undo) return;

        await _offline.Api.UndoMergeEntries(_otherId);
        await Settle();
        _project.Text(_sing).Should().Be("sing");
        _project.Text(_project.LexEntry(_entryId).LexemeFormOA).Should().Be("sang");

        IEnumerable<string> Forms() => _project.LexEntry(_entryId).AlternateFormsOS.Select(f => _project.Text(f));
    }

    /// <summary>The merge comes after the swap, but its author hadn't seen that. So the state before the merge has the swapped form, and it was the former one that the merge changed</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMergeByADeviceThatDoesNotKnowTheSwap_IsUndone(bool syncedBefore)
    {
        _typed = true;
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = "swum";
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await _offline.Sync();
        if (syncedBefore) await Settle();
        await _offline.Api.UndoMergeEntries(_otherId);
        await Settle();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");
        (await _project.InLite(_entryId))!.LexemeForm["en"].Should().Be("sang");
    }

    /// <summary>The device still shows its own form, and corrects that once more. An undo leaves later edits alone</summary>
    [Fact]
    public async Task AFormThatWasCorrectedAfterTheMerge_Stays_WhenTheMergeIsUndone()
    {
        _typed = true;
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = "swum";
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await _offline.Type(_entryId, "swam");
        await _offline.Sync();
        await _offline.Api.UndoMergeEntries(_otherId);
        await Settle();

        _project.Text(_sing).Should().Be("swam");
        _project.Text(_sang).Should().Be("sang");
    }

    /// <summary>A merge can also take a text out. Then there is nothing left to compare with</summary>
    [Fact]
    public async Task AMergeThatClearedALanguage_IsUndone()
    {
        await _device.Type(_entryId, "chanter", "fr");
        var target = await _device.Open(_entryId);
        var result = target.Copy(); result.LexemeForm.Values.Remove("fr");
        await _device.Api.MergeEntries(await _device.Open(_otherId), target, result);
        await Settle();
        (await _project.InLite(_entryId))!.LexemeForm["fr"].Should().Be("");
        await _device.Api.UndoMergeEntries(_otherId);
        await Settle();

        _project.Text(_sang, "fr").Should().Be("chanter");
        (await _project.InLite(_entryId))!.LexemeForm["fr"].Should().Be("chanter");
    }

    /// <summary>Two devices merge the same two words. Only the merge of the first one happens, so nothing chosen in the other one may reach FieldWorks</summary>
    [Fact]
    public async Task AMergeThatDidNothing_ChangesNoForm()
    {
        _typed = true;
        var third = Guid.NewGuid();
        await _device.Api.CreateEntry(new Entry { Id = third, LexemeForm = { ["en"] = "swim" } });
        // The offline device doesn't know this merge, so its own one does nothing
        await _device.Api.MergeEntries(await _device.Open(third), await _device.Open(_otherId), await _device.Open(_otherId));
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = "swum";
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await Settle();

        (await _project.InLite(_otherId)).Should().NotBeNull("the merge did nothing");
        _project.Text(_sang).Should().Be("sang");
        _project.Text(_sing).Should().Be("sing");
    }

    /// <summary>Lite and FieldWorks chose the same headword, each in its own way. So what the merge left looks as if nobody had changed it since</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheMergeChoseTheTextOfTheSwappedForm_AndIsUndone(bool syncedBefore)
    {
        _typed = true;
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = "sang";
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await _offline.Sync();
        if (syncedBefore) await Settle();
        await _offline.Api.UndoMergeEntries(_otherId);
        await Settle();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");
        (await _project.InLite(_entryId))!.LexemeForm["en"].Should().Be("sang");
    }

    /// <summary>The forms are swapped back before the undo. In Lite the merge and its undo change nothing, because the swapped form had the chosen text already</summary>
    [Fact]
    public async Task TheMergeChoseTheTextOfTheSwappedForm_AndIsUndoneWhenTheyAreSwappedBack()
    {
        _typed = true;
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = "sang";
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await Settle();
        _project.Text(_sing).Should().Be("sang");
        _project.Swap(_entryId, _sing);
        await Settle();
        await _device.Sync();
        await _device.Api.UndoMergeEntries(_otherId);
        await Settle();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");
        (await _project.InLite(_entryId))!.LexemeForm["en"].Should().Be("sing");
    }

    [Fact]
    public async Task AMergeThatChangedTheMorphType_IsUndone()
    {
        var target = await _device.Open(_entryId);
        var result = target.Copy(); result.MorphType = MorphTypeKind.BoundStem;
        await _device.Api.MergeEntries(await _device.Open(_otherId), target, result);
        await Settle();
        _sang.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphBoundStem);
        await _device.Api.UndoMergeEntries(_otherId);
        await Settle();

        _sang.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
        (await _project.InLite(_entryId))!.MorphType.Should().Be(MorphTypeKind.Stem);
    }

    /// <summary>The merge is older than the swap here, and is undone by a device that has seen both</summary>
    [Theory]
    [InlineData("swum")]
    [InlineData("swam")]
    public async Task AMergeFromBeforeTheSwap_IsUndoneAfterIt(string chosen)
    {
        var swam = _project.AddAllomorph(_otherId, "swam");
        await _project.SyncWithFieldWorks();
        var target = await _device.Open(_otherId);
        var result = target.Copy(); result.LexemeForm["en"] = chosen;
        await _device.Api.MergeEntries(await _device.Open(_entryId), target, result);
        await Settle();
        _project.Text(_swim).Should().Be(chosen);
        _project.Swap(_otherId, swam);
        await Settle();
        await _device.Sync();
        await _device.Api.UndoMergeEntries(_entryId);
        await Settle();

        _project.Text(_swim).Should().Be("swim");
        _project.Text(swam).Should().Be("swam");
        (await _project.InLite(_otherId))!.LexemeForm["en"].Should().Be("swam");
    }

    /// <summary>Both choose a headword for the same merge, and both texts are applied. An undo looks at what the first of them left, so it leaves another text alone</summary>
    [Theory]
    [InlineData("swum", "sang")]
    [InlineData("swam", "swam")]
    public async Task TheSameMergeByTwoDevices_IsUndone(string secondChoice, string expected)
    {
        var second = await _project.AddDevice();
        foreach (var (device, chosen) in new[] { (_device, "swum"), (second, secondChoice) })
        {
            var target = await device.Open(_entryId);
            var result = target.Copy(); result.LexemeForm["en"] = chosen;
            await device.Api.MergeEntries(await device.Open(_otherId), target, result);
        }
        await _device.Sync();
        await second.Sync();
        await Settle();
        await _device.Sync();
        await _device.Api.UndoMergeEntries(_otherId);
        await Settle();

        (await _project.InLite(_entryId))!.LexemeForm["en"].Should().Be(expected);
        _project.Text(_sang).Should().Be(expected);
        _project.Text(_sing).Should().Be("sing");
    }

    /// <summary>The second undo does nothing in Lite. Its text is that of the swapped form, and must not get into the former one</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMergeByADeviceThatDoesNotKnowTheSwap_IsUndoneByTwoDevices(bool syncedBefore)
    {
        _typed = true;
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = "swum";
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await _offline.Sync();
        await _device.Sync();
        await _device.Api.UndoMergeEntries(_otherId);
        if (syncedBefore) await _device.Sync();
        if (syncedBefore) await _project.SyncWithFieldWorks();
        await _offline.Api.UndoMergeEntries(_otherId);
        await Settle();

        _project.Text(_sing).Should().Be("sing");
        _project.Text(_sang).Should().Be("sang");
        (await _project.InLite(_entryId))!.LexemeForm["en"].Should().Be("sang");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MergedInFieldWorks(bool intoSwapped)
    {
        var (s, t) = intoSwapped ? (_otherId, _entryId) : (_entryId, _otherId);
        _project.InFieldWorks(() => _project.LexEntry(t).MergeObject(_project.LexEntry(s), true));
        await Settle();
        _typed = true;
        await _offline.Type(_entryId, "sing-corrected");
        await Settle();
        if (intoSwapped) { _project.Text(_sing).Should().Be("sing-corrected"); _project.Text(_sang).Should().Be("sang"); }
        await _device.Type(t, "headword");
        await Settle();
        _project.Text(_project.LexEntry(t).LexemeFormOA).Should().Be("headword");
    }

    [Fact]
    public async Task MergeUndoneInLite()
    {
        await _device.Api.MergeEntries(await _device.Open(_entryId), await _device.Open(_otherId), await _device.Open(_otherId));
        await _device.Api.UndoMergeEntries(_entryId);
        await Settle();
        _typed = true;
        await _offline.Type(_entryId, "sing-corrected");
        await Settle();
        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
    }

    [Fact]
    public async Task MorphTypeOfTheOldFormStaysAway()
    {
        _typed = true;
        await _offline.Edit(_entryId, e => { e.MorphType = MorphTypeKind.BoundStem; e.LexemeForm["en"] = "sing-corrected"; });
        await Settle();
        _project.Text(_sing).Should().Be("sing-corrected");
        _project.Text(_sang).Should().Be("sang");
        _sang.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
        await _device.Sync();
        await _device.Edit(_entryId, e => e.MorphType = MorphTypeKind.BoundStem);
        await Settle();
        _sang.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphBoundStem);
        _sing.MorphTypeRA.Guid.Should().Be(MoMorphTypeTags.kguidMorphStem);
    }
}
