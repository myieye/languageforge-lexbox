using FwLiteProjectSync.Tests.Fixtures;
using LexCore.Sync;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwLiteProjectSync.Tests;

/// <summary>Swapped lexeme forms together with merged words. The word "sing" gets the lexeme form "sang", and "swim" is another word.</summary>
public class SwapAndMergeTests : IAsyncLifetime
{
    private readonly SwapSyncFixture _project = new();
    private readonly Guid _entryId = Guid.NewGuid();
    private readonly Guid _otherId = Guid.NewGuid();
    private IMoForm _sing = null!, _sang = null!, _swim = null!;
    private SwapSyncFixture.Device _device = null!, _offline = null!;

    public async Task InitializeAsync()
    {
        await _project.InitializeAsync();
        _sing = await _project.CreateWord(_entryId, "sing");
        _sang = _project.AddAllomorph(_entryId, "sang");
        _swim = await _project.CreateWord(_otherId, "swim");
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

    /// <summary>The merge of the other word holds the edit of this one, and so does the undo</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergedInLite_ByADeviceThatDoesNotKnowTheSwap(bool undone)
    {
        _typed = true;
        var target = await _offline.Open(_entryId);
        var result = target.Copy(); result.LexemeForm["en"] = "swum";
        await _offline.Api.MergeEntries(await _offline.Open(_otherId), target, result);
        await Settle();
        _project.Text(_sing).Should().Be("swum");
        if (undone)
        {
            await _offline.Api.UndoMergeEntries(_otherId);
            await Settle();
            _project.Text(_sing).Should().Be("sing");
        }
        _project.Text(_sang).Should().Be("sang");
        _project.LexEntry(_entryId).LexemeFormOA.Should().Be(_sang);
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
