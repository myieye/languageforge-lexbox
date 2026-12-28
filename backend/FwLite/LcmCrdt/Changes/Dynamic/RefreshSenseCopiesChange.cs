using LcmCrdt.Utils;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Dynamic;

/// <summary>
/// Replaces a sense's copies of its part of speech and semantic domains with their current state.
/// A dynamic change: <see cref="CopiedDataReactions"/> emits it, it is never authored or stored.
/// </summary>
public class RefreshSenseCopiesChange(Guid entityId) : EditChange<Sense>(entityId)
{
    public override async ValueTask ApplyChange(Sense entity, IChangeContext context)
    {
        if (entity.PartOfSpeechId is { } partOfSpeechId)
        {
            entity.PartOfSpeech = await context.GetLiveCopy<PartOfSpeech>(partOfSpeechId);
            if (entity.PartOfSpeech is null) entity.PartOfSpeechId = null;
        }

        entity.SemanticDomains = await context.GetLiveReferences(entity.SemanticDomains);
    }
}
