using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using Moq;

namespace MiniLcm.Tests;

public class SyncContextTests
{
    private static Entry NewEntry(params Sense[] senses)
    {
        return new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "entry" } }, Senses = [.. senses] };
    }

    private static Sense NewSense()
    {
        return new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "gloss" } } };
    }

    private static Sense NewSense(params ExampleSentence[] examples)
    {
        return new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "gloss" } }, ExampleSentences = [.. examples] };
    }

    private static Sense NewSense(params Picture[] pictures)
    {
        return new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "gloss" } }, Pictures = [.. pictures] };
    }

    private static ExampleSentence NewExample(params Translation[] translations)
    {
        return new ExampleSentence
        {
            Id = Guid.NewGuid(),
            Sentence = { { "en", new RichString("example") } },
            Translations = [.. translations],
        };
    }

    private static Picture NewPicture()
    {
        return new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test") };
    }

    #region Move indexes

    [Fact]
    public void MovedInAndStillExists_TrackSenseReparentingAcrossEntries()
    {
        var moving = NewSense();
        var doomed = NewSense();
        var source = NewEntry(moving, doomed);
        var target = NewEntry();

        var sourceAfter = source.Copy();
        var movedSense = sourceAfter.Senses[0];
        sourceAfter.Senses.Clear();
        var targetAfter = target.Copy();
        targetAfter.Senses.Add(movedSense);

        var context = SyncContext.For([source, target], [sourceAfter, targetAfter]);

        context.ExistedBefore(movedSense).Should().NotBeNull().And.Subject.As<Sense>().Id.Should().Be(moving.Id);
        context.StillExists(moving).Should().BeTrue("it moved to the target entry rather than being deleted");
        context.StillExists(doomed).Should().BeFalse("it exists nowhere after");
        context.ExistedBefore(NewSense()).Should().BeNull("a genuinely new sense has no before-version");
    }

    [Fact]
    public void MovedInAndStillExists_TrackExampleReparentingBetweenSenses()
    {
        var example = NewExample();
        var doomed = NewExample();
        var sourceSense = NewSense(example, doomed);
        var targetSense = NewSense();
        var entry = NewEntry(sourceSense, targetSense);

        var after = entry.Copy();
        var movedExample = after.Senses[0].ExampleSentences[0];
        after.Senses[0].ExampleSentences.Clear();
        after.Senses[1].ExampleSentences.Add(movedExample);

        var context = SyncContext.For(entry, after);

        context.ExistedBefore(movedExample).Should().NotBeNull().And.Subject.As<ExampleSentence>().Id.Should().Be(example.Id);
        context.StillExists(example).Should().BeTrue();
        context.StillExists(doomed).Should().BeFalse("it exists nowhere after");
        context.ExistedBefore(NewExample()).Should().BeNull();
    }

    [Fact]
    public void PictureMovedOutOfDeletedSense_IsAMove()
    {
        // FLEx "Merge Sense into..."
        var picture = NewPicture();
        var mergedSense = NewSense(picture);
        var survivingSense = NewSense();
        var before = NewEntry(mergedSense, survivingSense);

        var after = before.Copy();
        after.Senses.RemoveAt(0);
        var movedPicture = picture.Copy();
        after.Senses[0].Pictures.Add(movedPicture);

        var context = SyncContext.For(before, after);
        context.ExistedBefore(movedPicture).Should().BeSameAs(mergedSense.Pictures[0]);
        context.StillExists(picture).Should().BeTrue();
        context.HasMovedInDescendants(after.Senses[0]).Should().BeTrue();
        context.WithoutMovedInDescendants(after.Senses[0]).Pictures.Should().BeEmpty();
    }

    [Fact]
    public void GenuinePictureCreateAndDelete_AreNotMoves()
    {
        var deleted = NewPicture();
        var before = NewEntry(NewSense(deleted), NewSense());
        var after = before.Copy();
        after.Senses[0].Pictures.Clear();
        var created = NewPicture();
        after.Senses[1].Pictures.Add(created);

        var context = SyncContext.For(before, after);
        context.ExistedBefore(created).Should().BeNull();
        context.StillExists(deleted).Should().BeFalse();
    }

    #endregion

    #region Stripping moved-in descendants out of a create payload

    [Fact]
    public void WithoutMovedInDescendants_Entry_DropsMovedInSensesAndExamples_KeepsNewOnes()
    {
        var movedInSense = NewSense();
        var movedInExample = NewExample();
        var newSenseHoldingAMovedInExample = NewSense(movedInExample);
        var newSenseWithNewExample = NewSense(NewExample());

        // before: the sense lives under some other entry, the example under some other sense
        var otherSense = NewSense(movedInExample.Copy());
        var otherEntry = NewEntry(movedInSense.Copy(), otherSense);
        var created = NewEntry(newSenseHoldingAMovedInExample, newSenseWithNewExample, movedInSense);

        // after: the moved items have left otherEntry, so each id lives in exactly one place
        var otherEntryAfter = otherEntry.Copy();
        otherEntryAfter.Senses.Clear();
        var context = SyncContext.For([otherEntry], [otherEntryAfter, created]);

        context.HasMovedInDescendants(created).Should().BeTrue();
        var payload = context.WithoutMovedInDescendants(created);

        // the moved-in sense is left out; the two genuinely new senses stay
        payload.Senses.Select(s => s.Id)
            .Should().Equal(newSenseHoldingAMovedInExample.Id, newSenseWithNewExample.Id);
        payload.Senses[0].ExampleSentences.Should().BeEmpty("the moved-in example is left out of the kept sense");
        payload.Senses[1].ExampleSentences.Should().ContainSingle("a genuinely new example stays in the payload");

        created.Senses.Should().HaveCount(3, "the strip returns a copy and does not mutate the original");
        created.Senses[0].ExampleSentences.Should().ContainSingle();
    }

    [Fact]
    public void WithoutMovedInDescendants_Sense_DropsMovedInExamples_KeepsNewOnes()
    {
        var movedInExample = NewExample();
        var newExample = NewExample();
        var sourceSense = NewSense(movedInExample.Copy());
        var before = NewEntry(sourceSense);

        var createdSense = NewSense(movedInExample, newExample);
        // after: the example has left sourceSense, so its id lives in exactly one place
        var sourceSenseAfter = sourceSense.Copy();
        sourceSenseAfter.ExampleSentences.Clear();
        var after = NewEntry(sourceSenseAfter, createdSense);

        var context = SyncContext.For([before], [after]);

        context.HasMovedInDescendants(createdSense).Should().BeTrue();
        var payload = context.WithoutMovedInDescendants(createdSense);

        payload.ExampleSentences.Select(e => e.Id).Should().Equal(newExample.Id);
        createdSense.ExampleSentences.Should().HaveCount(2, "the strip returns a copy");
    }

    [Fact]
    public void HasMovedInDescendants_IsFalse_WhenEverythingIsNew()
    {
        var newSense = NewSense(NewExample());
        var created = NewEntry(newSense);

        var context = SyncContext.For([NewEntry()], [NewEntry(), created]);

        context.HasMovedInDescendants(created).Should().BeFalse();
        context.HasMovedInDescendants(newSense).Should().BeFalse();
    }

    #endregion

    #region Deferred deletes

    [Fact]
    public async Task DeferredDeletes_DrainInOrder_IncludingADeleteThatQueuesAnother()
    {
        var order = new List<int>();
        var deferred = new DeferredDeletes();

        (await deferred.Defer(() => { order.Add(1); return Task.FromResult(1); }))
            .Should().Be(0, "deferring counts the change only when the queue is drained");
        await deferred.Defer(async () =>
        {
            order.Add(2);
            await deferred.Defer(() => { order.Add(3); return Task.FromResult(1); });
            return 1;
        });

        order.Should().BeEmpty("nothing runs until the drain");
        var changes = await deferred.DeleteAll();

        order.Should().Equal(1, 2, 3);
        changes.Should().Be(3);
    }

    [Fact]
    public async Task EntryContext_DefersDeletesUntilFlush()
    {
        var context = SyncContext.For([NewEntry()], [NewEntry()]);
        var deleted = false;

        (await context.HandleDelete(() => { deleted = true; return Task.FromResult(1); })).Should().Be(0);
        deleted.Should().BeFalse("deletes should be deferred");

        (await context.FlushDeletes()).Should().Be(1);
        deleted.Should().BeTrue();
    }

    [Fact]
    public async Task SenseContext_DoesNotDeferDeletes()
    {
        var sense = NewSense();
        var context = SyncContext.For(sense, sense);
        var deleted = false;

        (await context.HandleDelete(() => { deleted = true; return Task.FromResult(1); })).Should().Be(1);
        deleted.Should().BeTrue("deletes should not be deferred");

        (await context.FlushDeletes()).Should().Be(0);
    }

    #endregion

    #region Change count

    // FwHeadless sends nothing to FieldWorks when a sync counts 0 changes

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMoveWithAnEdit_CountsAsTwoChanges(bool intoNewSense)
    {
        var before = NewEntry(new Sense { Id = Guid.NewGuid(), ExampleSentences = [NewExample()], Pictures = [NewPicture()] }, NewSense());
        var after = before.Copy();
        var source = after.Senses[0];
        if (intoNewSense) after.Senses.Add(NewSense());
        var target = after.Senses[^1];

        target.ExampleSentences.Add(source.ExampleSentences[0]);
        source.ExampleSentences.Clear();
        target.ExampleSentences[0].Sentence["en"] = new RichString("edited");
        (await EntrySync.SyncFull(before, after, Mock.Of<IMiniLcmApi>())).Should().Be(intoNewSense ? 3 : 2);

        target.Pictures.Add(source.Pictures[0]);
        source.Pictures.Clear();
        target.Pictures[0].Caption["en"] = new RichString("edited");
        (await EntrySync.SyncFull(before, after, Mock.Of<IMiniLcmApi>())).Should().Be(intoNewSense ? 5 : 4);
    }

    #endregion

    #region Translations

    private static readonly Guid[] _repeatedIds =
    [
#pragma warning disable CS0618
        Translation.MissingTranslationId,
#pragma warning restore CS0618
        Guid.Empty,
        Guid.NewGuid()
    ];

    /// <summary>Old data can have the same id, or none, in many examples. Then each has its own translation</summary>
    [Fact]
    public async Task ATranslationIdThatIsInTwoExamples_IsRemovedFromOne()
    {
        foreach (var id in _repeatedIds)
        {
            var (first, second) = (NewExample(NewTranslation(id)), NewExample(NewTranslation(id)));
            var before = NewEntry(NewSense(first, second));
            var after = before.Copy();
            after.Senses[0].ExampleSentences[0].Translations.Clear();
            var api = new Mock<IMiniLcmApi>(MockBehavior.Strict);
            api.Setup(a => a.RemoveTranslation(before.Id, before.Senses[0].Id, first.Id, id)).Returns(Task.CompletedTask);

            (await EntrySync.SyncFull(before, after, api.Object)).Should().Be(1);

            api.Verify(a => a.RemoveTranslation(before.Id, before.Senses[0].Id, first.Id, id), Times.Once);
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public async Task AMovedTranslation_IsAddedBeforeItIsRemoved(int from, int to)
    {
        var translation = NewTranslation(Guid.NewGuid());
        var before = NewEntry(NewSense(NewExample(), NewExample()));
        var (entryId, senseId) = (before.Id, before.Senses[0].Id);
        var examples = before.Senses[0].ExampleSentences;
        var after = before.Copy();
        examples[from].Translations.Add(translation);
        after.Senses[0].ExampleSentences[to].Translations.Add(translation.Copy());
        List<string> calls = [];
        var api = new Mock<IMiniLcmApi>(MockBehavior.Strict);
        api.Setup(a => a.AddTranslation(entryId, senseId, examples[to].Id, It.Is<Translation>(t => t.Id == translation.Id))).Callback(() => calls.Add("add")).Returns(Task.CompletedTask);
        api.Setup(a => a.RemoveTranslation(entryId, senseId, examples[from].Id, translation.Id)).Callback(() => calls.Add("remove")).Returns(Task.CompletedTask);

        await EntrySync.SyncFull(before, after, api.Object);

        calls.Should().Equal("add", "remove");
    }

    private static Translation NewTranslation(Guid id) => new() { Id = id, Text = { { "en", new RichString("translation", "en") } } };

    #endregion
}
