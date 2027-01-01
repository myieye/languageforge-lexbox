using System.Text.Json.Serialization;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Utils;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class CreateSenseChange: CreateChange<Sense>, ISelfNamedType<CreateSenseChange>
{
    public CreateSenseChange(Sense sense, Guid entryId) : base(sense.Id == Guid.Empty ? Guid.NewGuid() : sense.Id)
    {
        sense.Id = EntityId;
        EntryId = entryId;
        Order = sense.Order;
        Definition = sense.Definition;
        SemanticDomains = [..sense.SemanticDomains.Select(sd => sd.ToReference())];
        Gloss = sense.Gloss;
        PartOfSpeechId = sense.PartOfSpeech?.Id ?? sense.PartOfSpeechId;
        Pictures = sense.Pictures;
    }

    [JsonConstructor]
    private CreateSenseChange(Guid entityId, Guid entryId) : base(entityId)
    {
        EntryId = entryId;
    }

    public Guid EntryId { get; set; }
    public double Order { get; set; }
    public RichMultiString? Definition { get; set; }
    public MultiString? Gloss { get; set; }
    public Guid? PartOfSpeechId { get; set; }
    public IList<SemanticDomain>? SemanticDomains { get; set; }
    public List<Picture>? Pictures { get; set; }

    public override async ValueTask<Sense> NewEntity(Commit commit, IChangeContext context)
    {
        var partOfSpeech = PartOfSpeechId is null ? null : await context.GetLiveCopy<PartOfSpeech>(PartOfSpeechId.Value);
        var entryId = await context.FollowMerges(EntryId, new MovedByMerge(EntityId, Order));
        return new Sense
        {
            Id = EntityId,
            EntryId = entryId,
            Order = Order,
            Definition = Definition ?? new(),
            Gloss = Gloss ?? new MultiString(),
            PartOfSpeech = partOfSpeech,
            PartOfSpeechId = partOfSpeech?.Id,
            Pictures = Pictures ?? [],
            // the domains as they are now, not the author's copies
            SemanticDomains = await context.GetLiveReferences(SemanticDomains ?? []),
            CustomFields = await context.CustomFieldsBeforeDelete<Sense>(EntityId),
            DeletedAt = await context.IsObjectDeleted(entryId) ? commit.DateTime : (DateTime?)null
        };
    }
}
