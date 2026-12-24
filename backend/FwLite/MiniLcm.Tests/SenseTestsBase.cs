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

    /// <summary>
    /// Tests that a deleted sense can be recreated.
    /// This is necessary if Chorus recreates a sense due to a merge conflict.
    /// </summary>
    [Fact]
    public async Task RecreateDeletedSense()
    {
        var initial = await Api.GetSense(_entryId, _senseId);
        initial.Should().NotBeNull();

        await Api.DeleteSense(_entryId, _senseId);
        var deleted = await Api.GetSense(_entryId, _senseId);
        deleted.Should().BeNull();

        var recreated = await Api.CreateSense(_entryId, initial);
        recreated.Should().NotBeNull();
        recreated.Should().BeEquivalentTo(initial);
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

    /// <summary>A link shows its sense's place and part of speech, which it reads from the entry: they aren't on the link.</summary>
    [Fact]
    public async Task ASenseLinkFollowsItsSenseWhenOthersMoveOrGo()
    {
        var verb = await Api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { { "en", "Verb" } } });
        var second = await Api.CreateSense(_entryId, new() { Id = Guid.NewGuid(), Gloss = { { "en", "second" } }, PartOfSpeechId = verb.Id });
        var linked = await Api.CreateSense(_entryId, new() { Id = Guid.NewGuid(), Gloss = { { "en", "linked" } }, PartOfSpeechId = verb.Id });
        var complexForm = await Api.CreateEntry(new() { LexemeForm = { { "en", "complex-form" } } });
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, (await Api.GetEntry(_entryId))!, linked.Id));
        var linkBefore = (await Api.GetEntry(complexForm.Id))!.Components.Single();

        (await LinkedSense()).Should().Be((2, "Verb"));

        await Api.MoveSense(_entryId, linked.Id, new BetweenPosition(null, _senseId));
        (await LinkedSense()).Should().Be((0, "Verb"));

        await Api.MoveSense(_entryId, linked.Id, new BetweenPosition(second.Id, null));
        await Api.DeleteSense(_entryId, _senseId);
        var sense = (await Api.GetSense(_entryId, linked.Id))!;
        var changed = sense.Copy();
        changed.PartOfSpeechId = _nounPosId;
        await Api.UpdateSense(_entryId, sense, changed);
        (await LinkedSense()).Should().Be((1, "Noun"));

        (await Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle().Which.Should().BeEquivalentTo(linkBefore,
            options => options.Excluding(c => c.Id).Excluding(c => c.MaybeId));

        async Task<(int Index, string? PartOfSpeech)> LinkedSense()
        {
            var link = (await Api.GetEntry(complexForm.Id))!.Components.Single();
            var entry = (await Api.GetEntriesByIds([link.ComponentEntryId])).Single();
            var index = entry.Senses.FindIndex(s => s.Id == link.ComponentSenseId);
            return (index, entry.Senses[index].PartOfSpeech?.Name["en"]);
        }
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
