using SIL.Harmony;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Lab;

public class LabSuggestChange(Guid entityId, Guid entryId, string? beforeJson, string? afterJson, string? authorId)
    : CreateChange<LabSuggestion>(entityId), ISelfNamedType<LabSuggestChange>
{
    public Guid EntryId { get; } = entryId;
    public string? BeforeJson { get; } = beforeJson;
    public string? AfterJson { get; } = afterJson;
    public string? AuthorId { get; } = authorId;

    public override ValueTask<LabSuggestion> NewEntity(Commit commit, IChangeContext context)
    {
        return ValueTask.FromResult(new LabSuggestion
        {
            Id = EntityId,
            EntryId = EntryId,
            BeforeJson = BeforeJson,
            AfterJson = AfterJson,
            AuthorId = AuthorId
        });
    }
}

/// <summary>The author goes on working: the whole suggestion is replaced by its newest state.</summary>
public class LabReviseSuggestionChange(Guid entityId, string? afterJson)
    : EditChange<LabSuggestion>(entityId), ISelfNamedType<LabReviseSuggestionChange>
{
    public string? AfterJson { get; } = afterJson;

    public override ValueTask ApplyChange(LabSuggestion entity, IChangeContext context)
    {
        entity.AfterJson = AfterJson;
        return ValueTask.CompletedTask;
    }
}

public class LabDecideSuggestionChange(Guid entityId, LabSuggestionStatus status, string? decidedBy)
    : EditChange<LabSuggestion>(entityId), ISelfNamedType<LabDecideSuggestionChange>
{
    public LabSuggestionStatus Status { get; } = status;
    public string? DecidedBy { get; } = decidedBy;

    public override ValueTask ApplyChange(LabSuggestion entity, IChangeContext context)
    {
        entity.Status = Status;
        entity.DecidedBy = DecidedBy;
        return ValueTask.CompletedTask;
    }
}
