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

    /// <summary>What somebody wrote arrives with the merge, after it, or was even written after it</summary>
    public enum When { WithTheMerge, AfterIt, WrittenAfterIt }

    public static TheoryData<When, string, string> Cases()
    {
        var cases = new TheoryData<When, string, string>();
        foreach (var when in Enum.GetValues<When>())
        {
            cases.Add(when, "a meaning", "B(b1:eb:ea a2 new:example+picture) C(c1) D(d1)");
            cases.Add(when, "an example of the meaning that was merged", "B(b1:eb:ea:new a2) C(c1) D(d1)");
            cases.Add(when, "an example of the other meaning", "B(b1:eb:ea a2:new) C(c1) D(d1)");
            cases.Add(when, "a picture of the meaning that was merged", "B(b1:eb:ea+new a2) C(c1) D(d1)");
            cases.Add(when, "a picture of the other meaning", "B(b1:eb:ea a2+new) C(c1) D(d1)");
            cases.Add(when, "a component", Merged + " B>C");
            cases.Add(when, "a complex form", Merged + " C>B");
            cases.Add(when, "a complex form of the meaning that was merged", Merged + " C>b1");
            cases.Add(when, "a variant", Merged + " C~B");
            cases.Add(when, "a variant of the meaning that was merged", Merged + " C~b1");
            cases.Add(when, "a word that it is a variant of", Merged + " B~C");
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task GoesIntoTheRemainingWord(When when, string added, string expected)
    {
        await WhileMerged(when, () => Add(added));
        await SyncDevice();
        await Sync();

        (await Show(Crdt)).Should().Be(expected);
        (await Show(FwData)).Should().Be(expected);
        if (!expected.Contains('+')) await NextSyncShouldDoNothing(); // a picture's file isn't there
        await SyncDevice();
        (await Show(_device.Api)).Should().Be(expected);
    }

    [Theory]
    [InlineData(When.WithTheMerge, false)]
    [InlineData(When.WithTheMerge, true)]
    [InlineData(When.AfterIt, false)]
    [InlineData(When.AfterIt, true)]
    [InlineData(When.WrittenAfterIt, false)]
    [InlineData(When.WrittenAfterIt, true)]
    public async Task ATextGoesIntoTheRemainingWord(When when, bool ofTheMeaning)
    {
        await WhileMerged(when, () => Edit(_device.Api, "A", e =>
        {
            if (ofTheMeaning) e.Senses[0].Definition["en"] = new RichString("typed", "en");
            else e.Note["en"] = new RichString("typed", "en");
        }));
        await SyncDevice();

        (await SyncTwice()).Should().Be(Merged);
        var entry = await Entry(FwData, "B");
        (ofTheMeaning ? entry.Senses[0].Definition : entry.Note)["en"].GetPlainText().Should().Be("typed");
    }

    [Fact]
    public async Task LateMeaningsAndExamplesKeepTheirOrder()
    {
        // The ids are in the other order
        foreach (var name in new[] { "z3", "z2", "z1", "y3", "y2", "y1" }) New(name);
        foreach (var name in new[] { "y1", "y2", "y3" }) await _device.Api.CreateSense(Id("A"), new() { Id = Id(name), Gloss = { { "en", name } } });
        foreach (var name in new[] { "z1", "z2", "z3" })
            await _device.Api.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = Id(name), Sentence = { { "en", new(name, "en") } } });
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be("B(b1:eb:ea:z1:z2:z3 a2 y1 y2 y3) C(c1) D(d1)");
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

    /// <summary>Somebody in FW Lite deletes the word itself, and doesn't know that it was merged. What they or others had added goes with it, as always</summary>
    [Theory]
    [InlineData("A", false)]
    [InlineData("A", true)]
    [InlineData("a1", false)]
    [InlineData("a1", true)]
    public async Task WhatSomebodyDeletesWithIt_StaysDeleted(string deleted, bool isLate)
    {
        if (deleted == "A") await AddSense(_device.Api, "A", Sense("new", "example"));
        await _device.Api.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("new example"), Sentence = { { "en", new("new", "en") } } });
        await Component(_device.Api, "C", "A", "a1");
        await Edit(_device.Api, "A", e => e.Senses[0].Definition["en"] = new RichString("typed", "en"));
        if (deleted == "A") await _device.Api.DeleteEntry(Id("A"));
        else await _device.Api.DeleteSense(Id("A"), Id("a1"));
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (isLate) await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be(Merged);
        (await Entry(FwData, "B")).Senses[0].Definition.Should().BeEmpty();
    }

    /// <summary>Somebody misses the word and restores it. From then on it is a word of its own, and is deleted like any other</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterTheMergedWordWasRestored_ItCanBeDeleted(bool inFieldWorks)
    {
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();
        await CrdtServices.GetRequiredService<EntryRestoreService>().RestoreEntry(Id("A"));
        await Sync();
        await AddSense(Crdt, "A", Sense("new", "example"));
        await Component(Crdt, "C", "A");
        await Edit(Crdt, "A", e => e.Note["en"] = new RichString("typed", "en"));
        await Sync();
        var before = (await Show(FwData)).Split(' ').SkipWhile(part => !part.StartsWith("B(")).ToArray();

        await ((IMiniLcmApi)(inFieldWorks ? FwData : Crdt)).DeleteEntry(Id("A"));

        (await SyncTwice()).Should().Be(string.Join(' ', before[..^1]));
        (await Entry(FwData, "B")).Note.Should().BeEmpty();
    }

    /// <summary>Somebody adds something and deletes only that again, also late</summary>
    [Fact]
    public async Task WhatSomebodyAddedAndDeleted_StaysDeleted()
    {
        await AddSense(_device.Api, "A", Sense("new", "example"));
        await _device.Api.CreateExampleSentence(Id("A"), Id("a1"), new() { Id = New("new example"), Sentence = { { "en", new("new", "en") } } });
        await Component(_device.Api, "C", "A");
        await _device.Api.DeleteSense(Id("A"), Id("new"));
        await _device.Api.DeleteExampleSentence(Id("A"), Id("a1"), Id("new example"));
        await _device.Api.DeleteComplexFormComponent((await Entry(_device.Api, "C")).Components.Single());
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be(Merged);
    }

    /// <summary>Two people made the same link, so only one of the two counted. It was deleted before the merge</summary>
    [Fact]
    public async Task ALinkThatWasDeletedLongAgo_DoesntComeBack()
    {
        await Component(_device.Api, "C", "A");
        await Component(Crdt, "C", "A");
        await SyncDevice();
        await Sync();
        await Crdt.DeleteComplexFormComponent((await Entry(Crdt, "C")).Components.Single());
        await Sync();
        MergeInFieldWorks("A", "B", ("a1", "b1"));

        (await SyncTwice()).Should().Be(Merged);
    }

    /// <summary>FW Lite already has what would be a loop then</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkThatWouldCloseALoop_IsLeftOut(bool isLate)
    {
        await Component(_device.Api, "C", "A");
        await Component(FwData, "B", "C");
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (isLate) await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be(Merged + " B>C");
    }

    /// <summary>
    /// The server's folder comes from a backup, and the rest from Lexbox again. Either with the record from before the late parts went along,
    /// or from before the merge, which the sync then finds a second time. Nothing is there twice, and what was deleted since doesn't come back
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task WhenTheServerHasAnOldBackup_NothingIsThereTwice(bool isFromBeforeTheMerge, bool deletesIt)
    {
        await AddSense(_device.Api, "A", Sense("new", "example"));
        await Component(_device.Api, "C", "A");
        await AddPicture(_device.Api, "a1", "picture");
        await Edit(_device.Api, "A", e => e.Note["en"] = new RichString("typed", "en"));
        var snapshot = await SavedSnapshot();
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        var record = await Crdt.MergesOfFieldWorks.Load();
        await Sync();
        if (!isFromBeforeTheMerge) (snapshot, record) = (await SavedSnapshot(), await Crdt.MergesOfFieldWorks.Load());
        await SyncDevice();
        await Sync();
        if (deletesIt)
        {
            await Crdt.DeleteSense(Id("B"), Id("new"));
            await Crdt.DeletePicture(Id("B"), Id("b1"), Id("picture"));
            await Crdt.DeleteComplexFormComponent((await Entry(Crdt, "C")).Components.Single());
            await Edit(Crdt, "B", e => e.Note.Remove("en"));
            await Sync();
        }
        await Crdt.MergesOfFieldWorks.Save(record);

        using (StampFieldWorks()) await Fixture.SyncService.Sync(Crdt, FwData, snapshot);
        await Fixture.RegenerateAndGetSnapshot();

        (await Show(FwData)).Should().Be(deletesIt ? Merged : "B(b1:eb:ea+picture a2 new:example) C(c1) D(d1) C>B");
        (await Entry(FwData, "B")).Note.Values.Select(text => text.GetPlainText()).Should().Equal(deletesIt ? [] : ["typed"]);
        (await Show(Crdt)).Should().Be(await Show(FwData));
    }

    [Fact]
    public async Task APartOfSpeechThatIsGone_DoesntStopTheSync()
    {
        var partOfSpeech = new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "verb" } } };
        await Crdt.CreatePartOfSpeech(partOfSpeech);
        await Sync();
        await SyncDevice();
        var sense = Sense("new", "example");
        sense.PartOfSpeechId = partOfSpeech.Id;
        await AddSense(_device.Api, "A", sense);
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        await FwData.DeletePartOfSpeech(partOfSpeech.Id);
        await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be("B(b1:eb:ea a2 new:example) C(c1) D(d1)");
    }

    /// <summary>
    /// FieldWorks leaves no record of a merge. This is what becomes of a late meaning when somebody moved all meanings by hand and deleted the word:
    /// only when the other word has its form too, or had it before, that counts as a merge. Without this, it would be deleted each time
    /// </summary>
    [Theory]
    [InlineData("moves all meanings", "B(b1:eb a1:ea a2) C(c1) D(d1)")]
    [InlineData("moves all meanings to a word with the same form", "B(b1:eb a1:ea a2 new:example) C(c1) D(d1)")]
    [InlineData("moves one meaning to a word with the same form, and deletes the other with the word", "B(b1:eb a1:ea) C(c1) D(d1)")]
    [InlineData("moves the meanings to two words", "B(b1:eb a1:ea) C(c1 a2) D(d1)")]
    public async Task WhatLooksLikeAMerge(string fieldWorks, string expected)
    {
        await AddSense(_device.Api, "A", Sense("new", "example"));
        if (fieldWorks.Contains("same form"))
        {
            await Edit(FwData, "B", e => e.LexemeForm["en"] = "A");
            await Sync();
        }
        await FwData.MoveSense(Id("B"), Id("a1"), new(Id("b1"), null), MoveKind.Reparent);
        if (fieldWorks.Contains("all meanings")) await FwData.MoveSense(Id("B"), Id("a2"), new(Id("a1"), null), MoveKind.Reparent);
        if (fieldWorks.Contains("two words")) await FwData.MoveSense(Id("C"), Id("a2"), new(Id("c1"), null), MoveKind.Reparent);
        await FwData.DeleteEntry(Id("A"));
        await Sync();
        await SyncDevice();

        (await SyncTwice()).Should().Be(expected);
    }

    /// <summary>Somebody else had edited it in FieldWorks, and Send/Receive kept it for them</summary>
    [Fact]
    public async Task WhenTheMergedWordComesBackInFieldWorks_TheLateMeaningIsInIt()
    {
        await AddSense(_device.Api, "A", Sense("new", "example"));
        MergeInFieldWorks("A", "B");
        await Sync();
        await FwData.CreateEntry(new() { Id = Id("A"), LexemeForm = { { "en", "A" } } });
        await SyncDevice();

        (await SyncTwice()).Should().Be("A(new:example) B(b1:eb a1:ea a2) C(c1) D(d1)");
    }

    private async Task WhileMerged(When when, Func<Task> write)
    {
        if (when != When.WrittenAfterIt) await write();
        MergeInFieldWorks("A", "B", ("a1", "b1"));
        if (when != When.WithTheMerge) await Sync();
        if (when == When.WrittenAfterIt) await write();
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
