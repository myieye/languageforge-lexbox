using MiniLcm.Models;

namespace MiniLcm;

public partial interface IMiniLcmReadApi
{
    /// <summary>All custom fields of entries, senses and example sentences, also those whose type FieldWorks Lite can't show</summary>
    IAsyncEnumerable<CustomFieldDefinition> GetCustomFieldDefinitions();
}
