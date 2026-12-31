using System.Text.Json.Serialization;

namespace MiniLcm.Models;

[JsonPolymorphic]
[JsonDerivedType(typeof(Entry), nameof(Entry))]
[JsonDerivedType(typeof(Sense), nameof(Sense))]
[JsonDerivedType(typeof(ExampleSentence), nameof(ExampleSentence))]
[JsonDerivedType(typeof(WritingSystem), nameof(WritingSystem))]
[JsonDerivedType(typeof(PartOfSpeech), nameof(PartOfSpeech))]
[JsonDerivedType(typeof(Publication), nameof(Publication))]
[JsonDerivedType(typeof(SemanticDomain), nameof(SemanticDomain))]
[JsonDerivedType(typeof(ComplexFormType), nameof(ComplexFormType))]
[JsonDerivedType(typeof(ComplexFormComponent), nameof(ComplexFormComponent))]
[JsonDerivedType(typeof(VariantType), nameof(VariantType))]
[JsonDerivedType(typeof(Variant), nameof(Variant))]
[JsonDerivedType(typeof(CustomFieldDefinition), nameof(CustomFieldDefinition))]
[JsonDerivedType(typeof(ReversalEntry), nameof(ReversalEntry))]
[JsonDerivedType(typeof(Lcm.EntryReference), nameof(Lcm.EntryReference))]
[JsonDerivedType(typeof(Lcm.ReversalIndex), nameof(Lcm.ReversalIndex))]
[JsonDerivedType(typeof(Lcm.Allomorph), nameof(Lcm.Allomorph))]
[JsonDerivedType(typeof(CustomView), nameof(CustomView))]
[JsonDerivedType(typeof(ViewAssignment), nameof(ViewAssignment))]
[JsonDerivedType(typeof(Plugin), nameof(Plugin))]
[JsonDerivedType(typeof(CommentThread), nameof(CommentThread))]
[JsonDerivedType(typeof(ReviewMark), nameof(ReviewMark))]
[JsonDerivedType(typeof(UserComment), nameof(UserComment))]
[JsonDerivedType(typeof(MorphType), nameof(MorphType))]
public interface IObjectWithId
{
    public Guid Id { get; }
    public DateTimeOffset? DeletedAt { get; set; }

    public Guid[] GetReferences();

    public void RemoveReference(Guid id, DateTimeOffset time);

    public IObjectWithId Copy();
}

public interface IObjectWithId<TSelf> : IObjectWithId where TSelf : IObjectWithId
{
    IObjectWithId IObjectWithId.Copy() => Copy();
    new TSelf Copy();
}
