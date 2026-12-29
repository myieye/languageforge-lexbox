using MiniLcm.Filtering;
using Xunit.Abstractions;

namespace LcmCrdt.Tests.MiniLcmTests;

public class GlossRowTests(ITestOutputHelper output) : GlossRowTestsBase
{
    private readonly MiniLcmApiFixture _fixture = new();

    public override async Task InitializeAsync()
    {
        _fixture.LogTo(output);
        await _fixture.InitializeAsync();
        await base.InitializeAsync();
    }

    protected override Task<IMiniLcmApi> NewApi()
    {
        return Task.FromResult<IMiniLcmApi>(_fixture.Api);
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    private async Task<Entry> Word(string headword, params string[] glosses) => await Api.CreateEntry(new Entry
    {
        Id = Guid.NewGuid(), LexemeForm = { ["en"] = headword }, Senses = [.. glosses.Select(g => new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = g } })],
    });

    private async Task<string[]> Rows(string? filter = null) =>
        await Api.GetGlossRows(null, new GlossRowOptions(Filter: filter is null ? null : new EntryFilter { GridifyFilter = filter }))
            .Select(r => $"{r.Entry.Senses.Single(s => s.Id == r.SenseId).Gloss["en"]}/{r.Entry.LexemeForm["en"]}").ToArrayAsync();

    [Fact]
    public async Task UndoingAMerge_PutsTheRowsBack()
    {
        var (source, target) = (await Word("nyumba", "house", "dwell"), await Word("khomo", "home"));
        var result = target.Copy();
        result.Senses[0].Gloss["en"] = "home; house";
        await Api.MergeEntries(source, target, result, new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });
        (await Rows()).Should().Equal("dwell/khomo", "home; house/khomo");

        await Api.UndoMergeEntries(source.Id);

        (await Rows()).Should().Equal("dwell/nyumba", "home/khomo", "house/nyumba");
    }

    [Fact]
    public async Task CommentFilters_ListAllMeaningsOfTheWord()
    {
        var word = await Word("nyumba", "house", "dwell");
        await Word("khomo", "home");
        await _fixture.GetService<CurrentProjectService>().UpdateLastUser("Someone", "someone");
        var thread = await _fixture.Api.CreateCommentThread(CommentTests.NewThread(SubjectType.Entry, word.Id), new UserComment { Id = Guid.NewGuid(), Text = "why?" });

        (await Rows("CommentThreads!=null")).Should().Equal("dwell/nyumba", "house/nyumba");
        (await Rows("OpenCommentThreads!=null")).Should().Equal("dwell/nyumba", "house/nyumba");
        (await Rows("UnreadComments!=null")).Should().BeEmpty("the user wrote it");

        await _fixture.Api.SetCommentThreadStatus(thread.Id, ThreadStatus.Closed);
        (await Rows("OpenCommentThreads!=null")).Should().BeEmpty();
    }

    [Fact]
    public async Task RowsHaveTheLinksAndCustomTextsOfTheirWord()
    {
        var field = new CustomFieldDefinition
        {
            Id = CustomFieldDefinition.MakeId(CustomFieldClass.Sense, CustomFieldType.PlainMultiText, "Speaker"), Class = CustomFieldClass.Sense,
            Type = CustomFieldType.PlainMultiText, Name = "Speaker", Label = "Speaker", WsSelector = -3, ValuesAreSynced = true,
        };
        await _fixture.Api.CreateCustomFieldDefinition(field);
        var main = await Word("khomo", "home");
        await Api.CreateEntry(new Entry
        {
            Id = Guid.NewGuid(), LexemeForm = { ["en"] = "homo" }, VariantOf = [new Variant { VariantEntryId = Guid.Empty, MainEntryId = main.Id }],
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { ["en"] = "a home" }, CustomFields = new() { Texts = { [field.Id] = new() { ["en"] = new RichString("Ann", "en") } } } }],
        });

        var rows = await Api.GetGlossRows().ToArrayAsync();

        foreach (var row in rows) row.Entry.Should().BeEquivalentTo(await Api.GetEntry(row.Entry.Id));
        rows[0].Entry.VariantOf.Should().ContainSingle().Which.MainHeadword.Should().Be("khomo");
        rows[0].Entry.Senses[0].CustomFields!.Texts[field.Id]["en"].GetPlainText().Should().Be("Ann");
    }
}
