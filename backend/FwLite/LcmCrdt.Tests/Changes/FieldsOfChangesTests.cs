using System.Reflection;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Comments;
using MiniLcm.Media;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Changes;

/// <summary>Every field goes into the change, over to the other device and into the object there</summary>
public class FieldsOfChangesTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Created = new(2024, 3, 4, 5, 6, 7, TimeSpan.Zero), Updated = Created.AddDays(1);
    private TwoDevices _devices = null!;

    public async Task InitializeAsync() => _devices = await TwoDevices.Create();
    public async Task DisposeAsync() => await _devices.DisposeAsync();

    private static MultiString Text(string text) => new() { { "en", text } };
    private static RichMultiString Rich(string text) => new() { { "en", new RichString(text, "en") } };

    private static CommentThread Thread() => new()
    {
        Id = Guid.NewGuid(), SubjectId = Guid.NewGuid(), SubjectType = SubjectType.Sense, Status = ThreadStatus.Closed,
        AuthorId = "id", AuthorName = "name", CreatedAt = Created, UpdatedAt = Updated,
    };

    private static UserComment Comment(Guid threadId) => new()
    {
        Id = Guid.NewGuid(), CommentThreadId = threadId, PreviousCommentId = Guid.NewGuid(), Text = "text",
        AuthorId = "id", AuthorName = "name", CreatedAt = Created, UpdatedAt = Updated,
    };

    private static CustomView View(Guid id, string name) => new()
    {
        Id = id, Name = name, Base = ViewBase.FieldWorks,
        EntryFields = [new() { FieldId = name + " entry" }], SenseFields = [new() { FieldId = name + " sense" }], ExampleFields = [new() { FieldId = name + " example" }],
        Vernacular = [new() { WsId = "de" }], Analysis = [new() { WsId = "fr" }],
    };

    private static Plugin Plugin(Guid id, string name) => new()
    {
        Id = id, Name = name, Description = name + " description", MediaUri = new MediaUri(Guid.NewGuid(), "test"), FileSize = 5,
        Permissions = [name + " permission"], Contexts = [name + " context"], Requires = [name + " feature"],
    };

    private static CustomFieldDefinition Field(Guid id, string label) => new()
    {
        Id = id, Class = CustomFieldClass.Entry, Type = CustomFieldType.SingleText, Name = "name", Label = label, Help = label + " help",
        WsSelector = -label.Length, DestinationClass = label + " class", ListId = Guid.NewGuid(), ValuesAreSynced = true,
    };

    [Fact]
    public async Task Comments()
    {
        var thread = Thread();
        var comment = Comment(thread.Id);
        await ShouldArrive(thread, new CreateCommentThreadChange(thread.Copy()));
        await ShouldArrive(comment, new CreateUserCommentChange(comment.Copy()));

        await ShouldArrive(comment with { Text = "edited", UpdatedAt = Updated.AddDays(1) }, new EditUserCommentChange(comment.Id, "edited", Updated.AddDays(1)));
        await _devices.First.DataModel.AddChange(Guid.NewGuid(), new SetCommentThreadStatusChange(thread.Id, ThreadStatus.Open, Updated.AddDays(2)));
        await _devices.Sync();
        (await Received<CommentThread>(thread.Id)).Should().BeEquivalentTo(thread with { Status = ThreadStatus.Open, UpdatedAt = Updated.AddDays(2) });
    }

    [Fact]
    public async Task CommentsWithoutTimes_GetTheCurrentOne()
    {
        var before = DateTimeOffset.UtcNow;
        var thread = Thread() with { CreatedAt = default, UpdatedAt = default };
        var comment = Comment(thread.Id) with { CreatedAt = default, UpdatedAt = default };
        await _devices.First.DataModel.AddChanges(Guid.NewGuid(), [new CreateCommentThreadChange(thread.Copy()), new CreateUserCommentChange(comment.Copy())]);
        await _devices.Sync();

        var (receivedThread, received) = (await Received<CommentThread>(thread.Id), await Received<UserComment>(comment.Id));
        foreach (var time in new[] { receivedThread.CreatedAt, receivedThread.UpdatedAt, received.CreatedAt, received.UpdatedAt })
            time.Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task CustomViews()
    {
        var view = View(Guid.NewGuid(), "view");
        await ShouldArrive(view, new CreateCustomViewChange(view.Id, view.Copy()));
        // Null stands for the project's writing systems. The second edit takes everything back
        foreach (var edited in new[] { View(view.Id, "edited") with { Base = ViewBase.FwLite, Vernacular = null, Analysis = null }, view })
        {
            await _devices.First.DataModel.AddChange(Guid.NewGuid(), new EditCustomViewChange(view.Id, edited.Copy()));
            await _devices.Sync();
            (await Received<CustomView>(view.Id)).Should().BeEquivalentTo(edited);
        }
    }

    [Fact]
    public async Task Plugins()
    {
        var plugin = Plugin(Guid.NewGuid(), "plugin");
        await ShouldArrive(plugin, new CreatePluginChange(plugin.Id, plugin.Copy()));
        var edited = Plugin(plugin.Id, "edited") with { FileSize = 7 };
        await ShouldArrive(edited, new EditPluginChange(plugin.Id, edited.Copy()));
    }

    [Fact]
    public async Task CustomFields()
    {
        var field = Field(Guid.NewGuid(), "label");
        await ShouldArrive(field, new CreateCustomFieldDefinitionChange(field.Id, field.Class, field.Type, field.Name, field.Label, field.Help, field.WsSelector, field.DestinationClass, field.ListId, field.ValuesAreSynced));
        var edited = Field(field.Id, "edited") with { ValuesAreSynced = false };
        await _devices.First.DataModel.AddChange(Guid.NewGuid(), new EditCustomFieldDefinitionChange(field.Id, edited.Label, edited.Help, edited.WsSelector, edited.DestinationClass, edited.ListId, edited.ValuesAreSynced));
        await _devices.Sync();
        (await Received<CustomFieldDefinition>(field.Id)).Should().BeEquivalentTo(edited);
    }

    [Fact]
    public async Task ReversalEntries()
    {
        var parent = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = Text("parent"), Order = 1 };
        await _devices.First.DataModel.AddChange(Guid.NewGuid(), new CreateReversalEntryChange(parent.Copy()));
        var entry = new ReversalEntry { Id = Guid.NewGuid(), WritingSystem = "en", Form = Text("form"), ParentId = parent.Id, Order = 2, PartOfSpeechId = Guid.NewGuid(), SenseIds = [Guid.NewGuid()] };
        await ShouldArrive(entry, new CreateReversalEntryChange(entry.Copy()));
    }

    [Fact]
    public async Task WritingSystemsAndListItems()
    {
        var ws = new WritingSystem
        {
            Id = Guid.NewGuid(), WsId = "de", Name = "name", Abbreviation = "abbreviation", Font = "font", Type = WritingSystemType.Analysis, Order = 7,
            Exemplars = ["ä"], IcuCollationRules = "rules", SystemCollationLocale = "locale",
        };
        await ShouldArrive(ws, new CreateWritingSystemChange(ws.Copy(), ws.Id, ws.Order));
        var domain = new SemanticDomain
        {
            Id = Guid.NewGuid(), Name = Text("name"), Code = "1.1", Abbreviation = Text("1.1"), Description = Rich("description"), OcmCodes = "ocm", LouwNidaCodes = "louw", Predefined = true,
        };
        await ShouldArrive(domain, new CreateSemanticDomainChange(domain.Copy()));
        var partOfSpeech = new PartOfSpeech { Id = Guid.NewGuid(), Name = Text("noun"), Predefined = true };
        await ShouldArrive(partOfSpeech, new CreatePartOfSpeechChange(partOfSpeech.Id, partOfSpeech.Name, partOfSpeech.Predefined));
    }

    /// <summary>What is in them comes with changes of its own</summary>
    [Fact]
    public async Task WordsMeaningsAndExamples()
    {
        var entry = new Entry
        {
            Id = Guid.NewGuid(), LexemeForm = Text("lexeme"), CitationForm = Text("citation"), LiteralMeaning = Rich("literal"), Note = Rich("note"),
            MorphType = MorphTypeKind.Suffix, HomographNumber = 2,
        };
        var noun = new PartOfSpeech { Id = Guid.NewGuid(), Name = Text("noun") };
        var domain = new SemanticDomain { Id = Guid.NewGuid(), Code = "1", Abbreviation = Text("1"), Name = Text("sky"), Description = Rich("description") };
        var sense = new Sense
        {
            Id = Guid.NewGuid(), EntryId = entry.Id, Gloss = Text("gloss"), Definition = Rich("definition"), Order = 3, PartOfSpeechId = noun.Id, SemanticDomains = [domain],
            Pictures = [new() { Id = Guid.NewGuid(), Order = 1, MediaUri = new MediaUri(Guid.NewGuid(), "test"), Caption = Rich("caption") }],
        };
        var senseWithTheObject = new Sense { Id = Guid.NewGuid(), EntryId = entry.Id, PartOfSpeech = noun };
        var example = new ExampleSentence
        {
            Id = Guid.NewGuid(), SenseId = sense.Id, Sentence = Rich("sentence"), Reference = new RichString("reference", "en"), Order = 4,
            Translations = [new() { Id = Guid.NewGuid(), Text = Rich("translation") }],
        };
        await _devices.First.DataModel.AddChanges(Guid.NewGuid(),
            [new CreatePartOfSpeechChange(noun.Id, noun.Name), new CreateSemanticDomainChange(domain.Copy()), new CreateEntryChange(entry.Copy()),
                new CreateSenseChange(sense.Copy(), entry.Id), new CreateSenseChange(senseWithTheObject.Copy(), entry.Id), new CreateExampleSentenceChange(example.Copy(), sense.Id)]);
        await _devices.Sync();

        (await Received<Entry>(entry.Id)).Should().BeEquivalentTo(entry);
        var expectedSense = sense.Copy();
        // A copy of the domain has no description, those are long
        (expectedSense.PartOfSpeech, expectedSense.SemanticDomains) = (noun, [domain.ToReference()]);
        (await Received<Sense>(sense.Id)).Should().BeEquivalentTo(expectedSense);
        (await Received<Sense>(senseWithTheObject.Id)).PartOfSpeechId.Should().Be(noun.Id);
        (await Received<ExampleSentence>(example.Id)).Should().BeEquivalentTo(example);
    }

    private async Task ShouldArrive<T>(T expected, IChange change) where T : class, IObjectWithId
    {
        // A field that is added to the model needs a value in this test
        foreach (var property in typeof(T).GetProperties().Where(p => p.SetMethod is { IsPublic: true } && p.Name is not (nameof(IObjectWithId.DeletedAt) or nameof(CommentThread.Comments)) && p.GetCustomAttribute<ObsoleteAttribute>() is null))
            property.GetValue(expected).Should().NotBe(property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null, property.Name + " has a value here");

        await _devices.First.DataModel.AddChange(Guid.NewGuid(), change);
        await _devices.Sync();

        (await Received<T>(expected.Id)).Should().BeEquivalentTo(expected);
    }

    private async Task<T> Received<T>(Guid id) where T : class => await _devices.Second.DataModel.GetLatest<T>(id) ?? throw new InvalidOperationException("nothing arrived");
}
