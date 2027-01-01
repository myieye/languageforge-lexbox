using System.Diagnostics;
using MiniLcm.SyncHelpers;
using MiniLcm.Tests.AutoFakerHelpers;
using Moq;
using Soenneker.Utils.AutoBogus;

namespace MiniLcm.Tests;

/// <summary>
/// FwHeadless skips Send/Receive when a sync reports 0 FwData changes, so every write must be counted.
/// </summary>
public class SyncChangeCountTests
{
    private static readonly AutoFaker AutoFaker = new(AutoFakerDefault.MakeConfig(["en", "fr"], repeatCount: 2));

    private readonly Mock<IMiniLcmApi> _api = new();

    private void AssertEveryWriteWasCounted(int changes)
    {
        string[] writes = [.. _api.Invocations.Select(i => i.Method.Name).Where(name => name is not (nameof(IMiniLcmApi.GetEntry) or nameof(IMiniLcmApi.GetWritingSystems)))];
        writes.Should().NotBeEmpty();
        changes.Should().Be(writes.Length, "each write is one change: {0}", string.Join(", ", writes));
    }

    public static TheoryData<string, Action<Sense>> SenseEdits => new()
    {
        { "gloss", s => s.Gloss["en"] = "edited" },
        { "definition", s => s.Definition["en"] = new RichString("edited") },
        { "part of speech", s => s.PartOfSpeechId = Guid.NewGuid() },
        { "no part of speech", s => s.PartOfSpeechId = null },
        { "part of speech and gloss", s => { s.PartOfSpeechId = Guid.NewGuid(); s.Gloss["en"] = "edited"; } },
        { "added semantic domain", s => s.SemanticDomains.Add(AutoFaker.Generate<SemanticDomain>()) },
        { "removed semantic domain", s => s.SemanticDomains.RemoveAt(0) },
        { "added example", s => s.ExampleSentences.Add(AutoFaker.Generate<ExampleSentence>()) },
        { "removed example", s => s.ExampleSentences.RemoveAt(0) },
        { "reordered examples", s => s.ExampleSentences.Reverse() },
        { "example sentence", s => s.ExampleSentences[0].Sentence["en"] = new RichString("edited") },
        { "example reference", s => s.ExampleSentences[0].Reference = new RichString("edited") },
        { "added translation", s => s.ExampleSentences[0].Translations.Add(AutoFaker.Generate<Translation>()) },
        { "removed translation", s => s.ExampleSentences[0].Translations.RemoveAt(0) },
        { "translation", s => s.ExampleSentences[0].Translations[0].Text["en"] = new RichString("edited") },
        { "added picture", s => s.Pictures.Add(AutoFaker.Generate<Picture>()) },
        { "removed picture", s => s.Pictures.RemoveAt(0) },
        { "reordered pictures", s => s.Pictures.Reverse() },
        { "picture caption", s => s.Pictures[0].Caption["en"] = new RichString("edited") },
    };

    [Theory]
    [MemberData(nameof(SenseEdits))]
    public async Task SenseEdit(string name, Action<Sense> edit)
    {
        _ = name;
        var before = AutoFaker.Generate<Entry>();
        var after = before.Copy();
        edit(after.Senses[0]);

        AssertEveryWriteWasCounted(await EntrySync.SyncFull(before, after, _api.Object));
    }

    public static TheoryData<string, Action<Entry>> EntryEdits => new()
    {
        { "lexeme form", e => e.LexemeForm["en"] = "edited" },
        { "citation form", e => e.CitationForm["en"] = "edited" },
        { "literal meaning", e => e.LiteralMeaning["en"] = new RichString("edited") },
        { "note", e => e.Note["en"] = new RichString("edited") },
        { "homograph number", e => e.HomographNumber++ },
        { "added sense", e => e.Senses.Add(AutoFaker.Generate<Sense>()) },
        { "removed sense", e => e.Senses.RemoveAt(0) },
        { "reordered senses", e => e.Senses.Reverse() },
        { "example moved to another sense", e => { e.Senses[1].ExampleSentences.Add(e.Senses[0].ExampleSentences[0]); e.Senses[0].ExampleSentences.RemoveAt(0); } },
        { "picture moved to another sense", e => { e.Senses[1].Pictures.Add(e.Senses[0].Pictures[0]); e.Senses[0].Pictures.RemoveAt(0); } },
        { "added complex form type", e => e.ComplexFormTypes.Add(AutoFaker.Generate<ComplexFormType>()) },
        { "removed complex form type", e => e.ComplexFormTypes.RemoveAt(0) },
        { "added publication", e => e.PublishIn.Add(AutoFaker.Generate<Publication>()) },
        { "removed publication", e => e.PublishIn.RemoveAt(0) },
        { "added component", e => e.Components.Add(AutoFaker.Generate<ComplexFormComponent>()) },
        { "removed component", e => e.Components.RemoveAt(0) },
        { "reordered components", e => e.Components.Reverse() },
        { "added complex form", e => e.ComplexForms.Add(AutoFaker.Generate<ComplexFormComponent>()) },
        { "removed complex form", e => e.ComplexForms.RemoveAt(0) },
    };

    [Theory]
    [MemberData(nameof(EntryEdits))]
    public async Task EntryEdit(string name, Action<Entry> edit)
    {
        _ = name;
        var before = AutoFaker.Generate<Entry>();
        var after = before.Copy();
        edit(after);

        AssertEveryWriteWasCounted(await EntrySync.SyncFull(before, after, _api.Object));
    }

    [Fact]
    public async Task SenseMovedToNewEntryWithNewPartOfSpeech()
    {
        var oldEntry = AutoFaker.Generate<Entry>();
        var newEntry = AutoFaker.Generate<Entry>();
        var moved = oldEntry.Senses[0].Copy();
        moved.PartOfSpeechId = Guid.NewGuid();
        newEntry.Senses.Add(moved);
        _api.Setup(a => a.CreateEntry(It.IsAny<Entry>(), It.IsAny<CreateEntryOptions>()))
            .ReturnsAsync((Entry e, CreateEntryOptions _) => e with { Components = [], ComplexForms = [] });

        AssertEveryWriteWasCounted(await EntrySync.SyncFull([oldEntry], [newEntry], _api.Object));
    }

    [Fact]
    public async Task PartsOfSpeech()
    {
        AssertEveryWriteWasCounted(await PartOfSpeechSync.Sync(
            [.. AddedRemovedAndEdited<PartOfSpeech>(out var after, p => p.Name["en"] = "edited")], after, _api.Object));
    }

    [Fact]
    public async Task SemanticDomains()
    {
        AssertEveryWriteWasCounted(await SemanticDomainSync.Sync(
            [.. AddedRemovedAndEdited<SemanticDomain>(out var after, d => d.OcmCodes = "edited")], after, _api.Object));
    }

    [Fact]
    public async Task ComplexFormTypes()
    {
        AssertEveryWriteWasCounted(await ComplexFormTypeSync.Sync(
            [.. AddedRemovedAndEdited<ComplexFormType>(out var after, t => t.Name["en"] = "edited")], after, _api.Object));
    }

    [Fact]
    public async Task Publications()
    {
        AssertEveryWriteWasCounted(await PublicationSync.Sync(
            [.. AddedRemovedAndEdited<Publication>(out var after, p => p.Name["en"] = "edited")], after, _api.Object));
    }

    [Fact]
    public async Task MorphTypes()
    {
        var before = CanonicalMorphTypes.All.Values.Skip(1).ToArray();
        var after = CanonicalMorphTypes.All.Values.Select(m => m.Copy()).ToArray();
        after[1].Prefix = "edited";

        AssertEveryWriteWasCounted(await MorphTypeSync.Sync(before, after, _api.Object));
    }

    [Fact]
    public async Task WritingSystems()
    {
        WritingSystem Ws(string id, double order) => new()
        {
            Id = Guid.NewGuid(), WsId = id, Name = id, Abbreviation = id, Font = "Arial", Type = WritingSystemType.Analysis, Order = order
        };
        var before = new[] { Ws("en", 1), Ws("fr", 2), Ws("es", 3) };
        _api.Setup(a => a.GetWritingSystems()).ReturnsAsync(new WritingSystems { Analysis = before });
        // es is removed (never synced), de added, en and fr swapped, fr edited
        var after = new[] { Ws("fr", 1) with { Abbreviation = "edited" }, Ws("en", 2), Ws("de", 3) };

        AssertEveryWriteWasCounted(await WritingSystemSync.Sync(before, after, _api.Object));
    }

    private static T[] AddedRemovedAndEdited<T>(out T[] after, Action<T> edit) where T : class, IObjectWithId<T>
    {
        var before = AutoFaker.Generate<T>(2)!.ToArray();
        var edited = before[0].Copy();
        edit(edited);
        after = [edited, AutoFaker.Generate<T>()];
        return before;
    }

    /// <summary>Comparing each word with all others takes more than ten seconds for these</summary>
    [Fact]
    public async Task ComparingAVeryLargeDictionary_TakesLittleTime()
    {
        Entry[] entries = [.. Enumerable.Range(0, 100_000).Select(_ => new Entry { Id = Guid.NewGuid() })];
        var watch = Stopwatch.StartNew();

        (await EntrySync.SyncFull(entries, entries, _api.Object)).Should().Be(0);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(6));
    }
}
