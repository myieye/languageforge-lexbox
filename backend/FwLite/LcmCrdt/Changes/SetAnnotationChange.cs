using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

/// <summary>
/// Experiment, never to be merged. Creates the annotation or edits it: a slot has one id on every device, so the
/// second device to write it must not replace what the first wrote. It sets only the parts it names.
/// </summary>
public class SetAnnotationChange(Guid entityId, Guid subjectId, SubjectType subjectType, string kind, string? key, bool deleteWithSubject)
    : Change<Annotation>(entityId), ISelfNamedType<SetAnnotationChange>
{
    public Guid SubjectId { get; } = subjectId;
    public SubjectType SubjectType { get; } = subjectType;
    public string Kind { get; } = kind;
    public string? Key { get; } = key;
    public bool DeleteWithSubject { get; } = deleteWithSubject;

    public bool SetsValue { get; set; }
    public string? Value { get; set; }
    public bool SetsMedia { get; set; }
    public string? MediaUri { get; set; }
    /// <summary>One writing system of the text. Null or empty text clears it</summary>
    public WritingSystemId? Ws { get; set; }
    public RichString? Text { get; set; }
    public string? AuthorId { get; set; }
    /// <summary>
    /// False, the default: on a deleted annotation the change edits it in place, and it stays deleted. True: Harmony
    /// makes it again from this change alone, as it does for any change that can create.
    /// </summary>
    public bool Revives { get; set; }

    public override bool SupportsNewEntity() => Revives;

    public override async ValueTask<Annotation> NewEntity(Commit commit, IChangeContext context)
    {
        var annotation = new Annotation
        {
            Id = EntityId,
            SubjectId = SubjectId,
            SubjectType = SubjectType,
            Kind = Kind,
            Key = Key,
            DeleteWithSubject = DeleteWithSubject,
            DeletedAt = DeleteWithSubject && await context.IsObjectDeleted(SubjectId) ? commit.DateTime : null
        };
        await ApplyChange(annotation, context);
        return annotation;
    }

    public override ValueTask ApplyChange(Annotation entity, IChangeContext context)
    {
        if (SetsValue) entity.Value = Value;
        if (SetsMedia) entity.MediaUri = MediaUri;
        if (Ws is { } ws)
        {
            if (Text is null || Text.IsEmpty) entity.Text.Remove(ws);
            else entity.Text[ws] = Text;
        }
        if (AuthorId is not null) entity.AuthorId = AuthorId;
        return ValueTask.CompletedTask;
    }
}
