using LinqToDB;

namespace LcmCrdt.Data;

/// <summary>
/// Which entry a comment thread belongs to: the one its subject is in now, or was in last if the subject was deleted.
/// A thread outlives its subject, so without the second half its comments would be counted as unread but found nowhere.
/// What was deleted before its sense or entry was merged still names that one, so the merges are followed from there.
/// </summary>
internal static class CommentSubjectQueries
{
    // The projected tables hold only what isn't deleted; the last snapshot still has the parent. Same order as Harmony's Commit.DefaultOrderDescending
    private const string LastParent = "(select upper(json_extract(s.Entity, '$.Obj.";
    private const string OfDeleted = "')) from Snapshots s inner join Commits c on c.Id = s.CommitId where s.EntityId = ";
    private const string Latest = """ order by c."DateTime" desc, c.Counter desc, c.Id desc limit 1)""";

    private const string ExampleSense = "coalesce((select x.SenseId from ExampleSentence x where x.Id = ct.SubjectId), "
        + LastParent + "SenseId" + OfDeleted + "ct.SubjectId" + Latest + ")";
    // Two people can merge two into each other, so it stops at some point. Both are gone then
    private const string FollowStart = "(with recursive f(Id, n) as (select ";
    private const string FollowNext = ", 0 union all select " + LastParent + "Merged.IntoId" + OfDeleted + "f.Id" + Latest + ", n + 1 from f where f.Id is not null and n < 100 and not exists (select 1 from ";
    private const string FollowEnd = " x where x.Id = f.Id)) select Id from f where Id is not null order by n desc limit 1)";

    private const string SubjectSense = "case ct.SubjectType when 2 then ct.SubjectId when 3 then " + FollowStart + ExampleSense + FollowNext + "Sense" + FollowEnd + " end";
    private const string SubjectEntry = "case ct.SubjectType when 1 then ct.SubjectId else " + FollowStart + "coalesce("
        + "(select y.EntryId from Sense y where y.Id = " + SubjectSense + "), "
        + LastParent + "EntryId" + OfDeleted + SubjectSense + Latest + ")" + FollowNext + "Entry" + FollowEnd + " end";

    private const string Unread = " inner join UserComment uc on uc.CommentThreadId = ct.Id inner join UnreadComments u on u.CommentId = uc.Id";

    // SQLite works out such a list once for the whole query, so a filter doesn't look up the subjects for every entry
    private const string OneIfIn = "(select 1 where {0} in (select " + SubjectEntry + " from CommentThread ct";

    private const string EntryOfThread = "(select " + SubjectEntry + " from CommentThread ct where ct.Id = {0})";

    /// <param name="entryId">from <see cref="AsText"/>: linq2db doesn't know how a Guid is stored where it isn't compared with a column</param>
    [Sql.Expression(EntryOfThread + " = {1}", ServerSideOnly = true, IsPredicate = true)]
    public static bool IsThreadOfEntry(Guid threadId, string entryId) => throw new NotSupportedException();

    public static string AsText(this Guid id) => id.ToString().ToUpperInvariant();

    [Sql.Expression("exists (select 1 from Entry e where e.Id = " + EntryOfThread + ")", ServerSideOnly = true, IsPredicate = true)]
    public static bool IsThreadOfExistingEntry(Guid threadId) => throw new NotSupportedException();

    /// <returns>null if there are none</returns>
    [Sql.Expression(OneIfIn + "))", ServerSideOnly = true, CanBeNull = true)]
    public static int? HasThreads(Guid entryId) => throw new NotSupportedException();

    /// <returns>null if there are none</returns>
    [Sql.Expression(OneIfIn + " where ct.Status = 0))", ServerSideOnly = true, CanBeNull = true)]
    public static int? HasOpenThreads(Guid entryId) => throw new NotSupportedException();

    /// <returns>null if there are none</returns>
    [Sql.Expression(OneIfIn + Unread + "))", ServerSideOnly = true, CanBeNull = true)]
    public static int? HasUnreadComments(Guid entryId) => throw new NotSupportedException();
}
