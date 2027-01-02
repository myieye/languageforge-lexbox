using MiniLcm.Exceptions;
using MiniLcm.SyncHelpers;

namespace MiniLcm.Tests;

public abstract class SenseTestsBase : MiniLcmTestBase
{
    private static readonly Guid _entryId = Guid.NewGuid();
    private static readonly Guid _senseId = Guid.NewGuid();
    private static readonly Guid _nounPosId = Guid.NewGuid();

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var nounPos = new PartOfSpeech() { Id = _nounPosId, Name = { { "en", "Noun" } } };
        await Api.CreatePartOfSpeech(nounPos);
        await Api.CreateEntry(new Entry()
        {
            Id = _entryId,
            LexemeForm = { { "en", "new-lexeme-form" } },
            Senses = [new()
            {
                Id = _senseId,
                Gloss = { { "en", "new-sense-gloss" } },
                PartOfSpeech = nounPos,
                PartOfSpeechId = _nounPosId,
            }]
        });
    }

    [Fact]
    public async Task Get_MissingSense_ReturnsNull()
    {
        var sense = await Api.GetSense(_entryId, Guid.NewGuid());
        sense.Should().BeNull();
    }

    [Fact]
    public async Task Get_ExistingSense_ReturnsSense()
    {
        var sense = await Api.GetSense(_entryId, _senseId);
        sense.Should().NotBeNull();
        sense.Gloss["en"].Should().Be("new-sense-gloss");
        sense.PartOfSpeech.Should().NotBeNull();
        sense.PartOfSpeech.Name["en"].Should().Be("Noun");
        sense.PartOfSpeech.Id.Should().Be(_nounPosId);
        sense.PartOfSpeechId.Should().Be(_nounPosId);
    }

    [Fact]
    public async Task ParentSense_CantBeWritten()
    {
        // FieldWorks owns the tree of senses
        var created = await Api.CreateSense(_entryId, new Sense { Gloss = { { "en", "new" } }, ParentSenseId = _senseId });
        created.ParentSenseId.Should().BeNull();

        var before = (await Api.GetEntry(_entryId))!;
        var after = before.Copy();
        after.Senses.Single(s => s.Id == created.Id).ParentSenseId = _senseId;
        after.Senses.Add(new Sense { Id = Guid.NewGuid(), EntryId = _entryId, Gloss = { { "en", "another" } }, ParentSenseId = _senseId });
        var updated = await Api.UpdateEntry(before, after);
        updated.Senses.Should().HaveCount(3).And.OnlyContain(s => s.ParentSenseId == null);

        var update = () => Api.UpdateSense(_entryId, created.Id, new UpdateObjectInput<Sense>().Set(s => s.ParentSenseId, _senseId));
        await update.Should().ThrowAsync<FluentValidation.ValidationException>();
        (await Api.GetSense(_entryId, created.Id))!.ParentSenseId.Should().BeNull();
    }

    /// <summary>
    /// Sync recreates a deleted sense through SubmitCreateSense when Chorus brings it back in a merge.
    /// </summary>
    [Fact]
    public async Task RecreateDeletedSense()
    {
        var initial = await Api.GetSense(_entryId, _senseId);
        initial.Should().NotBeNull();

        await Api.DeleteSense(_entryId, _senseId);
        var deleted = await Api.GetSense(_entryId, _senseId);
        deleted.Should().BeNull();

        await Api.SubmitCreateSense(_entryId, initial);
        var recreated = await Api.GetSense(_entryId, _senseId);
        recreated.Should().NotBeNull();
        recreated.Should().BeEquivalentTo(initial);
    }

    [Fact]
    public async Task CreateSense_RejectsIdInUse()
    {
        var initial = await Api.GetSense(_entryId, _senseId);

        var act = () => Api.CreateSense(_entryId, new Sense { Id = _senseId, Gloss = { { "en", "new" } } });

        await act.Should().ThrowAsync<DuplicateObjectException>();
        (await Api.GetSense(_entryId, _senseId)).Should().BeEquivalentTo(initial);
    }

    [Fact]
    public async Task CreateSense_RejectsExampleSentenceIdInUse()
    {
        var example = await Api.CreateExampleSentence(_entryId, _senseId,
            new ExampleSentence { Sentence = { { "en", new RichString("existing", "en") } } });
        var newSenseId = Guid.NewGuid();

        var act = () => Api.CreateSense(_entryId, new Sense { Id = newSenseId, ExampleSentences = [new ExampleSentence { Id = example.Id }] });

        await act.Should().ThrowAsync<DuplicateObjectException>();
        (await Api.GetSense(_entryId, newSenseId)).Should().BeNull();
        (await Api.GetExampleSentence(_entryId, _senseId, example.Id)).Should().BeEquivalentTo(example);
    }

    [Fact]
    public async Task MoveSense_ReordersWithinTheSameEntry()
    {
        var second = await Api.CreateSense(_entryId, new() { Id = Guid.NewGuid(), Gloss = { { "en", "second" } } });

        await Api.MoveSense(_entryId, second.Id, new BetweenPosition(null, _senseId));

        var entry = await Api.GetEntry(_entryId);
        entry.Should().NotBeNull();
        entry.Senses.Select(s => s.Id).Should().Equal([second.Id, _senseId]);
    }

    [Theory]
    [InlineData(MoveKind.Reorder, 0)]
    [InlineData(MoveKind.Reorder, 1)]
    [InlineData(MoveKind.Reparent, 0)]
    [InlineData(MoveKind.Reparent, 1)]
    public async Task MoveSense_ToItsOwnEntryWithoutNeighbours_KeepsItOnce(MoveKind kind, int index)
    {
        var second = await Api.CreateSense(_entryId, new Sense { Gloss = { { "en", "second" } } });
        Guid[] senseIds = [_senseId, second.Id];

        await Api.MoveSense(_entryId, senseIds[index], new BetweenPosition(null, null), kind);

        (await Api.GetEntry(_entryId))!.Senses.Select(s => s.Id).Should().BeEquivalentTo(senseIds);
        await Api.DeleteSense(_entryId, senseIds[index]);
        (await Api.GetEntry(_entryId))!.Senses.Select(s => s.Id).Should().Equal(senseIds[1 - index]);
    }

    [Fact]
    public async Task MoveSense_WrongEntry_Throws()
    {
        var otherEntry = await Api.CreateEntry(new() { LexemeForm = { { "en", "other" } } });

        var act = () => Api.MoveSense(otherEntry.Id, _senseId, new BetweenPosition(null, null));
        await act.Should().ThrowAsync<ParentMismatchException>()
            .WithMessage($"*Sense {_senseId}*{otherEntry.Id}*");

        // a plain move must never re-parent
        var sense = await Api.GetSense(_entryId, _senseId);
        sense.Should().NotBeNull();
    }

    [Fact]
    public async Task MoveSense_Reparent_ReparentsToDifferentEntry()
    {
        var sourceEntry = await Api.CreateEntry(new() { LexemeForm = { { "en", "source" } } });
        var destEntry = await Api.CreateEntry(new() { LexemeForm = { { "en", "dest" } } });
        var sense = await Api.CreateSense(sourceEntry.Id, new() { Id = Guid.NewGuid(), Gloss = { { "en", "moving" } } });

        await Api.MoveSense(destEntry.Id, sense.Id, new BetweenPosition(null, null), MoveKind.Reparent);

        var senseAfter = await Api.GetSense(destEntry.Id, sense.Id);
        senseAfter.Should().NotBeNull();
        senseAfter.EntryId.Should().Be(destEntry.Id);

        var act = () => Api.GetSense(sourceEntry.Id, sense.Id);
        await act.Should().ThrowAsync<ParentMismatchException>();

        var sourceAfter = await Api.GetEntry(sourceEntry.Id);
        sourceAfter.Should().NotBeNull();
        sourceAfter.Senses.Should().BeEmpty();

        var destAfter = await Api.GetEntry(destEntry.Id);
        destAfter.Should().NotBeNull();
        destAfter.Senses.Should().ContainSingle(s => s.Id == sense.Id);
    }
}
