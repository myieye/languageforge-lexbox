namespace FwLiteShared.Events;

/// <summary>
/// The project's list of parts of speech changed; consumers re-query.
/// </summary>
public class PartsOfSpeechChangedEvent : IFwEvent
{
    public FwEventType Type => FwEventType.PartsOfSpeechChanged;
    public bool IsGlobal => false;
}
