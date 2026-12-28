using System.Text.Json.Serialization;
using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class ReplaceSemanticDomainChange : EditChange<Sense>, ISelfNamedType<ReplaceSemanticDomainChange>
{
    public ReplaceSemanticDomainChange(Guid oldSemanticDomainId, SemanticDomain semanticDomain, Guid entityId)
        : this(entityId, oldSemanticDomainId, semanticDomain.ToReference())
    {
    }

    // keeps the payload as it is, see AddSemanticDomainChange
    [JsonConstructor]
    private ReplaceSemanticDomainChange(Guid entityId, Guid oldSemanticDomainId, SemanticDomain semanticDomain) : base(entityId)
    {
        OldSemanticDomainId = oldSemanticDomainId;
        SemanticDomain = semanticDomain;
    }

    public Guid OldSemanticDomainId { get; }
    public SemanticDomain SemanticDomain { get; }

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        entity.SemanticDomains = [..entity.SemanticDomains.Where(s => s.Id != OldSemanticDomainId)];
        if (entity.SemanticDomains.Any(s => s.Id == SemanticDomain.Id)) return;
        if (await context.GetLiveCopy<SemanticDomain>(SemanticDomain.Id) is not { } semanticDomain) return;
        entity.SemanticDomains.Add(semanticDomain);
    }
}
