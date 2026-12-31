using LcmCrdt.Merging;

namespace FwLiteShared.Events;

/// <summary>
/// A sync brought together a merge of two words and what somebody else wrote in the merged one meanwhile.
/// </summary>
public class LateEditsOfMergedEvent(LateEdits[] edits) : IFwEvent
{
    public FwEventType Type => FwEventType.LateEditsOfMerged;
    public bool IsGlobal => false;
    public LateEdits[] Edits { get; init; } = edits;
}
