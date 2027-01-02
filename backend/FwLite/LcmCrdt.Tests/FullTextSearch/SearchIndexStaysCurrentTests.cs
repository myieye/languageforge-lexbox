using System.Reflection;
using LcmCrdt.Changes;
using LcmCrdt.Changes.ExampleSentences;
using LcmCrdt.Changes.CustomJsonPatches;
using LcmCrdt.FullTextSearch;
using LcmCrdt.MiniLcmImp;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Changes;
using SIL.Harmony.Db;
using SQLitePCL;
using SystemTextJsonPatch;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.FullTextSearch;

/// <summary>The index skips edits that don't change searched text, so these check that it never skips one that does.</summary>
public class SearchIndexStaysCurrentTests(ITestOutputHelper output) : IAsyncLifetime
{
    private static readonly WritingSystemId[] WsIds = ["en", "fr", "de", "en-Zxxx-x-audio"];
    private readonly FailingSave _failingSave = new();
    private readonly IndexUpdateRecorder _indexUpdate = new();
    private readonly HashSet<string> _filledColumns = [];
    private MiniLcmApiFixture _first = null!;
    private MiniLcmApiFixture _second = null!;

    public async Task InitializeAsync()
    {
        _first = MiniLcmApiFixture.Create(configureServices: s =>
        {
            s.Insert(0, ServiceDescriptor.Singleton<IProjectedEntityInterceptor>(_indexUpdate));
            s.AddSingleton<IProjectedEntityInterceptor>(_indexUpdate.End);
            s.AddSingleton<IProjectedEntityInterceptor>(_failingSave);
        });
        await _first.InitializeAsync();
        _second = MiniLcmApiFixture.Create(seedWs: false);
        await _second.InitializeAsync();
        await _first.DataModel.SyncWith(_second.DataModel);
        _first.GetService<CrdtEntryApi>().BulkCreateBatchSize = 3;
        _second.GetService<CrdtEntryApi>().BulkCreateBatchSize = 3;
        // so a writing system change is tested both ways: as a rebuild here, and entry by entry on the first device
        _second.GetService<UpdateEntrySearchTableInterceptor>().RebuildThreshold = 0;
    }

    public async Task DisposeAsync()
    {
        await _first.DisposeAsync();
        await _second.DisposeAsync();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task AfterAnyEditsTheIndexEqualsARebuiltOne(int seed)
    {
        var edits = new RandomEdits(new Random(seed));
        var random = new Random(seed);
        var clients = new Dictionary<MiniLcmApiFixture, Guid> { [_first] = Guid.NewGuid(), [_second] = Guid.NewGuid() };
        await _first.DataModel.AddChanges(clients[_first], edits.CreateAll());
        await _first.DataModel.SyncWith(_second.DataModel);

        var failed = 0;
        for (var step = 0; step < 100; step++)
        {
            var device = random.Next(3) == 0 ? _second : _first;
            // mostly one edit, sometimes several in one save
            var changes = Enumerable.Range(0, random.Next(4) == 0 ? random.Next(2, 12) : 1).Select(_ => edits.Next()).ToArray();
            var action = random.Next(20);
            var description = $"step {step}, {string.Join(", ", changes.Select(c => c.GetType().Name))}";
            switch (action)
            {
                case 0:
                    description = $"step {step}, sync";
                    await _first.DataModel.SyncWith(_second.DataModel);
                    break;
                case 1:
                    description = $"step {step}, regenerate snapshots";
                    await device.DataModel.RegenerateSnapshots();
                    break;
                case 2:
                    description += " (failed)";
                    _failingSave.Fail = true;
                    try
                    {
                        await _first.DataModel.AddChanges(clients[_first], changes);
                    }
                    catch (FailingSave.Failure)
                    {
                        failed++;
                    }
                    _failingSave.Fail = false;
                    break;
                case 3:
                    description += " (several commits)";
                    await device.DataModel.AddManyChanges(clients[device], changes, () => new(), changesPerCommitMax: 2);
                    break;
                case 4:
                    description = $"step {step}, bulk import";
                    await device.Api.BulkCreateEntries(edits.WholeEntries().ToAsyncEnumerable());
                    break;
                default:
                    await device.DataModel.AddChanges(clients[device], changes);
                    break;
            }
            await IndexShouldEqualARebuiltOne(_first, description);
            await IndexShouldEqualARebuiltOne(_second, description);
        }

        await _first.DataModel.SyncWith(_second.DataModel);
        await IndexShouldEqualARebuiltOne(_first, "last sync");
        await IndexShouldEqualARebuiltOne(_second, "last sync");
        failed.Should().BePositive();
        _filledColumns.Should().BeEquivalentTo(Columns.Select(c => c.Name), "a column that no edit fills isn't tested");
        output.WriteLine($"{await _first.DbContext.Entries.CountAsync()} entries, {await _first.DbContext.Senses.CountAsync()} senses, {await _first.DbContext.ExampleSentences.CountAsync()} examples at the end");
    }

    [Fact]
    public async Task OnlyAnEditOfSearchedTextRewritesTheRecord()
    {
        var sense = new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" } };
        var example = new ExampleSentence { Id = Guid.NewGuid(), Sentence = { ["en"] = new RichString("sentence", "en") } };
        var entry = await _first.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [sense] });
        await _first.Api.CreateExampleSentence(entry.Id, sense.Id, example);
        // a rewritten record gets a new rowid, unless it is the last one
        await _first.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "last" } });
        var client = Guid.NewGuid();

        (await Rewrites(new SetPartOfSpeechChange(sense.Id, null))).Should().BeFalse();
        (await Rewrites(new LcmCrdt.Changes.SetOrderChange<Sense>(sense.Id, 5))).Should().BeFalse();
        (await Rewrites(Patch<Entry>(entry.Id, p => p.Replace(e => e.LiteralMeaning, Rich("en", "meaning"))))).Should().BeFalse();
        (await Rewrites(new LcmCrdt.Changes.SetOrderChange<ExampleSentence>(example.Id, 5))).Should().BeFalse();
        (await Rewrites(Patch<Sense>(sense.Id, p => p.Replace(s => s.Gloss, new MultiString { ["en"] = "other" })))).Should().BeTrue();
        await _first.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "last again" } });
        (await Rewrites(Patch<Entry>(entry.Id, p => p.Replace(e => e.Note, Rich("en", "note"))))).Should().BeTrue();

        async Task<bool> Rewrites(IChange change)
        {
            var before = await RowId();
            await _first.DataModel.AddChange(client, change);
            return await RowId() != before;
        }

        Task<long> RowId() => _first.DbContext.Database
            .SqlQuery<long>($"SELECT rowid AS Value FROM EntrySearchRecord WHERE Id = {entry.Id}").SingleAsync();
    }

    /// <summary>The id isn't indexed, so each lookup by id alone reads the whole table, however few words changed. Only new words need one: their rows aren't known.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(60)]
    public async Task OnlyASaveOfNewWordsReadsTheWholeIndex_AndOnlyOnce(int words)
    {
        var client = Guid.NewGuid();
        Entry[] entries = [.. Enumerable.Range(0, words).Select(i => new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = $"word{i}" } })];
        Sense[] senses = [.. entries.Select(e => new Sense { Id = Guid.NewGuid(), EntryId = e.Id, Gloss = { ["en"] = "gloss" } })];

        (await IndexReads([.. entries.Select(e => new CreateEntryChange(e)), .. senses.Select(s => new CreateSenseChange(s, s.EntryId))])).Should().Be(1);
        (await IndexReads(senses.Select(s => Patch<Sense>(s.Id, p => p.Replace(x => x.Gloss, new MultiString { ["en"] = "edited" }))))).Should().Be(0);
        (await _first.DbContext.Set<EntrySearchRecord>().CountAsync(r => r.Gloss == "edited")).Should().Be(words);
        (await IndexReads(senses.Select(s => new SetPartOfSpeechChange(s.Id, null)))).Should().Be(0);
        (await IndexReads(entries.Select(e => new DeleteChange<Entry>(e.Id)))).Should().Be(0);
        (await _first.DbContext.Set<EntrySearchRecord>().CountAsync()).Should().Be(0);

        async Task<int> IndexReads(IEnumerable<IChange> changes)
        {
            // Other tests clear all connection pools now and then. Always starting with a new connection gives the same count every time
            SqliteConnection.ClearPool((SqliteConnection)_first.DbContext.Database.GetDbConnection());
            _indexUpdate.Statements.Clear();
            await _first.DataModel.AddChanges(client, changes);
            return _indexUpdate.Statements.Count(sql => sql.Contains(nameof(EntrySearchRecord))
                // These go to single rows
                && !sql.Contains("AND rowid IN (SELECT RowId FROM EntrySearchRow") && !sql.Contains("ORDER BY rowid DESC LIMIT 1")
                // A new connection reads the settings of the full-text table when it first opens that, not the index
                && !sql.Contains($"{nameof(EntrySearchRecord)}_config")
                // Asks which columns the table has, which reads no rows
                && !sql.Contains($"pragma_table_info('{nameof(EntrySearchRecord)}')")
                && !sql.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task UnusualTextIsIndexedAsItIs()
    {
        string[] texts = ["it's", "\"quoted\"", "two\nlines", "back\\slash", "{0} @p0 :x $y ?", "\U0001F600", "null\0character", new string('x', 100_000)];
        Entry[] entries = [.. texts.Select(t => new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = t } })];

        await _first.DataModel.AddChanges(Guid.NewGuid(), entries.Select(e => new CreateEntryChange(e)));
        (await LexemeForms()).Should().BeEquivalentTo(texts);

        await EntrySearchService.RegenerateEntrySearchTable(_first.DbContext);
        (await LexemeForms()).Should().BeEquivalentTo(texts);

        Task<string[]> LexemeForms() => _first.DbContext.Set<EntrySearchRecord>().Select(r => r.LexemeForm).ToArrayAsync();
    }

    [Fact]
    public async Task AWritingSystemThatIsAddedLaterMakesItsTextSearchable()
    {
        // one word per field, so that each field has to be found by itself
        var lexeme = await _first.Api.CreateEntry(new Entry { LexemeForm = { ["fr"] = "mot" } });
        var citation = await _first.Api.CreateEntry(new Entry { CitationForm = { ["fr"] = "mot" } });
        var gloss = await _first.Api.CreateEntry(new Entry { Senses = [new Sense { Gloss = { ["fr"] = "sens" } }] });
        var definition = await _first.Api.CreateEntry(new Entry { Senses = [new Sense { Definition = Rich("fr", "sens") }] });

        // writing system ids ignore case
        await _first.DataModel.AddChanges(Guid.NewGuid(), [NewWritingSystem("FR", WritingSystemType.Vernacular), NewWritingSystem("FR", WritingSystemType.Analysis)]);

        (await Record(lexeme.Id)).LexemeForm.Should().Be("mot");
        (await Record(citation.Id)).CitationForm.Should().Be("mot");
        (await Record(gloss.Id)).Gloss.Should().Be("sens");
        (await Record(definition.Id)).Definition.Should().Be("sens");
    }

    [Fact]
    public async Task AWritingSystemThatChangesItsTypeSwapsWhichTextIsSearchable()
    {
        var vernacular = NewWritingSystem("fr", WritingSystemType.Vernacular);
        await _first.DataModel.AddChange(Guid.NewGuid(), vernacular);
        var entry = await _first.Api.CreateEntry(new Entry { LexemeForm = { ["fr"] = "mot" }, Senses = [new Sense { Gloss = { ["fr"] = "sens" } }] });
        (await Record(entry.Id)).Should().Match<EntrySearchRecord>(r => r.LexemeForm == "mot" && r.Gloss == "");

        // no edit changes the type, but deleting and restoring in one save can
        var analysis = new CreateWritingSystemChange(new WritingSystem
        {
            Id = vernacular.EntityId, WsId = "fr", Name = "ws", Abbreviation = "ws", Font = "Arial", Type = WritingSystemType.Analysis
        }, vernacular.EntityId, 9);
        await _first.DataModel.AddChanges(Guid.NewGuid(), [new DeleteChange<WritingSystem>(vernacular.EntityId), analysis]);

        (await Record(entry.Id)).Should().Match<EntrySearchRecord>(r => r.LexemeForm == "" && r.Gloss == "sens");
    }

    [Fact]
    public async Task TextThatIsRemovedTogetherWithItsWritingSystemIsNoLongerSearchable()
    {
        var writingSystem = NewWritingSystem("fr", WritingSystemType.Vernacular);
        await _first.DataModel.AddChange(Guid.NewGuid(), writingSystem);
        var entry = await _first.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word", ["fr"] = "mot" } });
        (await Record(entry.Id)).LexemeForm.Should().Be("word mot");

        await _first.DataModel.AddChanges(Guid.NewGuid(),
        [
            Patch<Entry>(entry.Id, p => p.Replace(e => e.LexemeForm, new MultiString { ["en"] = "word" })),
            new DeleteChange<WritingSystem>(writingSystem.EntityId)
        ]);

        (await Record(entry.Id)).LexemeForm.Should().Be("word");
    }

    /// <summary>Rebuilding takes seconds in a large project, and a sync can bring many of these one by one.</summary>
    [Fact]
    public async Task SettingsThatChangeNoSearchedTextDontRebuildTheIndex()
    {
        var entry = await _first.Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" } });
        await _first.DbContext.Database.ExecuteSqlAsync($"UPDATE EntrySearchRecord SET Gloss = 'not rebuilt' WHERE Id = {entry.Id}");

        await _first.DataModel.AddChange(Guid.NewGuid(), NewWritingSystem("fr", WritingSystemType.Vernacular));
        await _first.DataModel.AddChange(Guid.NewGuid(), Patch<MorphType>(CanonicalMorphTypes.All[MorphTypeKind.Suffix].Id,
            p => p.Replace(m => m.Name, new MultiString { ["fr"] = "suffixe" })));

        (await Record(entry.Id)).Gloss.Should().Be("not rebuilt");
    }

    private static CreateWritingSystemChange NewWritingSystem(WritingSystemId wsId, WritingSystemType type) => new(new WritingSystem
    {
        Id = Guid.NewGuid(), WsId = wsId, Name = "ws", Abbreviation = "ws", Font = "Arial", Type = type
    }, Guid.NewGuid(), 9);

    private Task<EntrySearchRecord> Record(Guid entryId) =>
        _first.DbContext.Set<EntrySearchRecord>().AsNoTracking().SingleAsync(r => r.Id == entryId);

    private async Task IndexShouldEqualARebuiltOne(MiniLcmApiFixture device, string because)
    {
        var records = await Records();
        await EntrySearchService.RegenerateEntrySearchTable(device.DbContext);
        var rebuilt = await Records();
        records.Except(rebuilt).Should().BeEmpty($"these are stale after {because}");
        records.Should().BeEquivalentTo(rebuilt, because);

        async Task<string[]> Records()
        {
            var records = await device.DbContext.Set<EntrySearchRecord>().AsNoTracking().ToArrayAsync();
            _filledColumns.UnionWith(Columns.Where(c => records.Any(r => (string)c.GetValue(r)! != "")).Select(c => c.Name));
            return [.. records.Select(Text)];
        }
    }

    // the order of the texts in a column is not defined, and doesn't matter to a search
    private static string Text(EntrySearchRecord r)
    {
        return $"{r.Id} {string.Join(" | ", Columns.Select(c => $"{c.Name}: {string.Join(' ', ((string)c.GetValue(r)!).Split([' ', '\n']).Order(StringComparer.Ordinal))}"))}";
    }

    // read from the record, so that a column that is added later is compared too
    private static readonly PropertyInfo[] Columns = [.. typeof(EntrySearchRecord).GetProperties().Where(p => p.PropertyType == typeof(string))];

    private static RichMultiString Rich(WritingSystemId ws, string text) => new() { [ws] = new RichString(text, ws) };

    private static JsonPatchChange<T> Patch<T>(Guid id, Action<JsonPatchDocument<T>> edit) where T : class
    {
        var patch = new JsonPatchDocument<T>();
        edit(patch);
        return new JsonPatchChange<T>(id, patch);
    }

    /// <summary>Picks from a few ids, so edits often hit the same or a deleted entity, and creates restore one.</summary>
    private class RandomEdits(Random random)
    {
        private readonly Guid[] _entries = Ids(6);
        private readonly Guid[] _senses = Ids(10);
        private readonly Guid[] _examples = Ids(10);
        private readonly Guid[] _translations = Ids(3);
        private readonly Guid[] _writingSystems = Ids(6);
        private readonly CustomFieldDefinition[] _fields =
        [
            .. new[] { CustomFieldClass.Entry, CustomFieldClass.Sense, CustomFieldClass.ExampleSentence }.Select(c => new CustomFieldDefinition
            {
                Id = Guid.NewGuid(), Class = c, Type = CustomFieldType.RichMultiText, Name = c, Label = c, WsSelector = -3, ValuesAreSynced = true,
            })
        ];

        private static Guid[] Ids(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToArray();
        private Guid One(Guid[] ids) => ids[random.Next(ids.Length)];
        private WritingSystemId Ws() => WsIds[random.Next(WsIds.Length)];

        // ß and ø fill the folded columns; an empty text removes the value
        private string Text() => random.Next(6) == 0 ? "" : "word stra\u00dfe s\u00f8k e\u0301t\u00e9 ta".Split(' ')[random.Next(5)] + random.Next(5);

        private MultiString Plain()
        {
            var text = new MultiString();
            foreach (var ws in WsIds.Where(_ => random.Next(2) == 0)) text[ws] = Text();
            return text;
        }

        private RichMultiString Rich()
        {
            var text = new RichMultiString();
            foreach (var ws in WsIds.Where(_ => random.Next(2) == 0))
            {
                if (Text() is { Length: > 0 } value) text[ws] = new RichString(value, ws);
            }
            return text;
        }

        public IChange[] CreateAll() =>
        [
            .. _writingSystems.Select(CreateWritingSystem),
            .. _fields.Select(CreateField),
            .. _entries.Select(CreateEntry),
            .. _senses.Select(CreateSense),
            .. _examples.Select(CreateExample)
        ];

        /// <summary>Some are new, some restore a deleted entry, and some already exist, which an import leaves alone.</summary>
        public Entry[] WholeEntries() =>
        [
            .. Enumerable.Range(0, random.Next(1, 5)).Select(_ => new Entry
            {
                Id = random.Next(2) == 0 ? One(_entries) : Guid.NewGuid(),
                LexemeForm = Plain(),
                CitationForm = Plain(),
                Note = Rich(),
                MorphType = Morph(),
                Senses = [.. Enumerable.Range(0, random.Next(3)).Select(_ => new Sense
                {
                    Id = random.Next(2) == 0 ? One(_senses) : Guid.NewGuid(),
                    Gloss = Plain(),
                    Definition = Rich(),
                    ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), Sentence = Rich(), Translations = [Translation()] }]
                })]
            }).DistinctBy(e => e.Id)
        ];

        private IChange CreateEntry(Guid id) =>
            new CreateEntryChange(new Entry { Id = id, LexemeForm = Plain(), CitationForm = Plain(), Note = Rich(), MorphType = Morph() });
        private IChange CreateSense(Guid id) =>
            new CreateSenseChange(new Sense { Id = id, Gloss = Plain(), Definition = Rich() }, One(_entries));
        private IChange CreateExample(Guid id) =>
            new CreateExampleSentenceChange(new ExampleSentence { Id = id, Sentence = Rich(), Translations = [Translation()] }, One(_senses));
        private IChange CreateWritingSystem(Guid id) =>
            new CreateWritingSystemChange(WritingSystem(), id, random.Next(5));

        private static IChange CreateField(CustomFieldDefinition field) => new CreateCustomFieldDefinitionChange(
            field.Id, field.Class, field.Type, field.Name, field.Label, field.Help, field.WsSelector, field.DestinationClass, field.ListId, field.ValuesAreSynced);

        private IChange SetCustomText()
        {
            var ws = Ws();
            var text = Text() is { Length: > 0 } value ? new RichString(value, ws) : null;
            return random.Next(3) switch
            {
                0 => new SetCustomFieldTextChange<Entry>(One(_entries), _fields[0].Id, ws, text),
                1 => new SetCustomFieldTextChange<Sense>(One(_senses), _fields[1].Id, ws, text),
                _ => new SetCustomFieldTextChange<ExampleSentence>(One(_examples), _fields[2].Id, ws, text),
            };
        }

        public IChange Next() => random.Next(32) switch
        {
            >= 28 => SetCustomText(),
            <= 1 => CreateEntry(One(_entries)),
            <= 3 => CreateSense(One(_senses)),
            <= 5 => CreateExample(One(_examples)),
            6 => new DeleteChange<Entry>(One(_entries)),
            7 => new DeleteChange<Sense>(One(_senses)),
            8 => new DeleteChange<ExampleSentence>(One(_examples)),
            9 or 10 => new MoveSenseToEntryChange(One(_senses), One(_entries), random.Next(5)),
            11 or 12 => new MoveExampleSentenceToSenseChange(One(_examples), One(_senses), random.Next(5)),
            13 => Patch<Entry>(One(_entries), p => p.Replace(e => e.LexemeForm, Plain())),
            14 => Patch<Entry>(One(_entries), p => p.Replace(e => e.CitationForm, Plain())),
            15 => Patch<Entry>(One(_entries), p => p.Replace(e => e.MorphType, Morph())),
            16 => Patch<Entry>(One(_entries), p => p.Replace(e => e.Note, Rich())),
            17 => Patch<Sense>(One(_senses), p => p.Replace(s => s.Gloss, Plain())),
            18 => Patch<Sense>(One(_senses), p => p.Replace(s => s.Definition, Rich())),
            19 => new SetPartOfSpeechChange(One(_senses), null),
            20 => ExamplePatch(One(_examples)),
            21 => new AddTranslationChange(One(_examples), Translation()),
            22 => new RemoveTranslationChange(One(_examples), One(_translations)),
            23 => TranslationPatch(One(_examples), One(_translations)),
            24 => CreateWritingSystem(One(_writingSystems)),
            25 => new DeleteChange<WritingSystem>(One(_writingSystems)),
            26 => new LcmCrdt.Changes.SetOrderChange<WritingSystem>(One(_writingSystems), random.Next(5)),
            _ when random.Next(2) == 0 => Patch<MorphType>(CanonicalMorphTypes.All[Morph()].Id, p => p.Replace(m => m.Prefix, random.Next(2) == 0 ? "-" : "~")),
            _ => Patch<MorphType>(CanonicalMorphTypes.All[Morph()].Id, p => p.Replace(m => m.Postfix, random.Next(2) == 0 ? "-" : "~")),
        };

        private MorphTypeKind Morph() => random.Next(3) switch { 0 => MorphTypeKind.Suffix, 1 => MorphTypeKind.Prefix, _ => MorphTypeKind.Stem };

        private Translation Translation() => new() { Id = One(_translations), Text = Rich() };

        private IChange ExamplePatch(Guid id)
        {
            var patch = new JsonPatchDocument<ExampleSentence>();
            patch.Replace(e => e.Sentence, Rich());
            return new JsonPatchExampleSentenceChange(id, patch);
        }

        private IChange TranslationPatch(Guid exampleId, Guid translationId)
        {
            var patch = new JsonPatchDocument<Translation>();
            patch.Replace(t => t.Text, Rich());
            return new UpdateTranslationChange(exampleId, translationId, patch);
        }

        private WritingSystem WritingSystem() => new()
        {
            Id = Guid.NewGuid(),
            // ids ignore case
            WsId = Ws() is { Code: "fr" } && random.Next(2) == 0 ? "FR" : Ws(),
            Name = "ws",
            Abbreviation = "ws",
            Font = "Arial",
            Type = random.Next(2) == 0 ? WritingSystemType.Vernacular : WritingSystemType.Analysis
        };
    }

    /// <summary>Records the SQL that runs between this interceptor and <see cref="End"/>, which is what updates the index.</summary>
    private class IndexUpdateRecorder : IProjectedEntityInterceptor
    {
        public List<string> Statements { get; } = [];
        public IProjectedEntityInterceptor End { get; } = new Stop();

        public ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch batch)
        {
            // SQLite marks the statements that the full-text table runs itself with "--"
            raw.sqlite3_trace(Handle(batch), (_, sql) => { if (!sql.StartsWith("--")) Statements.Add(sql.TrimStart()); }, null);
            return ValueTask.CompletedTask;
        }

        private static sqlite3 Handle(ProjectedEntityBatch batch) => ((SqliteConnection)batch.DbContext.Database.GetDbConnection()).Handle!;

        private class Stop : IProjectedEntityInterceptor
        {
            public ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch batch)
            {
                raw.sqlite3_trace(Handle(batch), (strdelegate_trace?)null, null);
                return ValueTask.CompletedTask;
            }
        }
    }

    /// <summary>Runs after the index was written, inside the save's transaction.</summary>
    private class FailingSave : IProjectedEntityInterceptor
    {
        public class Failure : Exception;

        public bool Fail { get; set; }

        public ValueTask OnProjectedEntitiesChanged(ProjectedEntityBatch batch) => Fail ? throw new Failure() : ValueTask.CompletedTask;
    }
}
