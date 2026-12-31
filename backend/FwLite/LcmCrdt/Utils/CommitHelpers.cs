using SIL.Harmony.Core;

namespace LcmCrdt.Utils;

public static class CommitHelpers
{
    public const string SyncDateProp = "SyncDate";
    // Mirrored by SYSTEM_AUTHOR_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string SystemAuthorId = "00000000-0000-0000-0000-000000000001";
    public const string TemplateProp = "Template";
    // On a commit that restores a deleted entry, sense or example sentence: its id. Mirrored by RESTORED_ENTRY_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string RestoredEntryProp = "RestoredEntry";
    // On a commit that restores an older version of an object: the commit that was chosen. Mirrored by RESTORED_VERSION_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string RestoredVersionProp = "RestoredVersion";
    // On a commit that takes back what one change did to an object: the commit that was chosen. Mirrored by UNDONE_CHANGE_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string UndoneChangeProp = "UndoneChange";
    // Author of the commits FwHeadless's merge writes. Mirrored by FIELDWORKS_AUTHOR_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string FieldWorksAuthorName = "FieldWorks";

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

    public static bool IsRestore(this CommitBase commit) => commit.Metadata[RestoredEntryProp] is not null;

    public static Guid? RestoredEntryId(this CommitBase commit) =>
        Guid.TryParse(commit.Metadata[RestoredEntryProp], out var id) ? id : null;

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
}
