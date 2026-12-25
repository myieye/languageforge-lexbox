using MiniLcm.Models;

namespace MiniLcm;

public partial interface IMiniLcmWriteApi
{
    /// <summary>
    /// Adds a form after the entry's other allomorphs.
    /// </summary>
    /// <param name="form">Without the markers of the morph type</param>
    Task<Allomorph> AddAllomorph(Guid entryId, Guid id, MultiString form, MorphTypeKind morphType)
    {
        throw new NotSupportedException("Allomorphs are only supported by FieldWorks projects");
    }
}
