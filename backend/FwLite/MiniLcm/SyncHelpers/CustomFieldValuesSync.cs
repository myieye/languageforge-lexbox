using MiniLcm.Models;

namespace MiniLcm.SyncHelpers;

public static class CustomFieldValuesSync
{
    /// <summary>Does nothing when one side doesn't say what its values are, see <see cref="CustomFieldValues.Diff"/></summary>
    public static async Task<int> Sync<T>(Guid entryId, Guid objectId, T before, T after, IMiniLcmApi api) where T : class, IHasCustomFields
    {
        var texts = CustomFieldValues.Diff(before.CustomFields, after.CustomFields);
        if (texts.Length == 0) return 0;
        await api.SetCustomFieldTexts<T>(entryId, objectId, texts);
        return 1;
    }
}
