using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;
using SIL.Harmony.Entities;

namespace LcmCrdt.Changes;

public class AddSemanticDomainChange(SemanticDomain semanticDomain, Guid entityId)
    : EditChange<Sense>(entityId), ISelfNamedType<AddSemanticDomainChange>
{
    public SemanticDomain SemanticDomain { get; } = semanticDomain;

    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        if (entity.SemanticDomains.Any(s => s.Id == SemanticDomain.Id)) return;
        // the domain as it is now, not the author's copy, which a rename may have made stale
        if (await context.GetLiveCopy<SemanticDomain>(SemanticDomain.Id) is not { } semanticDomain) return;
        entity.SemanticDomains.Add(semanticDomain);
    }
}
