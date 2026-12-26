using System.Text.Json;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.Fixtures;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Tests.MiniLcmTests;

[Collection(ProjectLoaderFixture.Name)]
public class ReversalEntryTests(ProjectLoaderFixture fixture) : MiniLcmTestBase
{
    private LcmCache Cache => ((FwDataMiniLcmApi)BaseApi).Cache;

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(fixture.NewProjectApi("reversal-entry-test", "en", "en"));
    }

    private void Edit(Action action)
    {
        UndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW("test", "undo test", Cache.ServiceLocator.ActionHandler, action);
    }

    private IReversalIndex NewIndex(string? writingSystem)
    {
        IReversalIndex index = null!;
        Edit(() =>
        {
            index = Cache.ServiceLocator.GetInstance<IReversalIndexFactory>().Create();
            Cache.LangProject.LexDbOA.ReversalIndexesOC.Add(index);
            if (writingSystem is not null) index.WritingSystem = writingSystem;
        });
        return index;
    }

    private IReversalIndexEntry NewReversalEntry(IReversalIndex index, string? form, params ILexSense[] senses)
    {
        return NewReversalEntry(index.EntriesOC.Add, form, senses);
    }

    private IReversalIndexEntry NewSubentry(IReversalIndexEntry parent, string? form, params ILexSense[] senses)
    {
        return NewReversalEntry(parent.SubentriesOS.Add, form, senses);
    }

    private IReversalIndexEntry NewReversalEntry(Action<IReversalIndexEntry> addToOwner, string? form, ILexSense[] senses)
    {
        IReversalIndexEntry entry = null!;
        Edit(() =>
        {
            entry = Cache.ServiceLocator.GetInstance<IReversalIndexEntryFactory>().Create();
            addToOwner(entry);
            if (form is not null) entry.ReversalForm.set_String(Cache.DefaultAnalWs, form);
            foreach (var sense in senses) entry.SensesRS.Add(sense);
        });
        return entry;
    }

    private async Task<ILexSense> NewSense(string gloss)
    {
        var entry = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", gloss } },
            Senses = [new Sense { Gloss = { { "en", gloss } } }]
        });
        return Cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(entry.Senses[0].Id);
    }

    [Fact]
    public async Task ReadsEveryField()
    {
        var a = await NewSense("a");
        var b = await NewSense("b");
        var index = NewIndex("es");
        var parent = NewReversalEntry(index, "fruit");
        var entry = NewSubentry(parent, "apple", b, a);
        var posId = Guid.NewGuid();
        Edit(() =>
        {
            entry.ReversalForm.set_String(Cache.WritingSystemFactory.GetWsFromStr("es"), "manzana");
            index.PartsOfSpeechOA ??= Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().Create();
            entry.PartOfSpeechRA = Cache.ServiceLocator.GetInstance<IPartOfSpeechFactory>().Create(posId, index.PartsOfSpeechOA);
        });

        var actual = await Api.GetReversalEntry(entry.Guid);

        actual.Should().BeEquivalentTo(new ReversalEntry
        {
            Id = entry.Guid,
            WritingSystem = "es",
            ParentId = parent.Guid,
            Order = 1,
            Form = { { "en", "apple" }, { "es", "manzana" } },
            PartOfSpeechId = posId,
            SenseIds = [b.Guid, a.Guid]
        }, options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task AnEmptyEntryIsReturned()
    {
        var empty = NewReversalEntry(NewIndex("es"), form: null);

        (await Api.GetReversalEntries().ToArrayAsync()).Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ReversalEntry { Id = empty.Guid, WritingSystem = "es" });
    }

    [Fact]
    public async Task EntriesWithTheSameFormStaySeparate()
    {
        var index = NewIndex("es");
        var first = NewReversalEntry(index, "fruit");
        var second = NewReversalEntry(index, "fruit");

        (await Api.GetReversalEntries().ToArrayAsync()).Select(e => e.Id).Should().BeEquivalentTo([first.Guid, second.Guid]);
    }

    [Fact]
    public async Task SubentriesFollowTheirParentInStoredOrder()
    {
        var index = NewIndex("es");
        var fruit = NewReversalEntry(index, "fruit");
        var pear = NewSubentry(fruit, "pear");
        var apple = NewSubentry(fruit, "apple");
        var redApple = NewSubentry(apple, "red apple");
        var fig = NewSubentry(fruit, "fig");

        var entries = await Api.GetReversalEntries("es").ToArrayAsync();

        entries.Select(e => (e.Id, e.ParentId)).Should().Equal(
            (fruit.Guid, null),
            (pear.Guid, fruit.Guid),
            (apple.Guid, fruit.Guid),
            (redApple.Guid, apple.Guid),
            (fig.Guid, fruit.Guid));
        entries.Select(e => e.Order).Should().Equal(0, 1, 2, 1, 3);
        entries.Should().OnlyContain(e => e.WritingSystem == "es");
    }

    [Fact]
    public async Task ReturnsTheIndexThatWasAskedFor()
    {
        var spanish = NewReversalEntry(NewIndex("es-MX"), "fruta");
        // LibLCM doesn't forbid a second index for the same writing system
        var moreSpanish = NewReversalEntry(NewIndex("es-MX"), "manzana");
        var french = NewReversalEntry(NewIndex("fr"), "fruit");

        (await Ids("es-MX")).Should().BeEquivalentTo([spanish.Guid, moreSpanish.Guid]);
        (await Ids("es-mx")).Should().BeEquivalentTo([spanish.Guid, moreSpanish.Guid]);
        (await Ids("fr")).Should().BeEquivalentTo([french.Guid]);
        (await Ids("de")).Should().BeEmpty();
        (await Ids(null)).Should().BeEquivalentTo([spanish.Guid, moreSpanish.Guid, french.Guid]);
        (await Api.GetReversalEntries().ToArrayAsync()).Select(e => (e.Id, e.WritingSystem.Code))
            .Should().BeEquivalentTo([(spanish.Guid, "es-MX"), (moreSpanish.Guid, "es-MX"), (french.Guid, "fr")]);

        async Task<Guid[]> Ids(WritingSystemId? writingSystem) =>
            await Api.GetReversalEntries(writingSystem).Select(e => e.Id).ToArrayAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a code!")]
    public async Task AnIndexWithoutAValidWritingSystemDoesNotBlockTheOthers(string? damagedCode)
    {
        var unread = NewReversalEntry(NewIndex(damagedCode), "unreachable");
        var unreadSubentry = NewSubentry(unread, "unreachable too");
        var french = NewReversalEntry(NewIndex("fr"), "fruit");

        (await Api.GetReversalEntries("fr").ToArrayAsync()).Should().ContainSingle().Which.Id.Should().Be(french.Guid);
        (await Api.GetReversalEntries().ToArrayAsync()).Should().ContainSingle().Which.Id.Should().Be(french.Guid);

        // otherwise skipping the index would look to a sync like its entries were deleted
        ((FwDataMiniLcmApi)BaseApi).ReadReversalEntries().UnreadIds.Should().BeEquivalentTo([unread.Guid, unreadSubentry.Guid]);
    }

    [Fact]
    public async Task WritingIsNotSupported()
    {
        var entry = NewReversalEntry(NewIndex("es"), "fruit");
        var read = (await Api.GetReversalEntry(entry.Guid))!;

        await ShouldNotBeSupported(() => Api.CreateReversalEntries([read]));
        await ShouldNotBeSupported(() => Api.UpdateReversalEntries([(read, read with { PartOfSpeechId = Guid.NewGuid() })]));
        await ShouldNotBeSupported(() => Api.DeleteReversalEntries([read.Id]));

        static async Task ShouldNotBeSupported(Func<Task> write) =>
            await write.Should().ThrowAsync<NotSupportedException>().WithMessage("Reversal entries*");
    }

    [Fact]
    public async Task APartOfSpeechFromTheMainListIsKept()
    {
        var partOfSpeech = await Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "noun" } } });
        var entry = NewReversalEntry(NewIndex("es"), "fruit");
        Edit(() => entry.PartOfSpeechRA = Cache.ServiceLocator.GetInstance<IPartOfSpeechRepository>().GetObject(partOfSpeech.Id));

        (await Api.GetReversalEntry(entry.Guid))!.PartOfSpeechId.Should().Be(partOfSpeech.Id);
    }

    [Fact]
    public async Task AfterASenseMerge_TheSurvivorIsListedOnce()
    {
        var survivor = await NewSense("survivor");
        var merged = await NewSense("merged");
        var shared = NewReversalEntry(NewIndex("es"), "shared", survivor, merged);
        Edit(() => survivor.MergeObject(merged, true));
        shared.SensesRS.Should().Equal([survivor, survivor], "otherwise this test doesn't cover the duplicate");

        (await Api.GetReversalEntry(shared.Guid))!.SenseIds.Should().Equal(survivor.Guid);
        (await Api.GetReversalEntriesForSense(survivor.Guid).ToArrayAsync()).Should().ContainSingle().Which.Id.Should().Be(shared.Guid);
    }

    [Fact]
    public async Task ReversalEntriesForSense_FindsSubentriesAndEveryIndex()
    {
        var a = await NewSense("a");
        var b = await NewSense("b");
        var spanish = NewIndex("es");
        var parent = NewReversalEntry(spanish, "fruit", b);
        var subentry = NewSubentry(parent, "apple", a);
        var withoutForm = NewReversalEntry(NewIndex("fr"), form: null, b, a);

        var entries = await Api.GetReversalEntriesForSense(a.Guid).ToArrayAsync();

        entries.Should().BeEquivalentTo([
            await Api.GetReversalEntry(subentry.Guid),
            await Api.GetReversalEntry(withoutForm.Guid)
        ]);
    }

    [Fact]
    public async Task ReversalEntriesForSense_FollowsLinksAndUnlinks()
    {
        var sense = await NewSense("a");
        var entry = NewReversalEntry(NewIndex("es"), "fruit");
        (await Api.GetReversalEntriesForSense(sense.Guid).ToArrayAsync()).Should().BeEmpty();

        Edit(() => entry.SensesRS.Add(sense));
        (await Api.GetReversalEntriesForSense(sense.Guid).ToArrayAsync()).Should().ContainSingle();

        Edit(() => entry.SensesRS.Remove(sense));
        (await Api.GetReversalEntriesForSense(sense.Guid).ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task ADeletedSenseLeavesTheEntry()
    {
        var sense = await NewSense("a");
        var other = await NewSense("b");
        var senseId = sense.Guid;
        var entry = NewReversalEntry(NewIndex("es"), "fruit", sense, other);

        await Api.DeleteSense(sense.Entry.Guid, senseId);

        (await Api.GetReversalEntry(entry.Guid))!.SenseIds.Should().Equal(other.Guid);
        (await Api.GetReversalEntriesForSense(senseId).ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task MissingIdsFindNothing()
    {
        (await Api.GetReversalEntry(Guid.NewGuid())).Should().BeNull();
        (await Api.GetReversalEntriesForSense(Guid.NewGuid()).ToArrayAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task SensesAndEntriesDontHoldTheirReversalEntries()
    {
        var sense = await NewSense("gloss");
        var reversalEntry = NewReversalEntry(NewIndex("es"), "reversal-form", sense);

        var entry = await Api.GetEntry(sense.Entry.Guid);

        entry!.Senses.Should().ContainSingle();
        var json = JsonSerializer.Serialize(entry);
        json.Should().Contain("gloss");
        json.Should().NotContain("reversal-form").And.NotContain(reversalEntry.Guid.ToString());
    }

    [Fact]
    public async Task ReadingDoesNotChangeTheProject()
    {
        var sense = await NewSense("a");
        NewReversalEntry(NewIndex("es"), "fruit", sense);
        var undoCount = Cache.ActionHandlerAccessor.UndoableSequenceCount;
        var indexCount = Cache.LangProject.LexDbOA.ReversalIndexesOC.Count;

        await Api.GetReversalEntries().ToArrayAsync();
        await Api.GetReversalEntries("de").ToArrayAsync();
        await Api.GetReversalEntriesForSense(sense.Guid).ToArrayAsync();

        Cache.ActionHandlerAccessor.UndoableSequenceCount.Should().Be(undoCount);
        Cache.LangProject.LexDbOA.ReversalIndexesOC.Should().HaveCount(indexCount);
    }
}
