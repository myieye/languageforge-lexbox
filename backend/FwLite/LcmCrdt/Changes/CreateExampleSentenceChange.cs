using System.ComponentModel;
using System.Text.Json.Serialization;
using LcmCrdt.Changes.Merging;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class CreateExampleSentenceChange: CreateChange<ExampleSentence>, ISelfNamedType<CreateExampleSentenceChange>
{
    public CreateExampleSentenceChange(ExampleSentence exampleSentence, Guid senseId)
        : base(exampleSentence.Id == Guid.Empty ? Guid.NewGuid() : exampleSentence.Id)
    {
        exampleSentence.Id = EntityId;
        SenseId = senseId;
        Order = exampleSentence.Order;
        Sentence = exampleSentence.Sentence;
        // only when authoring: replaying a stored change must give the same ids on every device
        foreach (var translation in exampleSentence.Translations)
        {
            if (translation.Id == Guid.Empty) translation.Id = Guid.NewGuid();
        }
        Translations = exampleSentence.Translations;
        Reference = exampleSentence.Reference;
    }

    [JsonConstructor]
    private CreateExampleSentenceChange(Guid entityId, Guid senseId) : base(entityId)
    {
        SenseId = senseId;
    }

    public Guid SenseId { get; init; }
    public double Order { get; set; }
    public RichMultiString? Sentence { get; set; }
    public IList<Translation>? Translations { get; set; }
    [Obsolete("Use Translations instead")]
    [Browsable(false), EditorBrowsable(EditorBrowsableState.Never)]
    // read-only for legacy changes, new changes leave it null and should not write the key
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RichMultiString? Translation { get; set; }
    public RichString? Reference { get; set; }

    public override async ValueTask<ExampleSentence> NewEntity(Commit commit, IChangeContext context)
    {
#pragma warning disable CS0618 // Type or member is obsolete
        var translations = Translations ?? (Translation is { Count: > 0 }
            ? [MiniLcm.Models.Translation.FromMultiString(Translation)]
            : []);
#pragma warning restore CS0618 // Type or member is obsolete
        var senseId = await context.FollowMerges(SenseId, new MovedByMerge(EntityId, Order));
        return new ExampleSentence
        {
            Id = EntityId,
            SenseId = senseId,
            Order = Order,
            Sentence = Sentence ?? new(),
            Translations = translations,
            Reference = Reference,
            CustomFields = await context.CustomFieldsBeforeDelete<ExampleSentence>(EntityId),
            DeletedAt = await context.IsObjectDeleted(senseId) ? commit.DateTime : (DateTime?)null
        };
    }
}
