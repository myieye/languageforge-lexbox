namespace FwLiteShared.Events;

/// <summary>
/// A sync brought new or changed writing systems; consumers re-query.
/// </summary>
public class WritingSystemsChangedEvent : IFwEvent
{
    public FwEventType Type => FwEventType.WritingSystemsChanged;
    public bool IsGlobal => false;
}
