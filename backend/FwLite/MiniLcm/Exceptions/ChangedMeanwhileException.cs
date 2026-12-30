namespace MiniLcm.Exceptions;

/// <summary>Nothing was saved, because something that an edit changes isn't as it was when the edit began</summary>
public class ChangedMeanwhileException(Guid entryId) : Exception($"entry {entryId} was changed since the edit began");
