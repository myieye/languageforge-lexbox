using LcmCrdt.Tests.LocalSync;

namespace LcmCrdt.Tests.MiniLcmTests;

public class PartOfSpeechTwoDevicesTests : IAsyncLifetime
{
    private static readonly Guid AdverbId = new("46e4fe08-ffa0-4c8b-bf98-2c56f38904d9");
    private static readonly Guid ProjectId = new("5d0f0a37-3d57-4c0e-9d43-6a2c5b6f7e11");
    private readonly MiniLcmApiFixture _a = MiniLcmApiFixture.Create(projectId: ProjectId);
    private readonly MiniLcmApiFixture _b = MiniLcmApiFixture.Create(seedWs: false, projectId: ProjectId);
    private Entry _entry = null!;

    private Guid SenseA => _entry.Senses[0].Id;
    private Guid SenseB => _entry.Senses[1].Id;

    public async Task InitializeAsync()
    {
        await _a.InitializeAsync();
        await _b.InitializeAsync();
        _entry = await _a.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "often" }, Senses = [new Sense(), new Sense()] });
        await Sync();
    }

    public async Task DisposeAsync()
    {
        await _b.DisposeAsync();
        await _a.DisposeAsync();
    }

    private async Task Sync() =>
        await _b.DataModel.SyncWith(new OverJson(_a.DataModel, LocalSyncTestHelpers.JsonOptions(_a)));

    private static PartOfSpeech Adverb(string name = "Adverb") =>
        new() { Id = AdverbId, Name = { ["en"] = name }, Predefined = true };

    private static async Task Rename(MiniLcmApiFixture device, Action<MultiString> change)
    {
        var before = (await device.Api.GetPartOfSpeech(AdverbId))!;
        var after = before.Copy();
        change(after.Name);
        await device.Api.UpdatePartOfSpeech(before, after, device.Api);
    }

    private async Task<PartOfSpeech[]> AdverbsAfterSync()
    {
        await Sync();
        var onA = await _a.Api.GetPartsOfSpeech().Where(pos => pos.Id == AdverbId).ToArrayAsync();
        var onB = await _b.Api.GetPartsOfSpeech().Where(pos => pos.Id == AdverbId).ToArrayAsync();
        onB.Should().BeEquivalentTo(onA);
        return onA;
    }

    private async Task AssertSense(Guid senseId, string? expectedName)
    {
        foreach (var device in new[] { _a, _b })
        {
            var sense = (await device.Api.GetSense(_entry.Id, senseId))!;
            sense.PartOfSpeechId.Should().Be(expectedName is null ? null : AdverbId);
            sense.PartOfSpeech?.Name["en"].Should().Be(expectedName);
        }
    }

    [Fact]
    public async Task BothAddTheSameStandardItem_OneStays_AndBothMeaningsKeepIt()
    {
        await _a.Api.CreatePartOfSpeech(Adverb());
        await _a.Api.SetSensePartOfSpeech(SenseA, AdverbId);
        await _b.Api.CreatePartOfSpeech(Adverb("Adverbio"));
        await _b.Api.SetSensePartOfSpeech(SenseB, AdverbId);

        (await AdverbsAfterSync()).Should().ContainSingle().Which.Name["en"].Should().Be("Adverb");
        await AssertSense(SenseA, "Adverb");
        await AssertSense(SenseB, "Adverb");
    }

    [Fact]
    public async Task ItemDeletedOnTheOtherDevice_CanBeAddedAgainAndUsed()
    {
        await _a.Api.CreatePartOfSpeech(Adverb());
        await _a.Api.SetSensePartOfSpeech(SenseA, AdverbId);
        await Sync();
        await _a.Api.DeletePartOfSpeech(AdverbId);
        await Sync();

        await _b.Api.CreatePartOfSpeech(Adverb("Again"));
        await _b.Api.SetSensePartOfSpeech(SenseB, AdverbId);

        (await AdverbsAfterSync()).Should().ContainSingle().Which.Name["en"].Should().Be("Again");
        await AssertSense(SenseA, null);
        await AssertSense(SenseB, "Again");
    }

    [Fact]
    public async Task ItemRenamedWhileTheOtherDeviceDeletesIt_StaysDeleted()
    {
        await _a.Api.CreatePartOfSpeech(Adverb());
        await _a.Api.SetSensePartOfSpeech(SenseA, AdverbId);
        await Sync();

        await _a.Api.DeletePartOfSpeech(AdverbId);
        await Rename(_b, name => name["en"] = "Renamed");

        (await AdverbsAfterSync()).Should().BeEmpty();
        await AssertSense(SenseA, null);
    }

    [Fact]
    public async Task RenamesOnBothDevices_KeepTheLastPerWritingSystem()
    {
        await _a.Api.CreatePartOfSpeech(Adverb());
        await _a.Api.SetSensePartOfSpeech(SenseA, AdverbId);
        await Sync();

        await Rename(_a, name => { name["en"] = "From A"; name["fr"] = "Adverbe"; });
        await Rename(_b, name => { name["en"] = "From B"; name["es"] = "Adverbio"; });

        var adverb = (await AdverbsAfterSync()).Should().ContainSingle().Subject;
        adverb.Name.Values.Should().BeEquivalentTo(new Dictionary<WritingSystemId, string>
        {
            ["en"] = "From B", ["fr"] = "Adverbe", ["es"] = "Adverbio"
        });
        await AssertSense(SenseA, "From B");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Adverbe 2")]
    public async Task NameClearedOnOneDevice_AndChangedOrClearedOnTheOther_StillSyncs(string? changed)
    {
        var adverb = Adverb();
        adverb.Name["fr"] = "Adverbe";
        await _a.Api.CreatePartOfSpeech(adverb);
        await Sync();

        await Rename(_a, name => name.Values.Remove("fr"));
        await Rename(_b, name =>
        {
            if (changed is null) name.Values.Remove("fr");
            else name["fr"] = changed;
        });

        var name = (await AdverbsAfterSync()).Should().ContainSingle().Subject.Name;
        name["en"].Should().Be("Adverb");
        name["fr"].Should().Be(changed ?? "");
    }
}
