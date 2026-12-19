using System.Text.Json.Serialization;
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
        SemanticDomains = sense.SemanticDomains;
        Gloss = sense.Gloss;
        PartOfSpeechId = sense.PartOfSpeech?.Id ?? sense.PartOfSpeechId;
        // pictures are created by their own changes now, see CrdtSenseApi.NewSenseChanges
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
    /// <summary>
    /// Legacy: from when pictures lived inside their sense. Only set in changes from history, which emit a
    /// <see cref="CreatePictureChange"/> for each.
    /// </summary>
    public List<Picture>? Pictures { get; set; }

    public override async ValueTask<Sense> NewEntity(Commit commit, IChangeContext context)
    {
        var partOfSpeech = PartOfSpeechId is null ? null : await context.GetLiveCopy<PartOfSpeech>(PartOfSpeechId.Value);
        EmitLegacyPictures(context);
        return new Sense
        {
            Id = EntityId,
            EntryId = EntryId,
            Order = Order,
            Definition = Definition ?? new(),
            Gloss = Gloss ?? new MultiString(),
            PartOfSpeech = partOfSpeech,
            PartOfSpeechId = partOfSpeech?.Id,
            // the domains as they are now, not the author's copies
            SemanticDomains = await context.GetLiveCopies(SemanticDomains ?? []),
            DeletedAt = await context.IsObjectDeleted(EntryId) ? commit.DateTime : (DateTime?)null
        };
    }

    private void EmitLegacyPictures(IChangeContext context)
    {
        if (Pictures is null) return;
        for (var i = 0; i < Pictures.Count; i++)
        {
            var picture = Pictures[i].Copy();
            if (picture.Id == Guid.Empty) picture.Id = Picture.LegacyId(EntityId, i);
            context.Emit(new CreatePictureChange(picture, EntityId));
        }
    }
}
