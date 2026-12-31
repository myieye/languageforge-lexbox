using MiniLcm.Models;

namespace MiniLcm.Exceptions;

/// <summary>Nothing was saved, because something that an edit changes isn't as it was when the edit began</summary>
public class ChangedMeanwhileException(Entry current) : Exception($"entry {current.Id} was changed since the edit began")
{
    /// <summary>What the edit was compared with. For an update also with the parts that are in another entry by now.</summary>
    public Entry Current => current;
}
