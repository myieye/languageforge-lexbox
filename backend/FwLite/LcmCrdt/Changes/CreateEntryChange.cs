using System.Text.Json.Serialization;
using LcmCrdt.Changes.Dynamic;
using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;


public class CreateEntryChange : CreateChange<Entry>, ISelfNamedType<CreateEntryChange>
{
    public CreateEntryChange(Entry entry) : base(entry.Id == Guid.Empty ? Guid.NewGuid() : entry.Id)
    {
        entry.Id = EntityId;
        LexemeForm = entry.LexemeForm;
        CitationForm = entry.CitationForm;
        LiteralMeaning = entry.LiteralMeaning;
        Note = entry.Note;
        MorphType = entry.MorphType;
        HomographNumber = entry.HomographNumber;
    }

    [JsonConstructor]
    private CreateEntryChange(Guid entityId) : base(entityId)
    {
    }

    public MultiString? LexemeForm { get; set; }

    public MultiString? CitationForm { get; set; }

    public RichMultiString? LiteralMeaning { get; set; }

    public RichMultiString? Note { get; set; }

    public MorphTypeKind? MorphType { get; set; }

    /// <summary>
    /// 0 leaves it to <see cref="NumberHomographChange"/>, which works it out in the replay. Only an import has other numbers, those of FieldWorks.
    /// It can't be null or left out: an app from before <see cref="LcmCrdtKernel.HomographsModelVersion"/> stores that as 0, and still has the 0 after its update.
    /// </summary>
    public int HomographNumber { get; set; }

    public override async ValueTask<Entry> NewEntity(Commit commit, IChangeContext context)
    {
        if (HomographNumber == 0 && context.AuthoredModelVersion() >= LcmCrdtKernel.HomographsModelVersion)
            context.Emit(new NumberHomographChange(EntityId));
        return new Entry
        {
            Id = EntityId,
            LexemeForm = LexemeForm ?? new MultiString(),
            CitationForm = CitationForm ?? new MultiString(),
            LiteralMeaning = LiteralMeaning ?? new(),
            Note = Note ?? new(),
            MorphType = MorphType ?? MiniLcm.Models.MorphTypeKind.Stem,
            HomographNumber = HomographNumber,
            CustomFields = await context.CustomFieldsBeforeDelete<Entry>(EntityId),
            // An older app that restores a word sends nothing of this
            Details = (MiniLcm.Models.Lcm.EntryDetails?)((await context.GetSnapshot(EntityId))?.Entity.DbObject as Entry)?.Details?.DeepCopy(),
        };
    }
}
