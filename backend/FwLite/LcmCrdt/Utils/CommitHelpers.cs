using SIL.Harmony.Core;

namespace LcmCrdt.Utils;

public static class CommitHelpers
{
    public const string SyncDateProp = "SyncDate";
    // Mirrored by SYSTEM_AUTHOR_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string SystemAuthorId = "00000000-0000-0000-0000-000000000001";
    public const string TemplateProp = "Template";
    // Author of the commits FwHeadless's merge writes. Mirrored by FIELDWORKS_AUTHOR_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string FieldWorksAuthorName = "FieldWorks";
    // Mirrored by pluginOf in frontend/viewer/src/lib/activity/utils.ts
    public const string PluginIdProp = "PluginId";
    public const string PluginNameProp = "PluginName";

    public static DateTimeOffset? SyncDate(this CommitBase commit)
    {
        var dateAsString = commit.Metadata[SyncDateProp];
        if (dateAsString is null) return null;
        if (DateTimeOffset.TryParse(dateAsString, out var result))
        {
            return result;
        }

        return null;
    }

    public static void SetSyncDate(this CommitBase commit, DateTimeOffset? syncDate)
    {
        commit.Metadata[SyncDateProp] = syncDate?.ToString("u");
    }

    public static void StampAsTemplate(CommitMetadata metadata)
    {
        metadata.AuthorId = SystemAuthorId;
        metadata.AuthorName = null;
        metadata[TemplateProp] = "true";
    }

    /// <summary>
    /// Records the plugin that made a change; the user who approved it stays the author.
    /// The name is stored, not looked up later, so activity shows the plugin as it was when it ran.
    /// </summary>
    public static Action<CommitMetadata> StampAsPlugin(Plugin plugin)
    {
        return metadata =>
        {
            metadata[PluginIdProp] = plugin.Id.ToString();
            metadata[PluginNameProp] = plugin.Name;
        };
    }
}
