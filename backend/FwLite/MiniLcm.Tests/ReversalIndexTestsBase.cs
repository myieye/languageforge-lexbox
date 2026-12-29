using System.Text;

namespace MiniLcm.Tests;

/// <summary>What a screen reads of a reversal index: the indexes, the order and search, and the rows.</summary>
public abstract class ReversalIndexTestsBase : MiniLcmTestBase
{
    /// <summary>Creates a reversal entry the way it gets into this kind of project, after the others of its parent</summary>
    protected abstract Task<Guid> CreateReversalEntry(string index, MultiString form, Guid? parentId = null, params Guid[] senseIds);

    private Task<Guid> CreateReversalEntry(string index, string form, Guid? parentId = null, params Guid[] senseIds) =>
        CreateReversalEntry(index, new MultiString { { index, form } }, parentId, senseIds);

    private async Task<Entry> CreateWord(string lexemeForm, params string[] glosses) => await Api.CreateEntry(new Entry
    {
        LexemeForm = { { "en", lexemeForm } },
        Senses = [.. glosses.Select(g => new Sense { Gloss = { { "en", g } } })]
    });

    private async Task<string?[]> Find(string index, string? query = null, bool matchDiacritics = false)
    {
        var rows = await Api.GetReversalIndexRows(index, await Api.FindReversalEntries(index, query, matchDiacritics));
        return [.. rows.Select(r => r.Text?.Normalize(NormalizationForm.FormC))];
    }

    [Fact]
    public async Task AProjectWithoutReversalEntriesHasNoIndexes()
    {
        (await Api.GetReversalIndexes()).Should().BeEmpty();
        (await Api.FindReversalEntries("en")).Should().BeEmpty();
        (await Api.GetReversalIndexRows("en", [Guid.NewGuid()])).Should().BeEmpty();
    }

    [Fact]
    public async Task CountsTheEntriesOfEachIndex()
    {
        var fruit = await CreateReversalEntry("en", "fruit");
        await CreateReversalEntry("en", "apple", fruit);
        await CreateReversalEntry("es", "fruta");

        (await Api.GetReversalIndexes()).Should().Equal(new ReversalIndex("en", 2), new ReversalIndex("es", 1));
    }

    [Fact]
    public async Task SortsTopLevelEntries_AndPutsThoseWithoutTextLast()
    {
        var pear = await CreateReversalEntry("en", "pear");
        await CreateReversalEntry("en", []);
        await CreateReversalEntry("en", "Banana");
        await CreateReversalEntry("en", "apple");
        await CreateReversalEntry("en", "a subentry", pear);
        await CreateReversalEntry("es", "albaricoque");

        (await Find("en")).Should().Equal("apple", "Banana", "pear", null);
        (await Find("EN")).Should().Equal("apple", "Banana", "pear", null);
    }

    [Fact]
    public async Task EntriesWithTheSameTextStaySeparate()
    {
        var ids = new[] { await CreateReversalEntry("en", "bank"), await CreateReversalEntry("en", "bank") };

        (await Api.FindReversalEntries("en")).Should().BeEquivalentTo(ids);
    }

    [Fact]
    public async Task SearchPutsTheBestMatchFirst()
    {
        await CreateReversalEntry("en", "ago");
        await CreateReversalEntry("en", "to go");
        await CreateReversalEntry("en", "goat");
        await CreateReversalEntry("en", "go");
        await CreateReversalEntry("en", "come");

        (await Find("en", " GO ")).Should().Equal("go", "goat", "to go", "ago");
        (await Find("en", "xyz")).Should().BeEmpty();
    }

    [Fact]
    public async Task ALetterAfterAnAccentIsNotTheStartOfAWord()
    {
        await CreateReversalEntry("en", "cafe\u0301tiere");
        await CreateReversalEntry("en", "z tiere");

        (await Find("en", "tiere")).Should().Equal("z tiere", "caf\u00e9tiere");
    }

    [Fact]
    public async Task ASubentryIsFoundThroughItsTopLevelEntry()
    {
        var fruit = await CreateReversalEntry("en", "fruit");
        var citrus = await CreateReversalEntry("en", "citrus", fruit);
        await CreateReversalEntry("en", "lime", citrus);
        await CreateReversalEntry("en", "lime (mineral)");
        await CreateReversalEntry("en", "lime");
        await CreateReversalEntry("en", "stone");

        (await Find("en", "lime")).Should().Equal("lime", "fruit", "lime (mineral)");
    }

    [Fact]
    public async Task SearchIgnoresDiacriticsUnlessAskedTo_HoweverTheyAreTyped()
    {
        await CreateReversalEntry("es", "caf\u00e9");
        await CreateReversalEntry("es", "cafe");

        (await Find("es", "cafe")).Should().BeEquivalentTo("caf\u00e9", "cafe");
        foreach (var query in new[] { "caf\u00e9", "cafe\u0301" })
            (await Find("es", query, matchDiacritics: true)).Should().Equal("caf\u00e9");
    }

    [Theory]
    [InlineData("\u062A\u0641\u0627\u062D", "\u062A\u0641")]
    [InlineData("\u82F9\u679C", "\u679C")]
    public async Task SearchFindsOtherScripts(string form, string query)
    {
        await CreateReversalEntry("en", form);

        (await Find("en", query)).Should().Equal(form);
    }

    [Fact]
    public async Task RowsHoldSubentriesInOrder()
    {
        var fruit = await CreateReversalEntry("en", "fruit");
        var pear = await CreateReversalEntry("en", "pear", fruit);
        var apple = await CreateReversalEntry("en", "apple", fruit);
        var redApple = await CreateReversalEntry("en", "red apple", apple);

        var row = (await Api.GetReversalIndexRows("en", [fruit])).Should().ContainSingle().Subject;

        row.Id.Should().Be(fruit);
        row.Subentries.Select(s => s.Id).Should().Equal(pear, apple);
        row.Subentries[1].Subentries.Select(s => s.Id).Should().Equal(redApple);
        row.Subentries[0].Subentries.Should().BeEmpty();
    }

    [Fact]
    public async Task RowsHoldTheWordsOfEachEntryInOrder()
    {
        var tree = await CreateWord("mti", "tree", "wood");
        var log = await CreateWord("gogo", "log");
        var id = await CreateReversalEntry("en", "wood", null, tree.Senses[1].Id, log.Senses[0].Id, tree.Senses[0].Id);

        var words = (await Api.GetReversalIndexRows("en", [id])).Single().Words;

        words.Select(w => (w.EntryId, w.SenseId, w.LexemeForm["en"], w.Gloss["en"])).Should().Equal(
            (tree.Id, tree.Senses[1].Id, "mti", "wood"),
            (log.Id, log.Senses[0].Id, "gogo", "log"),
            (tree.Id, tree.Senses[0].Id, "mti", "tree"));
        words.Should().OnlyContain(w => w.MorphType == MorphTypeKind.Stem);
    }

    [Fact]
    public async Task AWordHasWhatItsHeadwordNeeds()
    {
        await CreateWord("bank", "shore");
        var word = await Api.CreateEntry(new Entry
        {
            LexemeForm = { { "en", "bank" } },
            CitationForm = { { "en", "banking" } },
            MorphType = MorphTypeKind.Suffix,
            Senses = [new Sense { Gloss = { { "en", "money" } }, Definition = { { "en", new RichString("place for money", "en") } } }],
        });
        var stored = (await Api.GetEntry(word.Id))!;
        var id = await CreateReversalEntry("en", "bank", null, word.Senses[0].Id);

        (await Api.GetReversalIndexRows("en", [id])).Single().Words.Should().ContainSingle().Which.Should().BeEquivalentTo(new ReversalWord
        {
            EntryId = stored.Id,
            SenseId = stored.Senses[0].Id,
            LexemeForm = stored.LexemeForm,
            CitationForm = stored.CitationForm,
            MorphType = stored.MorphType,
            HomographNumber = stored.HomographNumber,
            Gloss = stored.Senses[0].Gloss,
            Definition = stored.Senses[0].Definition,
        });
    }

    [Fact]
    public async Task DeletedWordsAreLeftOut_AndTheEntryStays()
    {
        var word = await CreateWord("mti", "tree", "wood");
        var id = await CreateReversalEntry("en", "tree", null, word.Senses[0].Id, word.Senses[1].Id);

        await Api.DeleteSense(word.Id, word.Senses[0].Id);
        (await Api.GetReversalIndexRows("en", [id])).Single().Words.Should().ContainSingle().Which.SenseId.Should().Be(word.Senses[1].Id);

        await Api.DeleteEntry(word.Id);
        (await Api.GetReversalIndexRows("en", [id])).Single().Words.Should().BeEmpty();
        (await Find("en")).Should().Equal("tree");
    }

    [Fact]
    public async Task AnEntryWithTextOnlyInAnotherWritingSystemShowsThat_AndIsFoundByIt()
    {
        var id = await CreateReversalEntry("en", new MultiString { { "es", "fruta" } });
        await CreateReversalEntry("en", "apple");

        var row = (await Api.GetReversalIndexRows("en", [id])).Single();
        row.Text.Should().Be("fruta");
        row.TextWritingSystem.Should().Be(new WritingSystemId("es"));
        (await Find("en", "fruta")).Should().Equal("fruta");
        (await Api.GetReversalIndexRows("en", await Api.FindReversalEntries("en", "apple"))).Single().TextWritingSystem.Should().BeNull();
    }

    /// <summary>The list asks for the rows it shows, and entries can be gone by then</summary>
    [Fact]
    public async Task RowsComeInTheAskedOrder_WithoutMissingOnesOrOtherIndexes()
    {
        var a = await CreateReversalEntry("en", "a");
        var b = await CreateReversalEntry("en", "b");
        var spanish = await CreateReversalEntry("es", "c");

        (await Api.GetReversalIndexRows("en", [b, Guid.NewGuid(), spanish, a])).Select(r => r.Id).Should().Equal(b, a);
        (await Api.GetReversalIndexRows("en", [])).Should().BeEmpty();
    }
}
