using System.Text.Json;
using LcmCrdt.Changes;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Core;
using SIL.Harmony.Db;

namespace LcmCrdt.Tests.MiniLcmTests;

public class CustomFieldTests : MiniLcmTestBase
{
    private readonly MiniLcmApiFixture _fixture = new();
    private readonly CustomFieldDefinition _onEntry = Field(CustomFieldClass.Entry);
    private readonly CustomFieldDefinition _onSense = Field(CustomFieldClass.Sense);
    private readonly CustomFieldDefinition _onExample = Field(CustomFieldClass.ExampleSentence);

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        return _fixture.Api;
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        foreach (var field in new[] { _onEntry, _onSense, _onExample }) await BaseApi.CreateCustomFieldDefinition(field);
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    private static CustomFieldDefinition Field(string @class) => new()
    {
        Id = CustomFieldDefinition.MakeId(@class, CustomFieldType.PlainMultiText, "Speaker"),
        Class = @class, Type = CustomFieldType.PlainMultiText, Name = "Speaker", Label = "Speaker", Help = "Who said it", WsSelector = -3, ValuesAreSynced = true
    };

    private static CustomFieldValues Values(CustomFieldDefinition field, string text) => new() { Texts = { [field.Id] = new() { ["en"] = new RichString(text, "en") } } };

    private Entry NewEntry() => new()
    {
        Id = Guid.NewGuid(), LexemeForm = { ["en"] = "word" }, CustomFields = Values(_onEntry, "entry"),
        Senses =
        [
            new Sense
            {
                Id = Guid.NewGuid(), Gloss = { ["en"] = "gloss" }, CustomFields = Values(_onSense, "sense"),
                ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), CustomFields = Values(_onExample, "example") }]
            }
        ]
    };

    private static string[] Texts(Entry entry) =>
        [.. new IHasCustomFields[] { entry, entry.Senses[0], entry.Senses[0].ExampleSentences[0] }.Select(o => string.Join(",", o.CustomFields!.Texts.Values.SelectMany(t => t.Values)))];

    [Theory, InlineData(false), InlineData(true)]
    public async Task CreateEntry_KeepsTheValuesOnEveryLevel(bool bulk)
    {
        var entry = NewEntry();
        if (bulk) await Api.BulkCreateEntries(new[] { entry }.ToAsyncEnumerable());
        else await Api.CreateEntry(entry);
        Texts((await Api.GetEntry(entry.Id))!).Should().Equal("entry", "sense", "example");
        Texts((await Api.GetAllEntries().ToArrayAsync()).Single()).Should().Equal("entry", "sense", "example");

        // An older app drops what it doesn't know from the change that creates the object
        var changes = await ((ICrdtDbContext)_fixture.DbContext).Commits.SelectMany(c => c.ChangeEntities).Select(c => c.Change).ToArrayAsync();
        changes.Where(c => c is CreateEntryChange or CreateSenseChange or CreateExampleSentenceChange).Should().HaveCount(3)
            .And.OnlyContain(c => !JsonSerializer.Serialize(c, _fixture.HarmonyConfig.JsonSerializerOptions).Contains(nameof(IHasCustomFields.CustomFields)));
        var commit = (await ((ICrdtDbContext)_fixture.DbContext).Commits.Include(c => c.ChangeEntities).ToArrayAsync()).Single(c => c.ChangeEntities.Any(e => e.Change is CreateEntryChange));
        commit.ChangeEntities.Count(c => c.Change is ISetCustomFieldTextChange).Should().Be(3, "they belong to the same commit");
    }

    [Fact]
    public async Task CreateSenseAndExample_KeepTheValues()
    {
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" } });
        var sense = await Api.CreateSense(entry.Id, new Sense { Id = Guid.NewGuid(), CustomFields = Values(_onSense, "sense") });
        var example = await Api.CreateExampleSentence(entry.Id, sense.Id, new ExampleSentence { CustomFields = Values(_onExample, "example") });
        sense.CustomFields.Should().BeEquivalentTo(Values(_onSense, "sense"));
        example.CustomFields.Should().BeEquivalentTo(Values(_onExample, "example"));
    }

    [Fact]
    public async Task BulkCreate_LeavesOutValuesOfUnknownFields()
    {
        await BaseApi.DeleteCustomFieldDefinition(_onSense.Id);
        var entry = NewEntry();
        await Api.BulkCreateEntries(new[] { entry }.ToAsyncEnumerable());
        Texts((await Api.GetEntry(entry.Id))!).Should().Equal("entry", "", "example");
        (await ((ICrdtDbContext)_fixture.DbContext).Commits.SelectMany(c => c.ChangeEntities).ToArrayAsync()).Count(c => c.Change is ISetCustomFieldTextChange).Should().Be(2);
    }

    [Fact]
    public async Task ObjectsWithoutValues_AreReadWithAnEmptyMap()
    {
        var entry = NewEntry();
        entry.CustomFields = entry.Senses[0].CustomFields = entry.Senses[0].ExampleSentences[0].CustomFields = null;
        await Api.CreateEntry(entry);
        Texts((await Api.GetEntry(entry.Id))!).Should().Equal("", "", "");
    }

    [Fact]
    public async Task UpdateEntry_ChangesValuesOnEveryLevel()
    {
        var before = await Api.CreateEntry(NewEntry());
        var after = before.Copy();
        after.CustomFields = Values(_onEntry, "new entry");
        after.Senses[0].CustomFields = new();
        after.Senses[0].ExampleSentences[0].CustomFields!.Texts[_onExample.Id]["fr"] = new RichString("exemple", "fr");
        Texts(await Api.UpdateEntry(before, after)).Should().Equal("new entry", "", "example,exemple");
        await _fixture.DataModel.RegenerateSnapshots();
        Texts((await Api.GetEntry(before.Id))!).Should().Equal("new entry", "", "example,exemple");
    }

    /// <summary>What an older plugin sends: it doesn't know the values, so it can't mean to clear them</summary>
    [Theory, InlineData(false), InlineData(true)]
    public async Task UpdateEntry_WithoutTheValues_KeepsThem(bool alsoMissingBefore)
    {
        var before = await Api.CreateEntry(NewEntry());
        if (alsoMissingBefore) before = WithoutValues(before);
        var after = WithoutValues(before);
        after.LexemeForm["en"] = "changed";
        after.Senses[0].Gloss["en"] = "changed";
        after.Senses[0].ExampleSentences[0].Reference = new RichString("changed", "en");
        var updated = await Api.UpdateEntry(before, after);
        updated.Senses[0].Gloss["en"].Should().Be("changed");
        Texts(updated).Should().Equal("entry", "sense", "example");

        static Entry WithoutValues(Entry entry)
        {
            entry = entry.Copy();
            entry.CustomFields = entry.Senses[0].CustomFields = entry.Senses[0].ExampleSentences[0].CustomFields = null;
            return entry;
        }
    }

    [Fact]
    public async Task Definitions_AreCreatedChangedAndDeleted()
    {
        var number = Field(CustomFieldClass.Sense) with { Id = CustomFieldDefinition.MakeId("LexSense", "Integer", "Age"), Name = "Age", Type = "Integer", ValuesAreSynced = false };
        await BaseApi.CreateCustomFieldDefinition(number);
        (await Api.GetCustomFieldDefinitions().ToArrayAsync()).Should().BeEquivalentTo([_onEntry, _onSense, _onExample, number]);

        await BaseApi.CreateCustomFieldDefinition(number with { Label = "a second create changes nothing", ListId = Guid.NewGuid() });
        var changed = number with { Label = "Years", Help = null, WsSelector = 7, DestinationClass = "CmPossibility", ListId = Guid.NewGuid(), ValuesAreSynced = true };
        await BaseApi.UpdateCustomFieldDefinition(changed with { Name = "not changed", Type = "not changed", Class = "not changed" });
        (await Api.GetCustomFieldDefinitions().SingleAsync(f => f.Id == number.Id)).Should().BeEquivalentTo(changed);

        await BaseApi.UpdateCustomFieldDefinition(changed with { DestinationClass = null, ListId = null });
        (await Api.GetCustomFieldDefinitions().SingleAsync(f => f.Id == number.Id)).Should().BeEquivalentTo(changed with { DestinationClass = null, ListId = null });

        await BaseApi.DeleteCustomFieldDefinition(number.Id);
        (await Api.GetCustomFieldDefinitions().ToArrayAsync()).Should().BeEquivalentTo([_onEntry, _onSense, _onExample]);
    }
}
