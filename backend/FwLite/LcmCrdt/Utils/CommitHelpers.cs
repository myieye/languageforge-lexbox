using LcmCrdt.Harmony;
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
    // On what LateEditsOfMerged wrote: the id of the entry or sense whose text it is. Mirrored by TAKEN_ALONG_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string TakenAlongProp = "TakenAlong";
    // Author of the commits FwHeadless's merge writes. Mirrored by FIELDWORKS_AUTHOR_KEY in frontend/viewer/src/lib/activity/utils.ts
    public const string FieldWorksAuthorName = "FieldWorks";
    /// <summary>
    /// The client id for commits of FwHeadless's merge, the same in every project. Apps look for it, so it can never change.
    /// Unlike the author name, it isn't on the server's media commits. Merges without it aren't seen by <see cref="LexemeFormEdit"/>.
    /// </summary>
    public static readonly Guid FieldWorksClientId = new("4727b351-ef31-429d-9ab0-21a58faa8ea1");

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

    /// <summary>Written by <see cref="Merging.LateEditsOfMerged"/>, without a person asking</summary>
    public static bool IsTakenAlong(this CommitBase commit) => commit.Metadata[TakenAlongProp] is not null;

    /// <summary>
    /// The entry or sense whose text that is: one that was merged, or the one it was written to, when that only got its own text back
    /// beside what came from another
    /// </summary>
    public static Guid? TakenAlongFrom(this CommitMetadata metadata) => Guid.TryParse(metadata[TakenAlongProp], out var id) ? id : null;

    public static void StampAsTakenAlong(CommitMetadata metadata, Guid fromId) => metadata[TakenAlongProp] = fromId.ToString();

    public static void StampAsTemplate(CommitMetadata metadata)
    {
        metadata.AuthorId = SystemAuthorId;
        metadata.AuthorName = null;
        metadata[TemplateProp] = "true";
    }
}
