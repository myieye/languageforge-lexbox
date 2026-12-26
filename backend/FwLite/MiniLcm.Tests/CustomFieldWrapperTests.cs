using FluentValidation;
using MiniLcm.Tests.Helpers;
using Moq;
using SystemTextJsonPatch.Operations;

namespace MiniLcm.Tests;

public class CustomFieldWrapperTests
{
    private readonly Mock<IMiniLcmApi> _inner = new();
    private readonly IMiniLcmApi _api;
    private readonly CustomFieldDefinition _single = Field(CustomFieldClass.Sense, CustomFieldType.SingleText);
    private readonly CustomFieldDefinition _plain = Field(CustomFieldClass.Sense, CustomFieldType.PlainMultiText);
    private readonly CustomFieldDefinition _date = Field(CustomFieldClass.Sense, "GenDate");
    private readonly CustomFieldDefinition _onEntry = Field(CustomFieldClass.Entry, CustomFieldType.PlainMultiText);

    public CustomFieldWrapperTests()
    {
        _api = TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(_inner.Object, null!);
        _inner.Setup(api => api.GetCustomFieldDefinitions()).Returns(() => new[] { _single, _plain, _date, _onEntry }.ToAsyncEnumerable());
    }

    private static CustomFieldDefinition Field(string @class, string type) => new()
    {
        Id = CustomFieldDefinition.MakeId(@class, type, "Test"), Class = @class, Type = type, Name = "Test", Label = "Test"
    };

    private static CustomFieldValues Values(CustomFieldDefinition field, string ws, string textWs) =>
        new() { Texts = { [field.Id] = new() { [ws] = new RichString("text", textWs) } } };

    private static CustomFieldValues Values(CustomFieldDefinition field) => Values(field, "en", "en");

    public static TheoryData<string> DefinitionWrites() => ["create", "update", "delete"];

    private Task Write(IMiniLcmApi api, string write) => write switch
    {
        "create" => api.CreateCustomFieldDefinition(_plain),
        "update" => api.UpdateCustomFieldDefinition(_plain),
        _ => api.DeleteCustomFieldDefinition(_plain.Id)
    };

    [Theory]
    [MemberData(nameof(DefinitionWrites))]
    public async Task DefinitionsAreOnlyWrittenByTheSync(string write)
    {
        await FluentActions.Awaiting(() => Write(_api, write)).Should().ThrowAsync<ValidationException>();
        await FluentActions.Awaiting(() => Write(TestMiniLcmWrappers.CreateValidationFactory().Create(_inner.Object), write)).Should().ThrowAsync<ValidationException>();
        _inner.Invocations.Should().BeEmpty();

        await Write(TestMiniLcmWrappers.CreateValidationFactory().CreateForSync(_inner.Object), write);
        _inner.Invocations.Should().ContainSingle();
    }

    [Fact]
    public async Task SetTexts_ReachesTheApiNormalized()
    {
        IReadOnlyList<CustomFieldText>? written = null;
        var (entryId, senseId) = (Guid.NewGuid(), Guid.NewGuid());
        _inner.Setup(api => api.SetCustomFieldTexts<Sense>(entryId, senseId, It.IsAny<IReadOnlyList<CustomFieldText>>()))
            .Callback((Guid _, Guid _, IReadOnlyList<CustomFieldText> texts) => written = texts);
        await _api.SetCustomFieldTexts<Sense>(entryId, senseId, [new(_plain.Id, "en", new RichString(NfcTestData.Nfc)), new(_date.Id, "en", null)]);
        written.Should().BeEquivalentTo([new CustomFieldText(_plain.Id, "en", new RichString(NfcTestData.Nfd, "en")), new CustomFieldText(_date.Id, "en", null)]);
    }

    [Fact]
    public async Task CreateEntry_NormalizesTheTextsOnEveryLevel()
    {
        Entry? created = null;
        _inner.Setup(api => api.CreateEntry(It.IsAny<Entry>(), It.IsAny<CreateEntryOptions?>())).Callback((Entry e, CreateEntryOptions? _) => created = e);
        var example = Field(CustomFieldClass.ExampleSentence, CustomFieldType.PlainMultiText);
        _inner.Setup(api => api.GetCustomFieldDefinitions()).Returns(() => new[] { _plain, _onEntry, example }.ToAsyncEnumerable());
        CustomFieldValues Nfc(CustomFieldDefinition field) => new() { Texts = { [field.Id] = new() { ["en"] = new RichString(NfcTestData.Nfc) } } };
        await _api.CreateEntry(new Entry
        {
            Id = Guid.NewGuid(), LexemeForm = { ["en"] = "test" }, CustomFields = Nfc(_onEntry),
            Senses = [new Sense { Id = Guid.NewGuid(), CustomFields = Nfc(_plain), ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid(), CustomFields = Nfc(example) }] }]
        });
        foreach (var obj in new IHasCustomFields[] { created!, created!.Senses[0], created.Senses[0].ExampleSentences[0] })
            obj.CustomFields!.Texts.Values.Single()["en"].GetPlainText().Should().Be(NfcTestData.Nfd);
    }

    public static TheoryData<string> WaysToWrite() => ["set", "create sense", "create entry", "update sense", "update entry"];

    private Task WriteToSense(string way, CustomFieldValues values)
    {
        var before = new Sense { Id = Guid.NewGuid(), CustomFields = new() };
        var after = before.Copy();
        after.CustomFields = values;
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "test" }, CustomFields = new(), Senses = [before] };
        return way switch
        {
            "set" => _api.SetCustomFieldTexts<Sense>(entry.Id, before.Id, CustomFieldValues.All(values)),
            "create sense" => _api.CreateSense(entry.Id, after),
            "create entry" => _api.CreateEntry(entry with { Senses = [after] }),
            "update sense" => _api.UpdateSense(entry.Id, before, after),
            _ => _api.UpdateEntry(entry, entry with { Senses = [after] })
        };
    }

    [Theory]
    [MemberData(nameof(WaysToWrite))]
    public async Task TextsThatFieldWorksCouldNotHold_AreRefused(string way)
    {
        await FluentActions.Awaiting(() => WriteToSense(way, Values(_onEntry))).Should().ThrowAsync<ValidationException>().WithMessage("*no custom field*");
        await FluentActions.Awaiting(() => WriteToSense(way, Values(_date))).Should().ThrowAsync<ValidationException>().WithMessage("*GenDate*");
        await FluentActions.Awaiting(() => WriteToSense(way, Values(_single, "en", "fr"))).Should().ThrowAsync<ValidationException>().WithMessage("*starts in 'fr'*");
        _inner.Invocations.Should().OnlyContain(i => i.Method.Name == nameof(IMiniLcmApi.GetCustomFieldDefinitions));

        await WriteToSense(way, Values(_single, "en", "en"));
        await WriteToSense(way, Values(_plain, "en", "fr"));
    }

    [Theory]
    [MemberData(nameof(WaysToWrite))]
    public async Task ASingleTextStartsWithItsFirstPartThatHasText(string way)
    {
        CustomFieldValues StartsEmpty(string ws) => new()
        {
            Texts = { [_single.Id] = new() { [ws] = new RichString([new RichSpan { Text = "", Ws = "en" }, new RichSpan { Text = "un", Ws = "fr" }]) } }
        };
        await FluentActions.Awaiting(() => WriteToSense(way, StartsEmpty("en"))).Should().ThrowAsync<ValidationException>().WithMessage("*starts in 'fr'*");
        await WriteToSense(way, StartsEmpty("fr"));
    }

    [Theory]
    [MemberData(nameof(WaysToWrite))]
    public async Task ASecondLanguageInASingleText_IsRefused(string way)
    {
        CustomFieldValues TwoLanguages(CustomFieldDefinition field) =>
            new() { Texts = { [field.Id] = new() { ["en"] = new RichString("one", "en"), ["fr"] = new RichString("un", "fr") } } };
        await FluentActions.Awaiting(() => WriteToSense(way, TwoLanguages(_single))).Should().ThrowAsync<ValidationException>().WithMessage("*only one text*");
        await WriteToSense(way, TwoLanguages(_plain));
    }

    [Fact]
    public async Task UpdateSense_AddingALanguageToASingleText_IsRefusedAndChangingItsLanguageIsNot()
    {
        var before = new Sense { Id = Guid.NewGuid(), CustomFields = Values(_single, "en", "en") };
        var after = before.Copy();
        after.CustomFields!.Texts[_single.Id]["fr"] = new RichString("un", "fr");
        await FluentActions.Awaiting(() => _api.UpdateSense(Guid.NewGuid(), before, after)).Should().ThrowAsync<ValidationException>().WithMessage("*only one text*");

        after.CustomFields = Values(_single, "fr", "fr");
        await _api.UpdateSense(Guid.NewGuid(), before, after);
    }

    /// <summary>A deleted word is restored by creating it again as it was last seen</summary>
    [Theory, InlineData("entry"), InlineData("sense"), InlineData("example")]
    public async Task ARestoredWord_LosesOnlyTheTextsOfFieldsDeletedSince(string what)
    {
        var deletedField = Guid.NewGuid();
        CustomFieldValues WithDeleted(CustomFieldValues? values) => new() { Texts = new(values?.Texts ?? []) { [deletedField] = new() { ["en"] = new RichString("gone", "en") } } };
        var example = new ExampleSentence { Id = Guid.NewGuid(), CustomFields = WithDeleted(null) };
        var sense = new Sense { Id = Guid.NewGuid(), CustomFields = WithDeleted(Values(_plain)), ExampleSentences = [example] };
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "test" }, CustomFields = WithDeleted(Values(_onEntry)), Senses = [sense] };
        await Create(_api);

        var created = _inner.Invocations.SelectMany(i => i.Arguments).OfType<IHasCustomFields>().Single();
        if (created is Entry createdEntry)
        {
            createdEntry.CustomFields!.Texts.Keys.Should().Equal(_onEntry.Id);
            created = createdEntry.Senses.Single();
        }
        if (created is Sense createdSense)
        {
            createdSense.CustomFields!.Texts.Keys.Should().Equal(_plain.Id);
            created = createdSense.ExampleSentences.Single();
        }
        created.CustomFields!.Texts.Should().BeEmpty();
        entry.CustomFields!.Texts.Should().ContainKey(deletedField, "the caller's object isn't changed");

        // The sync would take a text it left out for a deleted one later
        await FluentActions.Awaiting(() => Create(TestMiniLcmWrappers.CreateValidationFactory().CreateForSync(_inner.Object))).Should().ThrowAsync<ValidationException>().WithMessage("*no custom field*");

        Task Create(IMiniLcmApi api) => what switch
        {
            "entry" => api.CreateEntry(entry),
            "sense" => api.CreateSense(entry.Id, sense),
            _ => api.CreateExampleSentence(entry.Id, sense.Id, example)
        };
    }

    [Fact]
    public async Task UpdateEntry_WithMissingValuesOnlyInTheOldVersion_Throws()
    {
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "test" }, Senses = [new Sense { Id = Guid.NewGuid() }] };
        var after = entry.Copy();
        after.Senses[0].CustomFields = Values(_plain);
        await FluentActions.Awaiting(() => _api.UpdateEntry(entry, after)).Should().ThrowAsync<ValidationException>().WithMessage("*only in the new version*");
        entry.Senses[0].CustomFields = Values(_plain);
        after.Senses[0].CustomFields = null;
        await _api.UpdateEntry(entry, after);
        await _api.UpdateEntry(entry, entry.Copy());
    }

    [Fact]
    public async Task EmptyTexts_AreRefusedInObjects()
    {
        var values = new CustomFieldValues { Texts = { [_plain.Id] = new() { ["en"] = new RichString("", "en") } } };
        await FluentActions.Awaiting(() => WriteToSense("create sense", values)).Should().ThrowAsync<ValidationException>().WithMessage("*empty texts*");
    }

    public static TheoryData<string, string, string?> PatchesOfCustomFields() => new()
    {
        { "replace", "/CustomFields", null },
        { "remove", "/customFields", null },
        { "add", "/CustomFields/Texts/bce3ca36-fddd-5539-8cd4-5c70ecbbf8fc", null },
        { "copy", "/Gloss", "/CustomFields/Texts" },
        { "move", "/CustomFields/Texts", "/Gloss" }
    };

    [Theory]
    [MemberData(nameof(PatchesOfCustomFields))]
    public async Task PatchesOfCustomFields_AreRefused(string op, string path, string? from)
    {
        UpdateObjectInput<T> Patch<T>() where T : class
        {
            var update = new UpdateObjectInput<T>();
            update.Patch.Operations.Add(new Operation<T>(op, path, from));
            return update;
        }

        var id = Guid.NewGuid();
        foreach (var write in new Func<Task>[]
                 {
                     () => _api.UpdateEntry(id, Patch<Entry>()), () => _api.SubmitUpdateEntry(id, Patch<Entry>()),
                     () => _api.UpdateSense(id, id, Patch<Sense>()), () => _api.SubmitUpdateSense(id, id, Patch<Sense>()),
                     () => _api.UpdateExampleSentence(id, id, id, Patch<ExampleSentence>()), () => _api.SubmitUpdateExampleSentence(id, id, id, Patch<ExampleSentence>())
                 })
            await FluentActions.Awaiting(write).Should().ThrowAsync<ValidationException>();
        _inner.Invocations.Should().BeEmpty();
    }
}
