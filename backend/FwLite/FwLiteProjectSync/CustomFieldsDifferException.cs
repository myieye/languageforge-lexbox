namespace FwLiteProjectSync;

/// <summary>FieldWorks and FieldWorks Lite don't have the same custom fields, and a merge would delete texts. The message is for users.</summary>
public class CustomFieldsDifferException(string message) : InvalidOperationException(message);
