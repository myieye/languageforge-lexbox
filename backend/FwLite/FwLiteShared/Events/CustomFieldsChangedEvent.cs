namespace FwLiteShared.Events;

/// <summary>
/// A sync changed the definitions of custom fields; consumers re-query. Nothing else can, because FieldWorks owns them.
/// Not for the texts in them: those are part of an entry.
/// </summary>
public class CustomFieldsChangedEvent : IFwEvent
{
    public FwEventType Type => FwEventType.CustomFieldsChanged;
    public bool IsGlobal => false;
}
