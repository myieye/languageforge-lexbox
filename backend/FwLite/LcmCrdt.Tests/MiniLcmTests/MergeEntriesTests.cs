using System.Data;
using LcmCrdt.Changes.Comments;
using LcmCrdt.Merging;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Exceptions;
using MiniLcm.Media;
using MiniLcm.SyncHelpers;
using SIL.Harmony;

namespace LcmCrdt.Tests.MiniLcmTests;

public class MergeEntriesTests : MergeEntriesTestsBase
{
    private const string Audio = "en-Zxxx-x-audio";
    private readonly MiniLcmApiFixture _fixture = new();

    protected override async Task<IMiniLcmApi> NewApi()
    {
        await _fixture.InitializeAsync();
        return _fixture.Api;
    }

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _fixture.DisposeAsync();
    }

    private Task<int> CountCommits() => _fixture.DbContext.Set<Commit>().CountAsync();
    private Task<Picture> AddPicture(Sense sense) =>
        Api.CreatePicture(sense.EntryId, sense.Id, new Picture { Id = Guid.NewGuid(), MediaUri = new MediaUri(Guid.NewGuid(), "test") });
    private async Task<Guid> AddComment(Guid subjectId, SubjectType type)
    {
        var id = Guid.NewGuid();
        await _fixture.DataModel.AddChange(Guid.NewGuid(), new CreateCommentThreadChange(new CommentThread { Id = id, SubjectId = subjectId, SubjectType = type }));
        return id;
    }

    /// <summary>In a second commit, what is stored inside the merged ones wouldn't come along</summary>
    [Fact]
    public async Task AMergeWithMoreThan100Changes_IsOneCommit()
    {
        var combined = Sense("combined", Noun);
        combined.ExampleSentences = [.. Enumerable.Range(0, 80).Select(i => new ExampleSentence { Id = Guid.NewGuid(), Sentence = { { "en", new RichString("example " + i) } } })];
        Source = await CreateEntry("source", [.. Enumerable.Range(0, 40).Select(i => Sense("s" + i)), combined]);
        var picture = await AddPicture(Source.Senses[^1]);
        await Reload();
        var commits = await CountCommits();

        var merged = await Merge(result => result.Note["en"] = new RichString("chosen", "en"), (Source.Senses[^1], Target.Senses[0]));

        (await CountCommits()).Should().Be(commits + 1);
        merged.Senses.Should().HaveCount(42);
        merged.Senses[0].ExampleSentences.Should().HaveCount(81);
        merged.Senses[0].Pictures.Should().ContainSingle().Which.Id.Should().Be(picture.Id);
    }

    /// <summary>The second merge has to say that its author knew the first one. Otherwise its texts could hide those, so it does nothing</summary>
    [Fact]
    public async Task TwoEntriesMergedIntoTheSameOne_EachWithChosenTexts()
    {
        var other = await CreateEntry("other", Sense("o1"));
        await Merge(result => (result.Note["en"], result.Senses[0].Gloss["en"]) = (new RichString("first", "en"), "t1; s1"), (Source.Senses[0], Target.Senses[0]));
        Source = other;
        await Reload();

        var merged = await Merge(result => (result.Note["en"], result.Senses[0].Gloss["en"]) = (new RichString("first; second", "en"), "t1; s1; o1"), (Source.Senses[0], Target.Senses[0]));

        Text(merged.Note).Should().Be("en: first; second");
        merged.Senses.Select(s => s.Gloss["en"]).Should().Equal("t1; s1; o1", "t2", "s2");
        (await Api.GetEntry(other.Id)).Should().BeNull();
    }

    [Fact]
    public async Task CommentsMoveToWhatStays()
    {
        var onEntry = await AddComment(Source.Id, SubjectType.Entry);
        var onSense = await AddComment(Source.Senses[0].Id, SubjectType.Sense);

        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        (await Api.GetCommentThreads(SubjectType.Entry, Target.Id).ToArrayAsync()).Should().ContainSingle().Which.Id.Should().Be(onEntry);
        (await Api.GetCommentThreads(SubjectType.Sense, Target.Senses[0].Id).ToArrayAsync()).Should().ContainSingle().Which.Id.Should().Be(onSense);
    }

    /// <summary>The app doesn't show such a link, but it points at the source</summary>
    [Fact]
    public async Task AVariantOfItsOwnSense_DoesntKeepTheEntry()
    {
        await Api.CreateVariant(Variant.FromEntries(Source, Target, Target.Senses[0].Id));
        await Api.MoveSense(Source.Id, Target.Senses[0].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Reload();
        Source.VariantOf.Should().BeEmpty();

        await Merge();

        (await Api.GetEntry(Source.Id)).Should().BeNull();
    }

    /// <summary>The text of a recording is the name of its file, and two names in one text lead to neither</summary>
    [Theory]
    [InlineData("b", "a", "b")]
    [InlineData("b; c", "c", "b; c")]
    [InlineData("b", "", "b")]
    [InlineData("", "a", "a")]
    public void ATextThatIsThereAlready_OrTheSecondRecording_IsntAdded(string own, string other, string expected)
    {
        var joined = JoinedTexts.Join(new() { [Audio] = new RichString(own, Audio), ["en"] = new RichString(own, "en") },
            new() { [Audio] = new RichString(other, Audio), ["en"] = new RichString(other, "en") });

        joined[Audio].GetPlainText().Should().Be(expected);
        joined["en"].GetPlainText().Should().Be(own == "b" && other == "a" ? "b; a" : expected);
    }

    /// <summary>
    /// The texts of the merged one go with it, except those that the caller chooses. A new kind of text needs a rule here, in <see cref="EntryMergeUndo"/> and in MergedTexts.
    /// Without a rule they are lost in a project without FieldWorks.
    /// </summary>
    [Fact]
    public void EveryPropertyOfAMergedEntryOrSense_HasARule()
    {
        string[] chosen = ["LexemeForm", "CitationForm", "LiteralMeaning", "Note", "MorphType", "Gloss", "Definition", "PartOfSpeech", "PartOfSpeechId"];
        string[] joinedUnlessChosen = ["CustomFields"]; // CustomTextMerge
        string[] fromBoth = ["Senses", "Components", "ComplexForms", "ComplexFormTypes", "VariantOf", "Variants", "PublishIn", "SemanticDomains", "ExampleSentences", "Pictures"];
        string[] ofTheObject = ["Id", "DeletedAt", "Merged", "FromMerged", "MergedHere", "HomographNumber", "Order", "EntryId", "ParentSenseId"];

        new[] { typeof(Entry), typeof(Sense) }.SelectMany(t => t.GetProperties()).Where(p => p.CanWrite).Select(p => p.Name).Distinct()
            .Should().BeEquivalentTo([.. chosen, .. joinedUnlessChosen, .. fromBoth, .. ofTheObject]);
    }

    [Fact]
    public async Task AReader_CantMerge()
    {
        await _fixture.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Observer);

        await FluentActions.Awaiting(() => Merge()).Should().ThrowAsync<ReadOnlyException>();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Undo_BringsEverythingBack(bool combined, bool targetIsUnspecified)
    {
        var (main, variant, complexForm, other) = (await CreateEntry("main"), await CreateEntry("variant"), await CreateEntry("complex form"), await CreateEntry("other"));
        List<VariantType> types = [];
        foreach (var name in new[] { "source", "target" }) types.Add(await Api.CreateVariantType(new() { Id = Guid.NewGuid(), Name = new() { { "en", name } } }));
        // It goes when the merge joins it with a real type
        if (targetIsUnspecified) types[1] = (await Api.GetVariantType(VariantTypeRef.UnspecifiedId))!;
        foreach (var (entry, type) in new[] { (Source, types[0]), (Target, types[1]) })
        {
            var publication = await Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", "publication" } } });
            await Api.AddPublication(entry.Id, publication.Id);
            var comment = new RichMultiString { { "en", new RichString("comment " + type.Name["en"]) } };
            await Api.CreateVariant(Variant.FromEntries(entry, main) with { Types = [type.ToRef()], Comment = comment.Copy() });
            await Api.CreateVariant(Variant.FromEntries(variant, entry, entry.Senses[0].Id) with { Types = [type.ToRef()], Comment = comment.Copy() });
            await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, entry));
            await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(entry, other));
            await AddPicture(entry.Senses[0]);
            await AddComment(entry.Id, SubjectType.Entry);
            await AddComment(entry.Senses[0].Id, SubjectType.Sense);
        }
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(Target, Source));
        await Api.CreateVariant(Variant.FromEntries(Target, Source, Source.Senses[1].Id));
        await SetTexts(Source, "source");
        await SetTexts(Target, "target");
        var before = await Everything();

        await Merge(result =>
        {
            result.LexemeForm["en"] = "source";
            result.CitationForm.Values.Remove("en");
            result.Note["en"] = new RichString("both", "en");
            result.LiteralMeaning["fr"] = new RichString("new", "fr");
            result.MorphType = MorphTypeKind.Root;
            result.Senses[0].Gloss["en"] = "t1; s1";
            result.Senses[0].PartOfSpeechId = Verb.Id;
            result.Senses[0].PartOfSpeech = Verb;
            result.Senses[1].Gloss["en"] = "changed, or part of the first one";
        }, combined ? [(Source.Senses[0], Target.Senses[0]), (Target.Senses[1], Target.Senses[0])] : []);
        var commits = await CountCommits();
        var undone = await Api.UndoMergeEntries(Source.Id);

        (await CountCommits()).Should().Be(commits + 1);
        undone.Select(e => e.Id).Should().Equal(Source.Id, Target.Id);
        (await Everything()).Should().BeEquivalentTo(before);
        (await Api.UndoMergeEntries(Source.Id)).Should().ContainSingle().Which.Id.Should().Be(Source.Id);
        (await CountCommits()).Should().Be(commits + 1, "a second undo has nothing to do");

        async Task<object> Everything() => new
        {
            Entries = await Api.GetEntriesByIds([Source.Id, Target.Id, main.Id, variant.Id, complexForm.Id, other.Id]),
            Threads = (await _fixture.DbContext.CommentThreads.AsNoTracking().OrderBy(t => t.Id).ToArrayAsync()).Select(t => (t.Id, t.SubjectId)).ToArray(),
        };
    }

    [Fact]
    public async Task Undo_KeepsWhatCameAfterTheMerge()
    {
        await SetTexts(Target, "target");
        var elsewhere = await CreateEntry("elsewhere");
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(Source, elsewhere));
        await Reload();
        await Merge(result =>
        {
            result.Note["en"] = new RichString("chosen", "en");
            result.CitationForm["en"] = "chosen";
        });
        await Api.UpdateEntry(Target.Id, new UpdateObjectInput<Entry>().Set(e => e.Note["en"], new RichString("edited", "en")));
        await Api.UpdateSense(Target.Id, Source.Senses[0].Id, new UpdateObjectInput<Sense>().Set(s => s.Gloss["en"], "edited"));
        await Api.MoveSense(elsewhere.Id, Source.Senses[1].Id, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.DeleteComplexFormComponent((await Api.GetEntry(Target.Id))!.Components.Single());
        var late = await Api.CreateSense(Target.Id, Sense("late"));

        var undone = await Api.UndoMergeEntries(Source.Id);

        undone[0].Senses.Select(s => s.Gloss["en"]).Should().Equal("edited");
        undone[0].Components.Should().BeEmpty("somebody deleted it");
        (await Api.GetEntry(elsewhere.Id))!.Senses.Should().ContainSingle().Which.Id.Should().Be(Source.Senses[1].Id);
        var target = (await Api.GetEntry(Target.Id))!;
        Text(target.Note).Should().Be("en: edited");
        target.CitationForm["en"].Should().Be("target citation");
        target.Senses.Select(s => s.Id).Should().Equal([.. Target.Senses.Select(s => s.Id), late.Id]);
    }

    [Fact]
    public async Task Undo_LeavesWhatBothHad()
    {
        await Api.AddSemanticDomainToSense(Source.Senses[0].Id, Domains[1]);
        var (shared, ofSource) = (await Publication("shared"), await Publication("of source"));
        foreach (var (entry, publication) in new[] { (Source, shared), (Source, ofSource), (Target, shared) }) await Api.AddPublication(entry.Id, publication.Id);
        await Reload();
        var merged = await Merge(null, (Source.Senses[0], Target.Senses[0]));
        merged.Senses[0].SemanticDomains.Should().HaveCount(2);

        await Api.UndoMergeEntries(Source.Id);

        var target = (await Api.GetEntry(Target.Id))!;
        target.Senses[0].SemanticDomains.Should().ContainSingle().Which.Id.Should().Be(Domains[1].Id);
        target.PublishIn.Should().ContainSingle().Which.Id.Should().Be(shared.Id);
        (await Api.GetEntry(Source.Id)).Should().BeEquivalentTo(Source);

        Task<Publication> Publication(string name) => Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", name } } });
    }

    /// <summary>Both words go into a third one, or one into the other and that into the third. What only the restored one brought goes back with it</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Undo_LeavesWhatAnotherMergedWordHad(bool isChain)
    {
        var last = await CreateEntry("last", Sense("l1"));
        var type = new ComplexFormType { Id = Guid.NewGuid(), Name = new() { { "en", "type" } } };
        await Api.CreateComplexFormType(type);
        List<Publication> publications = [];
        foreach (var name in new[] { "both", "source" }) publications.Add(await Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", name } } }));
        foreach (var entry in new[] { Source, Target })
        {
            await Api.AddPublication(entry.Id, publications[0].Id);
            await Api.AddComplexFormType(entry.Id, type.Id);
        }
        await Api.AddPublication(Source.Id, publications[1].Id);
        await Api.AddSemanticDomainToSense(Source.Senses[0].Id, Domains[1]);
        await Reload();
        var (source, target) = (Source, Target);

        if (isChain) await Merge(null, (Source.Senses[0], Target.Senses[0]));
        else
        {
            Target = last;
            await Merge(null, (Source.Senses[0], last.Senses[0]));
        }
        (Source, Target) = ((await Api.GetEntry(target.Id))!, (await Api.GetEntry(last.Id))!);
        await Merge(null, (Source.Senses[0], Target.Senses[0]));
        (await Api.GetEntry(last.Id))!.Senses[0].SemanticDomains.Should().HaveCount(2);

        var restored = (await Api.UndoMergeEntries(source.Id))[0];

        restored.Should().BeEquivalentTo(source);
        var remaining = (await Api.GetEntry(last.Id))!;
        remaining.PublishIn.Select(p => p.Id).Should().Equal(publications[0].Id);
        remaining.ComplexFormTypes.Select(t => t.Id).Should().Equal(type.Id);
        remaining.Senses[0].SemanticDomains.Select(d => d.Id).Should().Equal(Domains[1].Id);
    }

    /// <summary>Both come back, so neither has to leave it for the other</summary>
    [Fact]
    public async Task Undo_OfTwoMeaningsWithTheSameDomain_TakesItBack()
    {
        await Api.AddSemanticDomainToSense(Source.Senses[1].Id, Domains[0]);
        await Reload();
        await Merge(null, (Source.Senses[0], Target.Senses[0]), (Source.Senses[1], Target.Senses[0]));

        await Api.UndoMergeEntries(Source.Id);

        (await Api.GetEntry(Source.Id)).Should().BeEquivalentTo(Source);
        (await Api.GetEntry(Target.Id)).Should().BeEquivalentTo(Target);
    }

    /// <summary>The other meaning was in the remaining word, which is gone by now</summary>
    [Fact]
    public async Task Undo_LeavesWhatCameFromAMeaningThatCantComeBack()
    {
        await Api.AddSemanticDomainToSense(Target.Senses[1].Id, Domains[0]);
        var picture = await AddPicture(Target.Senses[1]);
        var elsewhere = await CreateEntry("elsewhere");
        await Reload();
        var remaining = Target.Senses[0].Id;
        await Merge(null, (Source.Senses[0], Target.Senses[0]), (Target.Senses[1], Target.Senses[0]));
        await Api.MoveSense(elsewhere.Id, remaining, new BetweenPosition(null, null), MoveKind.Reparent);
        await Api.DeleteEntry(Target.Id);

        await Api.UndoMergeEntries(Source.Id);

        var sense = (await Api.GetSense(remaining))!;
        sense.SemanticDomains.Select(d => d.Id).Should().BeEquivalentTo(Domains.Select(d => d.Id));
        sense.Pictures.Should().ContainSingle().Which.Id.Should().Be(picture.Id);
    }

    [Fact]
    public async Task Undo_LeavesWhatSomebodyAddedLater_AfterItWasRemovedBetweenTwoMerges()
    {
        var last = await CreateEntry("last");
        var publication = await Api.CreatePublication(new() { Id = Guid.NewGuid(), Name = { { "en", "publication" } } });
        await Api.AddPublication(Source.Id, publication.Id);
        await Reload();
        var source = Source;
        await Merge();
        await Api.RemovePublication(Target.Id, publication.Id);
        (Source, Target) = ((await Api.GetEntry(Target.Id))!, last);
        await Merge();
        await Api.AddPublication(last.Id, publication.Id);

        await Api.UndoMergeEntries(source.Id);

        (await Api.GetEntry(last.Id))!.PublishIn.Should().ContainSingle();
    }

    [Fact]
    public async Task Undo_KeepsALaterMorphType()
    {
        await Merge(result => result.MorphType = MorphTypeKind.Root);
        await Api.UpdateEntry(Target.Id, new UpdateObjectInput<Entry>().Set(e => e.MorphType, MorphTypeKind.BoundRoot));

        await Api.UndoMergeEntries(Source.Id);

        (await Api.GetEntry(Target.Id))!.MorphType.Should().Be(MorphTypeKind.BoundRoot);
    }

    /// <summary>The merge dropped the link of the source, because the target had the same. Deleting that one later says nothing about the other</summary>
    [Fact]
    public async Task Undo_BringsARepeatedLinkBack_AlsoWhenTheOtherWasDeletedLater()
    {
        var (other, complexForm) = (await CreateEntry("other"), await CreateEntry("complex form"));
        foreach (var entry in new[] { Source, Target })
        {
            await Api.CreateVariant(Variant.FromEntries(entry, other));
            await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, entry));
        }
        await Reload();
        var merged = await Merge();
        await Api.DeleteVariant(merged.VariantOf.Single());
        await Api.DeleteComplexFormComponent(merged.ComplexForms.Single());

        var source = (await Api.UndoMergeEntries(Source.Id))[0];

        source.VariantOf.Should().ContainSingle().Which.MainEntryId.Should().Be(other.Id);
        source.ComplexForms.Should().ContainSingle().Which.ComplexFormEntryId.Should().Be(complexForm.Id);
        var target = (await Api.GetEntry(Target.Id))!;
        target.VariantOf.Should().BeEmpty();
        target.ComplexForms.Should().BeEmpty();
    }

    /// <summary>The other entry was merged too, and what came with the first merge went along</summary>
    [Fact]
    public async Task Undo_AfterTheTargetWasMerged()
    {
        var component = await CreateEntry("component");
        var last = await CreateEntry("last", Sense("l1"));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(Source, component));
        await Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(last, component));
        await Reload();
        var before = Source;
        await Merge(null, (Source.Senses[0], Target.Senses[0]));
        (Source, Target) = ((await Api.GetEntry(Target.Id))!, (await Api.GetEntry(last.Id))!);
        await Merge(null, (Source.Senses[0], Target.Senses[0]));

        var undone = await Api.UndoMergeEntries(before.Id);

        undone[0].Should().BeEquivalentTo(before);
        undone.Select(e => e.Id).Should().Equal(before.Id, last.Id);
        (await Api.GetEntry(last.Id))!.Senses.Select(s => s.Gloss["en"]).Should().Equal("l1", "t2");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Undo_OfSomethingThatWasntMerged_IsRefused(bool existed)
    {
        await Api.DeleteEntry(Source.Id);

        await FluentActions.Awaiting(() => Api.UndoMergeEntries(existed ? Source.Id : Guid.NewGuid())).Should().ThrowAsync<NotFoundException>();
    }
}
