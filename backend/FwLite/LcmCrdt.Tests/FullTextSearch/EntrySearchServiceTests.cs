using LcmCrdt.Changes;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.FullTextSearch;
using LcmCrdt.Tests.Utils;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Tests.AutoFakerHelpers;
using Soenneker.Utils.AutoBogus;

namespace LcmCrdt.Tests.FullTextSearch;

public class EntrySearchServiceTests : IAsyncLifetime
{
    private readonly MiniLcmApiFixture fixture = new();

    private static readonly AutoFaker Faker = new(AutoFakerDefault.Config);

    private readonly Entry _entry = Faker.Generate<Entry>();
    private EntrySearchService _service = null!;
    private LcmCrdtDbContext _context = null!;

    public async Task InitializeAsync()
    {
        await fixture.InitializeAsync();
        await fixture.Api.CreateWritingSystem(new WritingSystem()
        {
            Id = Guid.NewGuid(),
            WsId = "fr",
            Name = "French",
            Abbreviation = "fr",
            Font = "Arial",
            Exemplars = ["a", "b"],
            Type = WritingSystemType.Vernacular
        });
        await fixture.Api.CreateWritingSystem(new WritingSystem()
        {
            Id = Guid.NewGuid(),
            WsId = "es",
            Name = "Spanish",
            Abbreviation = "es",
            Font = "Arial",
            Exemplars = ["a", "b"],
            Type = WritingSystemType.Analysis
        });
        _context = await fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        _service = fixture.GetService<EntrySearchServiceFactory>().CreateSearchService(_context);
    }

    [Fact]
    public async Task CanUpdateAnEntrySearchRecord()
    {
        await _service.UpdateEntrySearchTable(_entry);
        var result = await _service.EntrySearchRecords.AsAsyncEnumerable().ToArrayAsync();
        result.Should().Contain(e => e.Id == _entry.Id);
    }

    [Fact]
    public async Task CanUpdateAnExistingEntrySearchRecord()
    {
        var entry = new Entry() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "initial" } };
        await _service.UpdateEntrySearchTable(entry);
        var updated = entry.Copy();
        updated.LexemeForm["en"] = "updated";
        await _service.UpdateEntrySearchTable(updated);
        var result = await _service.EntrySearchRecords
            .AsAsyncEnumerable()
            .SingleOrDefaultAsync(e => e.Id == entry.Id);
        result.Should().NotBeNull();
        result.LexemeForm.Should().Be("updated");
    }

    [Fact]
    public async Task UpdateEntrySearchTableEnumerable_DoesNotCreateDuplicates()
    {
        var entry = new Entry() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "initial" } };
        await _service.UpdateEntrySearchTable(entry);
        var updated = entry.Copy();
        updated.LexemeForm["en"] = "updated";
        await _service.UpdateEntrySearchTable([updated]);
        var result = await _service.EntrySearchRecords.SingleOrDefaultAsync(e => e.Id == entry.Id);
        result.Should().NotBeNull();
        result.LexemeForm.Should().Be("updated");
    }

    [Fact]
    [Trait("Category", "Verified")]
    public async Task SearchTableIsUpdatedAutomaticallyOnInsert()
    {
        var id = Guid.NewGuid();
        _context.Set<Entry>().Add(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "lexemeform1", ["fr"] = "fr_lexemeform1" },
            CitationForm = { ["en"] = "citation1", ["fr"] = "fr_citation1" },
            Senses =
            [
                new Sense()
                {
                    Gloss = { ["en"] = "gloss1", ["es"] = "es_gloss1" },
                    Definition =
                    {
                        ["en"] = new RichString("definition1", "en"),
                        ["es"] = new RichString("es_definition1", "es")
                    }
                },
                new Sense()
                {
                    Gloss = { ["es"] = "es_gloss2" },
                    Definition =
                    {
                        ["en"] = new RichString("definition2", "en"),
                        ["es"] = new RichString("es_definition2", "es")
                    }
                }
            ]
        });
        await _context.SaveChangesAsync();
        var entry = await _service.EntrySearchRecords.SingleOrDefaultAsync(e => e.Id == id);
        await Verify(entry);
    }

    [Fact]
    [Trait("Category", "Verified")]
    public async Task SearchTableIsUpdatedAutomaticallyOnUpdate()
    {
        var id = Guid.NewGuid();
        _context.Set<Entry>().Add(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "lexemeform1", ["fr"] = "fr_lexemeform1" },
            CitationForm = { ["en"] = "citation1", ["fr"] = "fr_citation1" }
        });
        await _context.SaveChangesAsync();
        var entry = await _context.FindAsync<Entry>(id);
        entry.Should().NotBeNull();
        entry.LexemeForm["en"] = "lexemeform2";
        _context.Update(entry);
        await _context.SaveChangesAsync();

        //intentionally using a list to ensure there's only 1 as expected
        var entries = _service.EntrySearchRecords.Where(e => e.Id == id);
        await Verify(entries);
    }

    [Fact]
    public async Task RegeneratesSearchRecords_WhenMorphTypePrefixChanges()
    {
        // Suffix morph type has Prefix="-" by default, so a lexeme-only entry's headword is "-cat".
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "cat" },
            MorphType = MorphTypeKind.Suffix
        });
        (await SearchRecordHeadword(id)).Should().Be("-cat");

        var suffix = await fixture.Api.GetMorphType(MorphTypeKind.Suffix);
        suffix.Should().NotBeNull();
        var updated = suffix!.Copy();
        updated.Prefix = "~";
        await fixture.Api.UpdateMorphType(suffix, updated);

        // Changing the prefix token must regenerate the search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("~cat");
    }

    [Fact]
    public async Task RegeneratesSearchRecords_WhenMorphTypePostfixChanges()
    {
        // Prefix morph type has Postfix="-" by default, so a lexeme-only entry's headword is "un-".
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "un" },
            MorphType = MorphTypeKind.Prefix
        });
        (await SearchRecordHeadword(id)).Should().Be("un-");

        var prefix = await fixture.Api.GetMorphType(MorphTypeKind.Prefix);
        prefix.Should().NotBeNull();
        var updated = prefix!.Copy();
        updated.Postfix = "~";
        await fixture.Api.UpdateMorphType(prefix, updated);

        // Changing the postfix token must regenerate the search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("un~");
    }

    [Fact]
    public async Task RegeneratesSearchRecords_WhenMorphTypePrefixAndPostfixChange()
    {
        // Infix morph type has Prefix="-" and Postfix="-" by default, so the headword is "-in-".
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "in" },
            MorphType = MorphTypeKind.Infix
        });
        (await SearchRecordHeadword(id)).Should().Be("-in-");

        var infix = await fixture.Api.GetMorphType(MorphTypeKind.Infix);
        infix.Should().NotBeNull();
        var updated = infix!.Copy();
        updated.Prefix = "~";
        updated.Postfix = "~";
        await fixture.Api.UpdateMorphType(infix, updated);

        // Changing both tokens in a single update must regenerate the search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("~in~");
    }

    [Fact]
    public async Task RegeneratesSearchRecords_WhenMorphTypePostfixIsAdded()
    {
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "in" },
            MorphType = MorphTypeKind.Suffix
        });
        (await SearchRecordHeadword(id)).Should().Be("-in");

        var suffix = await fixture.Api.GetMorphType(MorphTypeKind.Suffix);
        suffix.Should().NotBeNull();
        var updated = suffix!.Copy();
        updated.Postfix = "~";
        await fixture.Api.UpdateMorphType(suffix, updated);

        // Adding a new token must regenerate the search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("-in~");
    }

    [Fact]
    public async Task RegeneratesSearchRecords_WhenMorphTypePostfixIsRemoved()
    {
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "in" },
            MorphType = MorphTypeKind.Infix
        });
        (await SearchRecordHeadword(id)).Should().Be("-in-");

        var infix = await fixture.Api.GetMorphType(MorphTypeKind.Infix);
        infix.Should().NotBeNull();
        var updated = infix!.Copy();
        updated.Postfix = "";
        await fixture.Api.UpdateMorphType(infix, updated);

        // Deleting a token must regenerate the search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("-in");
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyOnMorphTypeChange()
    {
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "in" },
            MorphType = MorphTypeKind.Infix
        });
        (await SearchRecordHeadword(id)).Should().Be("-in-");

        var entry = await _context.FindAsync<Entry>(id);
        entry.Should().NotBeNull();
        var updated = entry.Copy();
        updated.MorphType = MorphTypeKind.Simulfix; // Prefix and Postfix are "="
        await fixture.Api.UpdateEntry(entry, updated);

        // Changing morph type of an entry must regenerate its search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("=in=");
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyWhenManyChangesHappenOneAfterAnother()
    {
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "in" },
            MorphType = MorphTypeKind.Infix
        });
        (await SearchRecordHeadword(id)).Should().Be("-in-");

        var simulfix = await fixture.Api.GetMorphType(MorphTypeKind.Simulfix);
        simulfix.Should().NotBeNull();
        var updatedMorphType = simulfix!.Copy();
        updatedMorphType.Prefix = "~";
        updatedMorphType.Postfix = "~";
        await fixture.Api.UpdateMorphType(simulfix, updatedMorphType);

        var entry = await _context.FindAsync<Entry>(id);
        entry.Should().NotBeNull();
        var updated = entry.Copy();
        updated.LexemeForm = new() { ["en"] = "out" };
        updated.MorphType = MorphTypeKind.Simulfix;
        await fixture.Api.UpdateEntry(entry, updated);

        // Changing morph type of an entry must regenerate its search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("~out~");
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyWhenManyChangesHappenAtOnce_MorphTypeFirstThenEntry()
    {
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "in" },
            MorphType = MorphTypeKind.Infix
        });
        (await SearchRecordHeadword(id)).Should().Be("-in-");

        // Here we make changes directly in the DbContext, then call SaveChanges once at the end
        var simulfix = await _context.Set<MorphType>().FirstOrDefaultAsync(mt => mt.Kind == MorphTypeKind.Simulfix);
        simulfix.Should().NotBeNull();
        simulfix.Prefix = "~";
        simulfix.Postfix = "~";
        _context.Update(simulfix);

        var entry = await _context.FindAsync<Entry>(id);
        entry.Should().NotBeNull();
        entry.LexemeForm = new() { ["en"] = "out" };
        entry.MorphType = MorphTypeKind.Simulfix;
        _context.Update(entry);
        await _context.SaveChangesAsync();

        // Changing morph type of an entry must regenerate its search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("~out~");
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyWhenManyChangesHappenAtOnce_EntryFirstThenMorphType()
    {
        var id = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "in" },
            MorphType = MorphTypeKind.Infix
        });
        (await SearchRecordHeadword(id)).Should().Be("-in-");

        // Here we make changes directly in the DbContext, then call SaveChanges once at the end
        var entry = await _context.FindAsync<Entry>(id);
        entry.Should().NotBeNull();
        entry.LexemeForm = new() { ["en"] = "out" };
        entry.MorphType = MorphTypeKind.Simulfix;
        _context.Update(entry);

        var simulfix = await _context.Set<MorphType>().FirstOrDefaultAsync(mt => mt.Kind == MorphTypeKind.Simulfix);
        simulfix.Should().NotBeNull();
        simulfix.Prefix = "~";
        simulfix.Postfix = "~";
        _context.Update(simulfix);
        await _context.SaveChangesAsync();

        // Changing morph type of an entry must regenerate its search record's headword.
        (await SearchRecordHeadword(id)).Should().Be("~out~");
    }

    [Fact]
    public async Task SearchTableIsUpdatedWhenANoteIsSavedThroughTheDbContext()
    {
        var id = (await fixture.Api.CreateEntry(new Entry { LexemeForm = { ["fr"] = "word" } })).Id;
        var entry = await _context.Set<Entry>().SingleAsync(e => e.Id == id);
        entry.Note = new() { ["fr"] = new RichString("a wanderer", "fr") };
        _context.Update(entry);
        await _context.SaveChangesAsync();

        (await _service.EntrySearchRecords.AsNoTracking().SingleAsync(r => r.Id == id)).Note.Should().Be("a wanderer");
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyWhenSenseMovesToAnotherEntry()
    {
        var (fromId, toId, senseId) = await CreateEntriesWithSenseToMove();

        await fixture.Api.MoveSense(toId, senseId, new BetweenPosition(null, null), MoveKind.Reparent);

        (await SearchRecordGloss(fromId)).Should().BeEmpty();
        (await SearchRecordGloss(toId)).Should().Be("moved");
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyWhenSenseMovesToAnotherEntry_ViaDbContext()
    {
        var (fromId, toId, senseId) = await CreateEntriesWithSenseToMove();

        var sense = await _context.Set<Sense>().SingleAsync(s => s.Id == senseId);
        sense.EntryId = toId;
        await _context.SaveChangesAsync();

        (await SearchRecordGloss(fromId)).Should().BeEmpty();
        (await SearchRecordGloss(toId)).Should().Be("moved");
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyWhenSenseMovesToADeletedEntry()
    {
        var (fromId, toId, senseId) = await CreateEntriesWithSenseToMove();
        await fixture.Api.DeleteEntry(toId);

        // the move deletes the sense (delete wins)
        await fixture.Api.SubmitMoveSense(toId, senseId, new BetweenPosition(null, null), MoveKind.Reparent);

        (await fixture.Api.GetSense(fromId, senseId)).Should().BeNull();
        (await SearchRecordGloss(fromId)).Should().BeEmpty();
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyWhenAnOutOfOrderCommitMovesASense()
    {
        var (fromId, toId, senseId) = await CreateEntriesWithSenseToMove();
        await Task.Delay(10);
        var moveTime = DateTimeOffset.UtcNow;
        await Task.Delay(10);
        // a later local edit makes the synced move below land mid-history, so Harmony rewinds and replays
        var sense = (await fixture.Api.GetSense(fromId, senseId))!;
        var edited = sense.Copy();
        edited.Gloss["es"] = "edited";
        await fixture.Api.UpdateSense(fromId, sense, edited);

        await ((ISyncable)fixture.DataModel).AddRangeFromSync([
            SyncedCommit.Create(moveTime, new MoveSenseToEntryChange(senseId, toId, 1))
        ]);

        (await fixture.Api.GetSense(toId, senseId)).Should().NotBeNull();
        (await SearchRecordGloss(fromId)).Should().BeEmpty();
        (await SearchRecordGloss(toId)).Should().Be("edited");
    }

    [Fact]
    public async Task SearchTableIsUpdatedAutomaticallyWhenAWholeHistoryReplayMovesASense()
    {
        var (fromId, toId, senseId) = await CreateEntriesWithSenseToMove();

        // the old commit predates every checkpoint, so Harmony replays all of history and passes no Previous;
        // the old entry is still re-indexed because a full replay re-emits every entity
        await ((ISyncable)fixture.DataModel).AddRangeFromSync([
            SyncedCommit.Create(DateTimeOffset.UnixEpoch),
            SyncedCommit.Create(DateTimeOffset.UtcNow, new MoveSenseToEntryChange(senseId, toId, 1))
        ]);

        (await fixture.Api.GetSense(toId, senseId)).Should().NotBeNull();
        (await SearchRecordGloss(fromId)).Should().BeEmpty();
        (await SearchRecordGloss(toId)).Should().Be("moved");
    }

    [Theory]
    [InlineData("example", "nothing")]
    [InlineData("example", "edit")]
    [InlineData("example", "delete")]
    [InlineData("example", "delete target")]
    [InlineData("example", "earlier edit elsewhere")]
    [InlineData("sense", "nothing")]
    [InlineData("sense", "edit")]
    [InlineData("sense", "delete")]
    [InlineData("sense", "delete target")]
    [InlineData("sense", "earlier edit elsewhere")]
    public async Task SyncingAMoveTogetherWithWhatFollowedLeavesNoStaleRecord(string moved, string then)
    {
        var receiver = MiniLcmApiFixture.Create(seedWs: false);
        await receiver.InitializeAsync();
        await using var _ = receiver;
        var (fromId, toId, senseId) = await CreateEntriesWithSenseToMove();
        var exampleId = (await fixture.Api.CreateExampleSentence(fromId, senseId, new ExampleSentence { Sentence = { ["fr"] = new RichString("wanderer", "fr") } })).Id;
        var targetSenseId = (await fixture.Api.CreateSense(toId, new Sense { Gloss = { ["es"] = "target" } })).Id;
        await fixture.DataModel.SyncWith(receiver.DataModel);
        (await receiver.DbContext.Set<EntrySearchRecord>().AsNoTracking().SingleAsync(r => r.Id == fromId)).Example.Should().Be("wanderer");

        var author = Guid.NewGuid();
        IChange edit = moved == "sense"
            ? new SetPartOfSpeechChange(senseId, null)
            : new AddTranslationChange(exampleId, new Translation { Id = Guid.NewGuid(), Text = { ["es"] = new RichString("late", "es") } });
        await fixture.DataModel.AddChange(author, moved == "sense"
            ? new MoveSenseToEntryChange(senseId, toId, 1)
            : new MoveExampleSentenceToSenseChange(exampleId, targetSenseId, 1));
        switch (then)
        {
            case "edit":
                await fixture.DataModel.AddChange(author, edit);
                break;
            case "delete":
                await fixture.DataModel.AddChange(author, moved == "sense" ? new DeleteChange<Sense>(senseId) : new DeleteChange<ExampleSentence>(exampleId));
                break;
            case "delete target":
                await fixture.DataModel.AddChange(author, new DeleteChange<Entry>(toId));
                break;
            case "earlier edit elsewhere":
                // the move arrives after an edit that is later than it
                await Task.Delay(10);
                await receiver.DataModel.AddChange(Guid.NewGuid(), edit);
                break;
        }
        await fixture.DataModel.SyncWith(receiver.DataModel);

        foreach (var device in new[] { fixture, receiver })
        {
            var records = await device.DbContext.Set<EntrySearchRecord>().AsNoTracking().OrderBy(r => r.Id).ToArrayAsync();
            records.Should().NotContain(r => r.Id == fromId && r.Example.Contains("wanderer"));
            await EntrySearchService.RegenerateEntrySearchTable(device.DbContext);
            var rebuilt = await device.DbContext.Set<EntrySearchRecord>().AsNoTracking().OrderBy(r => r.Id).ToArrayAsync();
            records.Select(Words).Should().BeEquivalentTo(rebuilt.Select(Words));
        }
    }

    [Fact]
    public async Task AnExampleThatALateMoveSavesFromADeletionIsFoundInItsNewEntry()
    {
        var other = MiniLcmApiFixture.Create(seedWs: false);
        await other.InitializeAsync();
        await using var _ = other;
        var (fromId, toId, senseId) = await CreateEntriesWithSenseToMove();
        await fixture.Api.CreateExampleSentence(fromId, senseId, new ExampleSentence { Sentence = { ["fr"] = new RichString("wanderer", "fr") } });
        await fixture.DataModel.SyncWith(other.DataModel);

        // the move is earlier than the deletion, but arrives after it
        await other.DataModel.AddChange(Guid.NewGuid(), new MoveSenseToEntryChange(senseId, toId, 1));
        await Task.Delay(10);
        await fixture.DataModel.AddChange(Guid.NewGuid(), new DeleteChange<Entry>(fromId));
        await fixture.DataModel.SyncWith(other.DataModel);

        foreach (var device in new[] { fixture, other })
        {
            var record = await device.DbContext.Set<EntrySearchRecord>().AsNoTracking().SingleAsync(r => r.Id == toId);
            record.Example.Should().Be("wanderer");
        }
    }

    [Fact]
    public async Task DeletedEntriesLeaveTheSearchTable()
    {
        var kept = (await fixture.Api.CreateEntry(new Entry { LexemeForm = { ["fr"] = "kept" } })).Id;
        var deleted = (await fixture.Api.CreateEntry(new Entry { LexemeForm = { ["fr"] = "deleted" } })).Id;

        await fixture.Api.DeleteEntry(deleted);

        var ids = await _service.EntrySearchRecords.AsNoTracking().Select(r => r.Id).ToArrayAsync();
        ids.Should().Contain(kept).And.NotContain(deleted);
    }

    [Fact]
    public async Task RecordsWrittenByAnOlderAppAreRebuilt()
    {
        var entry = await fixture.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["fr"] = "word" },
            Senses = [new Sense { ExampleSentences = [new ExampleSentence { Sentence = { ["fr"] = new RichString("wanderer", "fr") } }] }]
        });
        // an app from before the example columns replaces the row without them
        await _service.RemoveSearchRecord(entry.Id);
        await _context.Database.ExecuteSqlAsync($"INSERT INTO EntrySearchRecord(Id, Headword, LexemeForm, CitationForm, Definition, Gloss) VALUES ({entry.Id}, 'word', 'word', '', '', '')");

        await _service.RegenerateIfMissing();

        (await _service.EntrySearchRecords.AsNoTracking().SingleAsync(r => r.Id == entry.Id)).Example.Should().Be("wanderer");
    }

    [Fact]
    public async Task RegeneratingSnapshotsLeavesTheSearchTableComplete()
    {
        var (fromId, toId, senseId) = await CreateEntriesWithSenseToMove();
        var example = await fixture.Api.CreateExampleSentence(fromId, senseId, new ExampleSentence { Sentence = { ["fr"] = new RichString("wanderer", "fr") } });
        var targetSense = await fixture.Api.CreateSense(toId, new Sense { Gloss = { ["es"] = "target" } });
        await fixture.Api.MoveExampleSentence(toId, targetSense.Id, example.Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await fixture.Api.DeleteEntry(fromId);

        await fixture.DataModel.RegenerateSnapshots();

        var records = await _service.EntrySearchRecords.AsNoTracking().ToArrayAsync();
        records.Should().ContainSingle(r => r.Id == toId).Which.Example.Should().Be("wanderer");
        records.Should().NotContain(r => r.Id == fromId);
    }

    // the order of an entry's senses in its record is not defined, and doesn't matter to a search
    private static (Guid, string) Words(EntrySearchRecord record)
    {
        string[] columns = [record.Headword, record.LexemeForm, record.Gloss, record.Definition, record.Example, record.Translation];
        return (record.Id, string.Join(" | ", columns.Select(c => string.Join(' ', c.Split([' ', '\n']).Order()))));
    }

    private async Task<(Guid fromId, Guid toId, Guid senseId)> CreateEntriesWithSenseToMove()
    {
        var fromId = Guid.NewGuid();
        var toId = Guid.NewGuid();
        var senseId = Guid.NewGuid();
        await fixture.Api.CreateEntry(new Entry()
        {
            Id = fromId,
            LexemeForm = { ["fr"] = "from" },
            Senses = [new Sense() { Id = senseId, Gloss = { ["es"] = "moved" } }]
        });
        await fixture.Api.CreateEntry(new Entry() { Id = toId, LexemeForm = { ["fr"] = "to" } });
        (await SearchRecordGloss(fromId)).Should().Be("moved");
        (await SearchRecordGloss(toId)).Should().BeEmpty();
        return (fromId, toId, senseId);
    }

    private async Task<string> SearchRecordGloss(Guid entryId)
    {
        var record = await _service.EntrySearchRecords.AsNoTracking().SingleOrDefaultAsync(e => e.Id == entryId);
        record.Should().NotBeNull();
        return record!.Gloss;
    }

    private async Task<string?> SearchRecordHeadword(Guid entryId)
    {
        // .AsNoTracking() needed here because RegenerateEntrySearchTable() has just cleared
        // and recreated the table using Linq2DB, but EF Core doesn't know that yet and so it
        // will serve us the cached copy of the table. So .AsNoTracking() ensures that EF Core
        // will hit the database and retrieve a fresh copy of the headword.
        var record = await _service.EntrySearchRecords.AsNoTracking().SingleOrDefaultAsync(e => e.Id == entryId);
        record.Should().NotBeNull();
        return record!.Headword;
    }

    [Fact]
    public async Task RenamingAPartOfSpeechLeavesTheSearchTableAlone()
    {
        // it changes every sense that copies it, and each write to the search table reads all of it
        var partOfSpeech = await fixture.Api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "noun" } });
        await fixture.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "with it" },
            Senses = [new Sense { Gloss = { ["en"] = "gloss" }, PartOfSpeechId = partOfSpeech.Id, PartOfSpeech = partOfSpeech }]
        });
        // has the last row, so a record that is written again gets a row id after it
        await fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "without it" } });
        var before = await SearchRowIds();
        before.Should().HaveCount(2);

        await fixture.Api.UpdatePartOfSpeech(partOfSpeech.Id, new UpdateObjectInput<PartOfSpeech>().Set(p => p.Name["en"], "renamed"));

        (await fixture.Api.GetEntries().ToArrayAsync()).SelectMany(e => e.Senses).Should().ContainSingle()
            .Which.PartOfSpeech!.Name["en"].Should().Be("renamed");
        (await SearchRowIds()).Should().Equal(before);

        async Task<long[]> SearchRowIds() =>
            await _context.Database.SqlQuery<long>($"SELECT rowid AS Value FROM EntrySearchRecord ORDER BY rowid").ToArrayAsync();
    }

    [Theory]
    [InlineData(nameof(Entry.LexemeForm))]
    [InlineData(nameof(Entry.CitationForm))]
    [InlineData(nameof(Sense.Gloss))]
    [InlineData(nameof(Sense.Definition))]
    public async Task ChangingWhatIsSearchedUpdatesTheRecord(string field)
    {
        var sense = new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, Definition = { ["en"] = new RichString("definition", "en") } };
        var entry = await fixture.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "lexeme" }, CitationForm = { ["en"] = "citation" }, Senses = [sense] });

        // once as an edit and once as a writing system that wasn't there
        foreach (var ws in new[] { "en", "fr", "es" })
        {
            var text = $"edited {ws}";
            if (field == nameof(Entry.LexemeForm))
                await fixture.Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.LexemeForm[ws], text));
            else if (field == nameof(Entry.CitationForm))
                await fixture.Api.UpdateEntry(entry.Id, new UpdateObjectInput<Entry>().Set(e => e.CitationForm[ws], text));
            else if (field == nameof(Sense.Gloss))
                await fixture.Api.UpdateSense(entry.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss[ws], text));
            else
                await fixture.Api.UpdateSense(entry.Id, sense.Id, new UpdateObjectInput<Sense>().Set(s => s.Definition[ws], new RichString(text, ws)));

            var record = await _service.EntrySearchRecords.AsNoTracking().SingleAsync(r => r.Id == entry.Id);
            var searched = field switch
            {
                nameof(Entry.LexemeForm) => record.LexemeForm,
                nameof(Entry.CitationForm) => record.CitationForm,
                nameof(Sense.Gloss) => record.Gloss,
                _ => record.Definition
            };
            var isSearched = ws == "en" || ws == (field is nameof(Entry.LexemeForm) or nameof(Entry.CitationForm) ? "fr" : "es");
            searched.Contains(text).Should().Be(isSearched, $"{field} in {ws} is {searched}");
        }
    }

    [Fact]
    public async Task CanRegenerateTheSearchTable()
    {
        var id = Guid.NewGuid();
        _context.Set<Entry>().Add(new Entry()
        {
            Id = id,
            LexemeForm = { ["en"] = "word1" },
        });
        await _context.SaveChangesAsync();
        await _service.RemoveSearchRecord(id);
        _service.EntrySearchRecords.Should().NotContain(e => e.Id == id);
        await _service.RegenerateIfMissing();
        _service.EntrySearchRecords.Should().Contain(e => e.Id == id);
    }

    [Theory]
    [InlineData("word1", "word1", true)]
    [InlineData("ทำอาหาร", "ทำอาหาร", true)]
    [InlineData("ทำอา", "ทำอาหาร", true)]
    public async Task MatchWorksAsExpected(string searchTerm, string word, bool matches)
    {
        var id = Guid.NewGuid();
        await _service.UpdateEntrySearchTable(new Entry() { Id = id, LexemeForm = { { "en", word } } });


        var result = await _service.Search(searchTerm).ToArrayAsync();
        if (matches)
        {
            result.Should().Contain(e => e.Id == id);
        }
        else
        {
            result.Should().NotContain(e => e.Id == id);
        }
    }

    [Theory]
    [InlineData("lexemeform_en", true)]
    [InlineData("lexemeform_fr", true)]
    [InlineData("citation_fr", true)]
    [InlineData("CitationForm: citation", true)]
    [InlineData("lexemeform_de", false)]
    [InlineData("gloss", true)]
    [InlineData("definition", true)]
    [InlineData("Gloss: definition", false)]
    [InlineData("Definition: def", true)]
    [InlineData("LexemeForm: cit OR CitationForm: cit", true)]
    public async Task MatchColumnWorksAsExpected(string searchTerm, bool matches)
    {
        var id = Guid.NewGuid();
        await _service.UpdateEntrySearchTable(new Entry()
        {
            Id = id,
            LexemeForm = { { "en", "lexemeform_en" }, { "fr", "lexemeform_fr" } },
            CitationForm = { { "fr", "citation_fr" } },
            Senses =
            [
                new Sense() { Gloss = { { "en", "gloss" } }, Definition = { { "en", new RichString("definition", "en") } } }
            ]
        });


        var result = await _service.Search(searchTerm).ToArrayAsync();
        if (matches)
        {
            result.Should().Contain(e => e.Id == id);
        }
        else
        {
            result.Should().NotContain(e => e.Id == id);
        }
    }

    [Theory]
    [InlineData("word1", "word1", "word1")]
    [InlineData("app", "app,apple,banana", "app,apple")]
    [InlineData("apple", "app,apple,banana", "apple")]
    [InlineData("att", "att,attack,battery", "att,attack,battery")]
    [InlineData("att*", "att,attack,battery", "att,attack,battery")]
    [InlineData("att NOT attack", "att,attack,battery", "att,battery")]
    [InlineData("battery OR attack", "att,attack,battery", "attack,battery")]
    [InlineData("word1 word3", "word1 word2 word3,word4", "word1 word2 word3")]
    public async Task RanksResultsAsExpected(string searchTerm, string words, string expectedOrder)
    {
        var ids = new HashSet<Guid>();


        foreach (var word in Faker.Faker.Random.Shuffle(words.Split(",")))
        {
            var id = Guid.NewGuid();
            ids.Add(id);
            await _service.UpdateEntrySearchTable(new Entry() { Id = id, LexemeForm = { { "en", word } } });
        }

        var result = await _service.Search(searchTerm)
            .Where(e => ids.Contains(e.Id))//only include the entries we added to the search table, there may be others from other tests.
            .ToArrayAsync();
        string.Join(",", result.Select(e => e.LexemeForm)).Should().Be(expectedOrder);
    }

    [Fact]
    public async Task RanksResultsByColumn()
    {
        var word = Guid.NewGuid().ToString("N");
        var headword = Guid.NewGuid();
        var citationForm = Guid.NewGuid();
        var lexemeForm = Guid.NewGuid();
        var gloss = Guid.NewGuid();
        var definition = Guid.NewGuid();
        //only en is used for the headword
        await fixture.Api.CreateEntry(new Entry() { Id = headword, LexemeForm = { { "en", word } } });
        //equivalent to headword
        await fixture.Api.CreateEntry(new Entry() { Id = citationForm, CitationForm = { { "en", word } } });
        //using citation form ensures the matching lexeme-form isn't in the headword
        await fixture.Api.CreateEntry(new Entry() { Id = lexemeForm, LexemeForm = { { "en", word } }, CitationForm = { { "en", "❌" } } });
        await fixture.Api.CreateEntry(new Entry() { Id = definition, Senses = { new Sense() { Definition = { { "en", new RichString(word, "en") } } } } });
        await fixture.Api.CreateEntry(new Entry() { Id = gloss, Senses = { new Sense() { Gloss = { { "en", word } } } } });

        // Raw FTS rank search and sort
        var rawFtsResult = await _service.Search(word).ToArrayAsync();
        rawFtsResult.Select(e => Named(e.Id)).Should()
            .Equal(["headword", "headword", "lexemeform", "gloss", "definition"]);

        // The "real" search and sort method used by FW-Lite
        // Note: definition matches are not included by FilterAndRank
        var rankedResult = await fixture.Api.SearchEntries(word,
            new(new(SortField.SearchRelevance))).ToArrayAsync();
        rankedResult.Select(e => Named(e.Id)).Should()
            .Equal(["headword", "headword", "lexemeform", "gloss"]);

        string Named(Guid id)
        {
            return id switch
            {
                _ when id == headword => "headword",
                _ when id == citationForm => "headword", // always used as headword
                _ when id == lexemeForm => "lexemeform",
                _ when id == gloss => "gloss",
                _ when id == definition => "definition",
                _ => "unknown"
            };
        }

    }

    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await fixture.DisposeAsync();
    }
}
