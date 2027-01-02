namespace FwLiteShared.Events;

/// <summary>
/// Comment threads, comments or their local read status changed; consumers re-query.
/// </summary>
/// <param name="readStatusOnly">Someone read a comment here. A list of entries with unread comments keeps what it shows then.</param>
public class CommentsChangedEvent(bool readStatusOnly) : IFwEvent
{
    public bool ReadStatusOnly { get; } = readStatusOnly;
    public FwEventType Type => FwEventType.CommentsChanged;
    public bool IsGlobal => false;
}
