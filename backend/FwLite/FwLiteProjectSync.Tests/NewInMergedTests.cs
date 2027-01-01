using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Tests;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.Harmony;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// Somebody adds something in FW Lite to a word that was merged in FieldWorks meanwhile, which their device doesn't know yet. It goes into the remaining word.
/// The words are A(a1:ea a2), B(b1:eb), C(c1) and D(d1), and FieldWorks merges A into B and a1 into b1, while <see cref="FwLiteProjectSyncConfig.RepeatFieldWorksMergesInCrdt"/> is off.
/// </summary>
[Trait("Category", "Integration")]
public class NewInMergedTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    private const string Merged = "B(b1:eb:ea a2) C(c1) D(d1)";
    private MiniLcmApiFixture _device = null!;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = false;
        await CreateEntry(FwData, "A", Sense("a1", "ea"), Sense("a2"));
        await CreateEntry(FwData, "B", Sense("b1", "eb"));
        await CreateEntry(FwData, "C", Sense("c1"));
        await CreateEntry(FwData, "D", Sense("d1"));
        await Import();
        _device = MiniLcmApiFixture.Create(seedWs: false);
        await _device.InitializeAsync();
        await _device.GetService<CurrentProjectService>().UpdateLastUser("Test", "test"); // comments need an author
        await SyncDevice();
    }

    public override async Task DisposeAsync()
    {
        await _device.DisposeAsync();
        await base.DisposeAsync();
    }

    private Task SyncDevice() => _device.DataModel.SyncWith(CrdtServices.GetRequiredService<DataModel>());

    public static TheoryData<bool, string, string> Cases()
    {
        var cases = new TheoryData<bool, string, string>();
        foreach (var isLate in new[] { false, true })
        {
            cases.Add(isLate, "a meaning", "B(b1:eb:ea a2 new:example+picture) C(c1) D(d1)");
            cases.Add(isLate, "an example of the meaning that was merged", "B(b1:eb:ea:new a2) C(c1) D(d1)");
            cases.Add(isLate, "an example of the other meaning", "B(b1:eb:ea a2:new) C(c1) D(d1)");
            cases.Add(isLate, "a picture of the meaning that was merged", "B(b1:eb:ea+new a2) C(c1) D(d1)");
            cases.Add(isLate, "a picture of the other meaning", "B(b1:eb:ea a2+new) C(c1) D(d1)");
            cases.Add(isLate, "a component", Merged + " B>C");
            cases.Add(isLate, "a complex form", Merged + " C>B");
            cases.Add(isLate, "a complex form of the meaning that was merged", Merged + " C>b1");
            cases.Add(isLate, "a variant", Merged + " C~B");
            cases.Add(isLate, "a variant of the meaning that was merged", Merged + " C~b1");
            cases.Add(isLate, "a word that it is a variant of", Merged + " B~C");
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task GoesIntoTheRemainingWord(bool isLate, string added, string expected)
    {
        await Add(added);
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (isLate) await Sync();
        await SyncDevice();
        await Sync();

        (await Show(Crdt)).Should().Be(expected);
        (await Show(FwData)).Should().Be(expected);
        // In this release FieldWorks' type for any new complex form only comes with the next sync
        if (expected.Contains('>')) await Sync();
        if (!expected.Contains('+')) await NextSyncShouldDoNothing(); // a picture's file isn't there
        await SyncDevice();
        (await Show(_device.Api)).Should().Be(expected);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ATextGoesIntoTheRemainingWord(bool isLate, bool ofTheMeaning)
    {
        await Edit(_device.Api, "A", e =>
        {
            if (ofTheMeaning) e.Senses[0].Definition["en"] = new RichString("typed", "en");
            else e.Note["en"] = new RichString("typed", "en");
        });
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (isLate) await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be(Merged);
        var entry = await Entry(FwData, "B");
        (ofTheMeaning ? entry.Senses[0].Definition : entry.Note)["en"].GetPlainText().Should().Be("typed");
    }

    [Theory]
    [InlineData(false, "A")]
    [InlineData(false, "a1")]
    [InlineData(false, "a2")]
    [InlineData(true, "A")]
    [InlineData(true, "a1")]
    [InlineData(true, "a2")]
    public async Task ACommentIsStillThere(bool isLate, string subject)
    {
        await _device.Api.CreateCommentThread(
            new() { Id = New("comment"), SubjectId = Id(subject), SubjectType = subject == "A" ? SubjectType.Entry : SubjectType.Sense },
            new() { Id = Guid.NewGuid(), Text = "comment" });
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (isLate) await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be(Merged);
        (await SubjectOf("comment")).Should().Be(subject, "no change that apps know can give a comment another word");
    }

    /// <summary>Of a word that was only deleted nothing comes back, and neither does what somebody deleted in the one that was merged</summary>
    [Theory]
    [InlineData("deletes the word", "B(b1:eb) C(c1) D(d1)")]
    [InlineData("deletes the word and moves one meaning out of it", "B(b1:eb a2) C(c1) D(d1)")]
    [InlineData("deletes a meaning and merges the word", "B(b1:eb a1:ea new:example) C(c1) D(d1)")]
    [InlineData("merges the word and deletes the other one", "C(c1) D(d1)")]
    [InlineData("merges the word and that one into a third", "C(c1 b1:eb:ea a2 new:example) D(d1)")]
    public async Task WhenFieldWorksAlsoDeletesOrMerges(string fieldWorks, string expected)
    {
        await AddSense(_device.Api, "A", Sense("new", "example"));
        switch (fieldWorks)
        {
            case "deletes the word": await FwData.DeleteEntry(Id("A")); break;
            case "deletes the word and moves one meaning out of it":
                await FwData.MoveSense(Id("B"), Id("a2"), new(null, null), MoveKind.Reparent);
                await FwData.DeleteEntry(Id("A"));
                break;
            case "deletes a meaning and merges the word":
                await FwData.DeleteSense(Id("A"), Id("a2"));
                MergeInFieldWorks("A", "B");
                break;
            case "merges the word and deletes the other one":
                MergeInFieldWorks("A", "B", ("a1", "b1"));
                await Sync();
                await FwData.DeleteEntry(Id("B"));
                break;
            case "merges the word and that one into a third":
                MergeInFieldWorks("A", "B", ("a1", "b1"));
                await Sync();
                MergeInFieldWorks("B", "C");
                break;
        }
        await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be(expected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatIsDeletedAfterItWentAlong_StaysDeleted(bool inFieldWorks)
    {
        await AddSense(_device.Api, "A", Sense("new", "example"));
        await Component(_device.Api, "C", "A");
        await AddPicture(_device.Api, "a1", "picture");
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();
        await SyncDevice();
        await Sync();
        (await Show(Crdt)).Should().Be("B(b1:eb:ea+picture a2 new:example) C(c1) D(d1) C>B");
        await SyncDevice();

        IMiniLcmApi api = inFieldWorks ? FwData : _device.Api;
        await api.DeleteSense(Id("B"), Id("new"));
        await api.DeleteComplexFormComponent((await Entry(api, "C")).Components.Single());
        await api.DeletePicture(Id("B"), Id("b1"), Id("picture"));
        await SyncDevice();

        (await SyncTwice()).Should().Be(Merged);
        await CrdtServices.GetRequiredService<DataModel>().RegenerateSnapshots();
        (await ShouldBeInSync()).Should().Be(Merged);
    }

    /// <summary>Somebody syncs late a second time, after the first part has gone along</summary>
    [Fact]
    public async Task ASecondDeviceIsEvenLater()
    {
        await using var other = MiniLcmApiFixture.Create(seedWs: false);
        await other.InitializeAsync();
        await other.DataModel.SyncWith(CrdtServices.GetRequiredService<DataModel>());
        await AddSense(_device.Api, "A", Sense("new", "example"));
        await AddSense(other.Api, "A", Sense("newer"));
        await Edit(other.Api, "A", e => e.Note["en"] = new RichString("typed", "en"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();
        await SyncDevice();
        await Sync();
        await Edit(FwData, "B", e => e.Note["en"] = new RichString("own", "en"));
        await Sync();
        await other.DataModel.SyncWith(CrdtServices.GetRequiredService<DataModel>());

        (await SyncTwice()).Should().Be("B(b1:eb:ea a2 new:example newer) C(c1) D(d1)");
        (await Entry(FwData, "B")).Note["en"].GetPlainText().Should().Contain("own").And.Contain("typed");
    }

    private async Task Add(string added)
    {
        var api = _device.Api;
        switch (added)
        {
            case "a meaning":
                await AddSense(api, "A", Sense("new", "example"));
                await AddPicture(api, "new", "picture");
                break;
            case "an example of the meaning that was merged": await AddExample("a1"); break;
            case "an example of the other meaning": await AddExample("a2"); break;
            case "a picture of the meaning that was merged": await AddPicture(api, "a1", "new"); break;
            case "a picture of the other meaning": await AddPicture(api, "a2", "new"); break;
            case "a component": await Component(api, "A", "C"); break;
            case "a complex form": await Component(api, "C", "A"); break;
            case "a complex form of the meaning that was merged": await Component(api, "C", "A", "a1"); break;
            case "a variant": await VariantLink(api, "C", "A"); break;
            case "a variant of the meaning that was merged": await VariantLink(api, "C", "A", "a1"); break;
            case "a word that it is a variant of": await VariantLink(api, "A", "C"); break;
            default: throw new ArgumentException(added);
        }

        Task AddExample(string sense) => api.CreateExampleSentence(Id("A"), Id(sense), new() { Id = New("new"), Sentence = { { "en", new("new", "en") } } });
    }
}
