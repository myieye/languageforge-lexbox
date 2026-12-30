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
        HomographNumber = entry.HomographNumber == 0 ? null : entry.HomographNumber;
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
    /// Only an import has numbers: those of FieldWorks, 0 too, also when they are wrong. Null for any other new entry:
    /// <see cref="NumberHomographChange"/> works it out in the replay. It isn't written then, because older apps can only read a number.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? HomographNumber { get; set; }

    /// <summary>
    /// An app from before <see cref="LcmCrdtKernel.HomographsModelVersion"/> stores a missing number as 0, and still has that 0 after its update.
    /// It keeps this member, which it doesn't know.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsNumberedInReplay { get => field || HomographNumber is null; set; }

    public override async ValueTask<Entry> NewEntity(Commit commit, IChangeContext context)
    {
        if (IsNumberedInReplay && context.AuthoredModelVersion() >= LcmCrdtKernel.HomographsModelVersion)
            context.Emit(new NumberHomographChange(EntityId));
        return new Entry
        {
            Id = EntityId,
            LexemeForm = LexemeForm ?? new MultiString(),
            CitationForm = CitationForm ?? new MultiString(),
            LiteralMeaning = LiteralMeaning ?? new(),
            Note = Note ?? new(),
            MorphType = MorphType ?? MiniLcm.Models.MorphTypeKind.Stem,
            HomographNumber = HomographNumber ?? 0,
            CustomFields = await context.CustomFieldsBeforeDelete<Entry>(EntityId),
        };
    }
}
