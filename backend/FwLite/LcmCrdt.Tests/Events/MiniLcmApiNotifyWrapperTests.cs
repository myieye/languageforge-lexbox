using FwLiteShared.Events;
using FwLiteShared.Services;
using Microsoft.Extensions.Logging.Abstractions;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using Moq;

namespace LcmCrdt.Tests.Events;

public class MiniLcmApiNotifyWrapperTests : IAsyncLifetime
{
    private record Project(string Name, ProjectDataFormat DataFormat) : IProjectIdentifier;

    private readonly Project _project = new("sena-3", ProjectDataFormat.Harmony);
    private readonly MiniLcmApiFixture _fixture = MiniLcmApiFixture.Create();
    private readonly GlobalEventBus _globalBus = new(NullLogger<GlobalEventBus>.Instance);
    private ProjectEventBus _bus = null!;
    private IMiniLcmApi _api = null!;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        _bus = new ProjectEventBus(_globalBus, NullLogger<ProjectEventBus>.Instance);
        _api = new MiniLcmApiNotifyWrapperFactory(_bus)
            .Create(_fixture.Api, _project);
    }

    public async Task DisposeAsync()
    {
        _globalBus.Dispose();
        await _fixture.DisposeAsync();
    }

    private async Task<List<EntriesChangedEvent>> PublishedBy(Func<Task> write)
    {
        var changes = new List<EntriesChangedEvent>();
        using (_bus.OnEntriesChanged(_project).Subscribe(changes.Add))
        {
            await write();
        }
        return changes;
    }

    [Fact]
    public async Task ReadStatusChanges_AreReported_AndReadingAThreadSaysItIsOnlyThat()
    {
        await _fixture.GetService<CurrentProjectService>().UpdateLastUser("author", "author");
        await _fixture.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Editor);
        var comment = new UserComment { Id = Guid.NewGuid(), Text = "Comment" };
        var thread = await _fixture.Api.CreateCommentThread(
            new CommentThread { Id = Guid.NewGuid(), SubjectType = SubjectType.Entry, SubjectId = Guid.NewGuid() }, comment);

        var events = new List<bool>();
        using (_bus.OnCommentsChanged(_project).Subscribe(e => events.Add(e.ReadStatusOnly)))
        {
            await _api.MarkCommentsUnread([comment.Id]);
            await _api.MarkCommentThreadRead(thread.Id);
            await _api.MarkCommentRead(comment.Id);
            await _api.MarkAllCommentsRead();
        }

        events.Should().Equal(false, true, true, false);
    }

    private async Task<(Entry ComplexForm, Entry Component, Entry Other)> CreateLinkedEntries(bool toSense = false)
    {
        var component = await _fixture.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", "coat" } },
            Senses = [new() { Gloss = { { "en", "outer garment" } } }],
        });
        var other = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "rack" } } });
        var complexForm = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        await _fixture.Api.CreateComplexFormComponent(
            ComplexFormComponent.FromEntries(complexForm, component, toSense ? component.Senses[0].Id : null));
        await _fixture.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, other));
        return (complexForm, component, other);
    }

    [Fact]
    public async Task MarkingAsReviewed_AndTakingItBack_ReportTheEntry()
    {
        var entry = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat" } } });
        var seen = (await _api.GetEntryWithReview(entry.Id))!.Review.Seen;

        foreach (Func<Task> write in new Func<Task>[] { () => _api.MarkReviewed([new(entry.Id, seen)]), () => _api.RemoveReviewMark(entry.Id) })
        {
            (await PublishedBy(write)).Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(entry.Id);
        }
    }

    [Fact]
    public async Task CreateEntry_WithAComponent_ReportsBothEntries()
    {
        var component = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat" } } });
        var complexForm = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "coat hook" } } };
        complexForm.Components.Add(ComplexFormComponent.FromEntries(complexForm, component));

        var changes = await PublishedBy(() => _api.CreateEntry(complexForm));

        var change = changes.Should().ContainSingle().Subject;
        change.ChangedEntryIds.Should().BeEquivalentTo([complexForm.Id, component.Id]);
        change.DeletedEntryIds.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateEntry_WithAComplexForm_ReportsBothEntries()
    {
        var complexForm = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var component = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "coat" } } };
        component.ComplexForms.Add(ComplexFormComponent.FromEntries(complexForm, component));

        var changes = await PublishedBy(() => _api.CreateEntry(component));

        var change = changes.Should().ContainSingle().Subject;
        change.ChangedEntryIds.Should().BeEquivalentTo([component.Id, complexForm.Id]);
        change.DeletedEntryIds.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateEntry_WithTheHeadwordOfALoneEntry_ReportsBothEntries()
    {
        var first = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat" } } });

        Entry second = null!;
        var changes = await PublishedBy(async () => second = await _api.CreateEntry(new() { LexemeForm = { { "en", "coat" } } }));

        (await _fixture.Api.GetEntry(first.Id))!.HomographNumber.Should().Be(1);
        var change = changes.Should().ContainSingle().Subject;
        change.ChangedEntryIds.Should().BeEquivalentTo([first.Id, second.Id]);
        change.DeletedEntryIds.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateEntry_AddingAComponent_ReportsBothEntries()
    {
        var (complexForm, _, _) = await CreateLinkedEntries();
        var newComponent = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "hat" } } });
        var before = (await _fixture.Api.GetEntry(complexForm.Id))!;
        var after = before.Copy();
        after.Components.Add(ComplexFormComponent.FromEntries(complexForm, newComponent));

        var changes = await PublishedBy(() => _api.UpdateEntry(before, after));

        var change = changes.Should().ContainSingle().Subject;
        change.ChangedEntryIds.Should().BeEquivalentTo([complexForm.Id, newComponent.Id]);
        change.DeletedEntryIds.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateEntry_AddingAComplexForm_ReportsBothEntries()
    {
        var (_, component, _) = await CreateLinkedEntries();
        var newComplexForm = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat hook" } } });
        var before = (await _fixture.Api.GetEntry(component.Id))!;
        var after = before.Copy();
        after.ComplexForms.Add(ComplexFormComponent.FromEntries(newComplexForm, component));

        var changes = await PublishedBy(() => _api.UpdateEntry(before, after));

        var change = changes.Should().ContainSingle().Subject;
        change.ChangedEntryIds.Should().BeEquivalentTo([component.Id, newComplexForm.Id]);
        change.DeletedEntryIds.Should().BeEmpty();
    }

    [Fact]
    public async Task SubmitCreateComplexFormComponent_ReportsBothEntries()
    {
        var complexForm = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat rack" } } });
        var component = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat" } } });

        var changes = await PublishedBy(() =>
            _api.SubmitCreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, component)));

        var change = changes.Should().ContainSingle().Subject;
        change.ChangedEntryIds.Should().BeEquivalentTo([complexForm.Id, component.Id]);
        change.DeletedEntryIds.Should().BeEmpty();
    }

    [Fact]
    public async Task MergeEntries_AndItsUndo_ReportBothAndTheLinkedEntries()
    {
        var (complexForm, component, _) = await CreateLinkedEntries(toSense: true);
        var main = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "clothes" } } });
        var target = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coats" } } });
        await _fixture.Api.CreateVariant(Variant.FromEntries(target, main));
        var comments = 0;
        using var subscription = _bus.OnCommentsChanged(_project).Subscribe(_ => comments++);

        var changes = await PublishedBy(() => _api.MergeEntries(component, target, target));

        var change = changes.Should().ContainSingle().Subject;
        change.DeletedEntryIds.Should().Equal(component.Id);
        change.ChangedEntryIds.Should().BeEquivalentTo([target.Id, complexForm.Id, main.Id]);
        comments.Should().Be(1);

        changes = await PublishedBy(() => _api.UndoMergeEntries(component.Id));

        change = changes.Should().ContainSingle().Subject;
        change.DeletedEntryIds.Should().BeEmpty();
        change.ChangedEntryIds.Should().BeEquivalentTo([component.Id, target.Id, complexForm.Id, main.Id]);
        comments.Should().Be(2);
    }

    /// <summary>The number of a homograph depends on the others</summary>
    [Fact]
    public async Task HomographsThatGetAnotherNumber_AreReported()
    {
        await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "stand" } } });
        var a = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "lead" } } });
        var b = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "lead" } } };
        await ShouldReport(() => _api.CreateEntry(b), [a.Id, b.Id]);
        var c = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "lead" } } });

        await ShouldReport(() => Update(a.Id, e => e.LexemeForm["en"] = "led"), [a.Id, b.Id, c.Id]);
        await ShouldReport(() => Update(a.Id, e => e.LexemeForm["en"] = "lead"), [a.Id]);
        await ShouldReport(() => Update(a.Id, e => e.Note["en"] = new RichString("a metal", "en")), [a.Id]);
        await ShouldReport(() => _api.DeleteEntry(b.Id), [c.Id, a.Id], b.Id);

        async Task Update(Guid id, Action<Entry> edit)
        {
            var before = (await _api.GetEntry(id))!;
            var after = before.Copy();
            edit(after);
            await _api.UpdateEntry(before, after);
        }

        async Task ShouldReport(Func<Task> write, Guid[] changed, params Guid[] deleted)
        {
            var change = (await PublishedBy(write)).Should().ContainSingle().Subject;
            change.ChangedEntryIds.Should().BeEquivalentTo(changed);
            change.DeletedEntryIds.Should().BeEquivalentTo(deleted);
        }
    }

    [Fact]
    public async Task DeleteEntry_ReportsItsComponents()
    {
        var (complexForm, component, other) = await CreateLinkedEntries();

        var changes = await PublishedBy(() => _api.DeleteEntry(complexForm.Id));

        var change = changes.Should().ContainSingle().Subject;
        change.DeletedEntryIds.Should().Equal(complexForm.Id);
        change.ChangedEntryIds.Should().BeEquivalentTo([component.Id, other.Id]);
        (await _fixture.Api.GetEntry(component.Id))!.ComplexForms.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteEntry_ReportsItsComplexForms()
    {
        var (complexForm, component, _) = await CreateLinkedEntries();

        var changes = await PublishedBy(() => _api.DeleteEntry(component.Id));

        var change = changes.Should().ContainSingle().Subject;
        change.DeletedEntryIds.Should().Equal(component.Id);
        change.ChangedEntryIds.Should().Equal(complexForm.Id);
        (await _fixture.Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle();
    }

    [Theory]
    [InlineData("create")]
    [InlineData("submit create")]
    [InlineData("update")]
    [InlineData("submit update")]
    [InlineData("add type")]
    [InlineData("remove type")]
    [InlineData("delete")]
    [InlineData("delete sense")]
    public async Task ChangingAVariant_ReportsBothEntries(string change)
    {
        var (main, _, _) = await CreateLinkedEntries();
        main = (await _fixture.Api.GetEntry(main.Id))!;
        var sense = await _fixture.Api.CreateSense(main.Id, new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "sense" } } });
        var variantEntry = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
        var type = await _fixture.Api.CreateVariantType(new VariantType { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } });
        var variant = Variant.FromEntries(variantEntry, main, sense.Id);
        if (!change.EndsWith("create")) variant = await _fixture.Api.CreateVariant(variant);

        var changes = await PublishedBy(() => change switch
        {
            "create" => _api.CreateVariant(variant),
            "submit create" => _api.SubmitCreateVariant(variant),
            "update" => _api.UpdateVariant(variant, variant with { HideMinorEntry = true, Types = [type.ToRef()] }),
            "submit update" => _api.SubmitUpdateVariant(variant, new UpdateObjectInput<Variant>().Set(v => v.HideMinorEntry, true)),
            "add type" => _api.AddVariantType(variant, type.Id),
            "remove type" => _api.RemoveVariantType(variant, type.Id),
            "delete" => _api.DeleteVariant(variant),
            _ => _api.DeleteSense(main.Id, sense.Id)
        });

        var published = changes.Should().ContainSingle().Subject;
        published.ChangedEntryIds.Should().BeEquivalentTo([variantEntry.Id, main.Id]);
        published.DeletedEntryIds.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreatingAndDeletingAnEntryWithAVariant_ReportsTheOtherEntry(bool isVariant)
    {
        var other = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "other" } } });
        var entry = new Entry { Id = Guid.NewGuid(), LexemeForm = { { "en", "entry" } } };
        if (isVariant) entry.VariantOf = [Variant.FromEntries(entry, other)];
        else entry.Variants = [Variant.FromEntries(other, entry)];

        (await PublishedBy(() => _api.CreateEntry(entry))).Should().ContainSingle()
            .Which.ChangedEntryIds.Should().BeEquivalentTo([entry.Id, other.Id]);

        var deleted = (await PublishedBy(() => _api.DeleteEntry(entry.Id))).Should().ContainSingle().Subject;
        deleted.ChangedEntryIds.Should().Equal(other.Id);
        deleted.DeletedEntryIds.Should().Equal(entry.Id);
    }

    [Fact]
    public async Task DeleteSense_ReportsTheComplexFormsLinkedToThatSense()
    {
        var (complexForm, component, _) = await CreateLinkedEntries(toSense: true);

        var changes = await PublishedBy(() => _api.DeleteSense(component.Id, component.Senses[0].Id));

        var change = changes.Should().ContainSingle().Subject;
        change.ChangedEntryIds.Should().BeEquivalentTo([component.Id, complexForm.Id]);
        change.DeletedEntryIds.Should().BeEmpty();
        (await _fixture.Api.GetEntry(complexForm.Id))!.Components.Should().ContainSingle();
    }

    [Fact]
    public async Task PartOfSpeechWrites_ReportOnceEach()
    {
        var changes = new List<PartsOfSpeechChangedEvent>();
        using var _ = _bus.OnPartsOfSpeechChanged(_project).Subscribe(changes.Add);
        var noun = new PartOfSpeech { Id = Guid.NewGuid(), Name = { { "en", "Noun" } } };

        await _api.CreatePartOfSpeech(noun);
        changes.Should().HaveCount(1);

        var renamed = noun.Copy();
        renamed.Name["en"] = "Thing word";
        await _api.UpdatePartOfSpeech(noun, renamed);
        changes.Should().HaveCount(2);

        await _api.UpdatePartOfSpeech(noun.Id, new UpdateObjectInput<PartOfSpeech>().Set(p => p.Name["en"], "Noun"));
        changes.Should().HaveCount(3);

        await _api.DeletePartOfSpeech(noun.Id);
        changes.Should().HaveCount(4);
    }

    [Fact]
    public async Task SetCustomFieldTexts_ReportsTheEntry()
    {
        var entry = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "coat" } }, Senses = [new() { Id = Guid.NewGuid() }] });

        var changes = await PublishedBy(() => _api.SetCustomFieldTexts<Sense>(entry.Id, entry.Senses[0].Id, [new(Guid.NewGuid(), "en", new RichString("text"))]));

        changes.Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(entry.Id);
    }

    /// <summary>The words that link to the sense show its entry, but aren't changed themselves</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MovingASenseToAnotherEntry_ReportsBothEntriesAndTheWordsLinkedToIt(bool submit)
    {
        var (complexForm, from, to) = await CreateLinkedEntries(toSense: true);
        var variant = await _fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "variant" } } });
        await _fixture.Api.CreateVariant(Variant.FromEntries(variant, from, from.Senses[0].Id));
        var start = new BetweenPosition(null, null);

        var changes = await PublishedBy(() => submit
            ? _api.SubmitMoveSense(to.Id, from.Senses[0].Id, start, MoveKind.Reparent)
            : _api.MoveSense(to.Id, from.Senses[0].Id, start, MoveKind.Reparent));

        changes.Should().ContainSingle()
            .Which.ChangedEntryIds.Should().BeEquivalentTo([from.Id, to.Id, complexForm.Id, variant.Id]);
    }

    [Fact]
    public async Task ReorderingASense_ReportsItsEntry()
    {
        var (_, entry, _) = await CreateLinkedEntries();
        await _fixture.Api.CreateSense(entry.Id, new Sense { Id = Guid.NewGuid(), Gloss = { { "en", "second" } } });

        var changes = await PublishedBy(() => _api.MoveSense(entry.Id, entry.Senses[0].Id, new BetweenPosition(null, null)));

        changes.Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(entry.Id);
    }

    // Only FieldWorks projects support it
    [Fact]
    public async Task AddAllomorph_ReportsTheEntry()
    {
        var entryId = Guid.NewGuid();
        var api = new MiniLcmApiNotifyWrapperFactory(_bus).Create(Mock.Of<IMiniLcmApi>(), _project);

        var changes = await PublishedBy(() => api.AddAllomorph(entryId, Guid.NewGuid(), [], MorphTypeKind.Stem));

        changes.Should().ContainSingle().Which.ChangedEntryIds.Should().Equal(entryId);
    }
}
