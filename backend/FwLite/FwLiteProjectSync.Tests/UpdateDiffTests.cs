using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using MiniLcm.Tests.AutoFakerHelpers;
using Soenneker.Utils.AutoBogus;
using Soenneker.Utils.AutoBogus.Config;

namespace FwLiteProjectSync.Tests;

public class UpdateDiffTests
{
    private static readonly AutoFaker AutoFaker = new(AutoFakerDefault.Config);

    [Fact]
    public void EntryDiffShouldUpdateAllFields()
    {
        var before = new Entry();
        var after = AutoFaker.Generate<Entry>();
        var entryDiffToUpdate = EntrySync.EntryDiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(entryDiffToUpdate);
        entryDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options =>
        {
            return options.Excluding(x => x.Id)
                .Excluding(x => x.DeletedAt).Excluding(x => x.Senses)
                .Excluding(x => x.Components)
                .Excluding(x => x.ComplexForms)
                .Excluding(x => x.VariantOf)
                .Excluding(x => x.Variants)
                .Excluding(x => x.ComplexFormTypes)
                .Excluding(x => x.PublishIn);
        });
    }

    [Fact]
    public void SenseDiffShouldUpdateAllFields()
    {
        var before = new Sense();
        var after = AutoFaker.Generate<Sense>();
        var senseDiffToUpdate = SenseSync.SenseDiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(senseDiffToUpdate);
        senseDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options.Excluding(x => x.Id)
            .Excluding(x => x.EntryId)
            // FieldWorks owns the tree: the sync copies it at the end, so that a comparison can never move a sense in it
            .Excluding(x => x.ParentSenseId)
            .Excluding(x => x.DeletedAt)
            .Excluding(x => x.ExampleSentences)
            .Excluding(x => x.Pictures)
            .Excluding(x => x.SemanticDomains)
            .Excluding(x => x.PartOfSpeech)
            .Excluding(x => x.PartOfSpeechId));
    }

    [Fact]
    public void ExampleSentenceDiffShouldUpdateAllFields()
    {
        var before = new ExampleSentence();
        var after = AutoFaker.Generate<ExampleSentence>();
        var exampleSentenceDiffToUpdate = ExampleSentenceSync.DiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(exampleSentenceDiffToUpdate);
        exampleSentenceDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.Id)
            .Excluding(x => x.DefaultFirstTranslationId)
            .Excluding(x => x.SenseId)
            .Excluding(x => x.Translations)
            .Excluding(x => x.DeletedAt));
    }

    [Fact]
    public void TranslationDiffShouldUpdateAllFields()
    {
        var before = new Translation();
        var after = AutoFaker.Generate<Translation>();
        var translationDiffToUpdate = ExampleSentenceSync.DiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(translationDiffToUpdate);
        translationDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.Id));
    }

    [Fact]
    public void MorphTypeDiffShouldUpdateAllFields()
    {
        var before = new MorphType { Kind = MorphTypeKind.Stem };
        var after = AutoFaker.Generate<MorphType>();
        after.Kind = before.Kind; // Kind is immutable per MorphTypeUpdateValidator
        var morphTypeDiffToUpdate = MorphTypeSync.MorphTypeDiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(morphTypeDiffToUpdate);
        morphTypeDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.Id)
            .Excluding(x => x.DeletedAt));
    }

    [Fact]
    public void SemanticDomainDiffShouldUpdateAllFields()
    {
        var before = new SemanticDomain();
        var after = AutoFaker.Generate<SemanticDomain>();
        var semanticDomainDiffToUpdate = SemanticDomainSync.SemanticDomainDiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(semanticDomainDiffToUpdate);
        semanticDomainDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.Id)
            .Excluding(x => x.DeletedAt)
            .Excluding(x => x.Predefined));
    }

    [Fact]
    public void PartOfSpeechDiffShouldUpdateAllFields()
    {
        var before = new PartOfSpeech();
        var after = AutoFaker.Generate<PartOfSpeech>();
        var partOfSpeechDiffToUpdate = PartOfSpeechSync.PartOfSpeechDiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(partOfSpeechDiffToUpdate);
        partOfSpeechDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.Id)
            .Excluding(x => x.DeletedAt)
            .Excluding(x => x.Predefined));
    }

    [Fact]
    public void PublicationDiffShouldUpdateAllFields()
    {
        var before = new Publication { Id = Guid.NewGuid() };
        var after = AutoFaker.Generate<Publication>();
        after.IsMain = true;
        var publicationDiffToUpdate = PublicationSync.DiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(publicationDiffToUpdate);
        publicationDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.Id)
            .Excluding(x => x.DeletedAt));
    }

    [Fact]
    public void ComplexFormTypeDiffShouldUpdateAllFields()
    {
        var before = new ComplexFormType { Name = new() };
        var after = AutoFaker.Generate<ComplexFormType>();
        var complexFormTypeDiffToUpdate = ComplexFormTypeSync.ComplexFormTypeDiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(complexFormTypeDiffToUpdate);
        complexFormTypeDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.Id)
            .Excluding(x => x.DeletedAt));
    }

    [Fact]
    public void PictureDiffShouldUpdateAllFields()
    {
        var before = new Picture();
        var after = AutoFaker.Generate<Picture>();
        var pictureDiffToUpdate = PictureSync.DiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(pictureDiffToUpdate);
        pictureDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.Id)
            .Excluding(x => x.Order));
    }

    [Fact]
    public void WritingSystemDiffShouldUpdateAllFields()
    {
        var after = AutoFaker.Generate<WritingSystem>();
        var before = new WritingSystem
        {
            Id = after.Id, WsId = after.WsId, Type = after.Type, Name = "", Abbreviation = "", Font = ""
        };
        var writingSystemDiffToUpdate = WritingSystemSync.WritingSystemDiffToUpdate(before, after);
        ArgumentNullException.ThrowIfNull(writingSystemDiffToUpdate);
        writingSystemDiffToUpdate.Apply(before);
        before.Should().BeEquivalentTo(after, options => options
            .Excluding(x => x.DeletedAt)
            .Excluding(x => x.Order)
            .Excluding(x => x.Exemplars));
    }
}
