using System.Text.Json.Serialization;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class AddSemanticDomainChange : EditChange<Sense>, ISelfNamedType<AddSemanticDomainChange>
{
    public AddSemanticDomainChange(SemanticDomain semanticDomain, Guid entityId) : this(entityId, semanticDomain.ToReference())
    {
    }

    // for reading a stored change, whose payload stays as its author wrote it
    [JsonConstructor]
    private AddSemanticDomainChange(Guid entityId, SemanticDomain semanticDomain) : base(entityId)
    {
        SemanticDomain = semanticDomain;
    }

    public SemanticDomain SemanticDomain { get; }

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        entity.FromMerged?.Remove(SemanticDomain.Id); // also when a merge brought it already: from now on it is its own
        if (entity.SemanticDomains.Any(s => s.Id == SemanticDomain.Id)) return;
        // the domain as it is now, not the author's copy, which a rename may have made stale
        if (await context.GetLiveReference(SemanticDomain.Id) is not { } semanticDomain) return;
        entity.SemanticDomains.Add(semanticDomain);
    }
}
