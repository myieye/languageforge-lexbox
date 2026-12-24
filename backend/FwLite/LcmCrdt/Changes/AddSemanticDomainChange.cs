using System.Text.Json.Serialization;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class AddSemanticDomainChange : EditChange<Sense>, ISelfNamedType<AddSemanticDomainChange>
{
    public AddSemanticDomainChange(SemanticDomain semanticDomain, Guid entityId) : this(entityId, semanticDomain.ToReference())
    {
    }

    // keeps the payload as it is: an old change holds a description and must replay to the same sense on every client
    [JsonConstructor]
    private AddSemanticDomainChange(Guid entityId, SemanticDomain semanticDomain) : base(entityId)
    {
        SemanticDomain = semanticDomain;
    }

    public SemanticDomain SemanticDomain { get; }

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        if (entity.SemanticDomains.Any(s => s.Id == SemanticDomain.Id)) return;
        if (await context.IsObjectDeleted(SemanticDomain.Id)) return;
        entity.SemanticDomains.Add(SemanticDomain);
    }
}
