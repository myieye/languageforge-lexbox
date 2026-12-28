using System.Reflection;
using MiniLcm;

namespace SyncChecks.FlexJudge;

/// <summary>Fails when FwLite gets a new way to write that nobody has compared with what FLEx does.</summary>
public class EveryWriteTests
{
    private const string NotInFieldWorks = "FieldWorks projects don't have them";
    private const string FieldWorksOwnsThem = "Only the sync calls it, and only on the FwLite side. Nobody can edit these in FwLite.";

    /// <summary>Writes without a comparison, each with the reason.</summary>
    private static readonly Dictionary<string, string> NotCompared = new()
    {
        [nameof(IMiniLcmApi.CreateMorphType)] = "FieldWorks has a fixed list of them, and refuses new ones",
        [nameof(IMiniLcmApi.UndoMergeEntries)] = "FLEx can only undo its last steps, which leaves no trace. FwLite's tests check that the entries are as they were.",
        [nameof(IMiniLcmApi.BulkImportSemanticDomains)] = "Calls CreateSemanticDomain, when a project is created",
        [nameof(IMiniLcmApi.BulkCreateEntries)] = "Calls CreateEntry, when a project is imported",
        [nameof(IMiniLcmApi.SaveFile)] = "Not compared yet: where FLEx copies a new file to, and what it calls it. Picture_Added uses a file that is there already.",
        [nameof(IMiniLcmApi.DeleteFile)] = "FieldWorks projects refuse it",
        [nameof(IMiniLcmApi.CreateReversalEntries)] = FieldWorksOwnsThem,
        [nameof(IMiniLcmApi.UpdateReversalEntries)] = FieldWorksOwnsThem,
        [nameof(IMiniLcmApi.DeleteReversalEntries)] = FieldWorksOwnsThem,
        [nameof(IMiniLcmApi.CreateCustomFieldDefinition)] = FieldWorksOwnsThem,
        [nameof(IMiniLcmApi.UpdateCustomFieldDefinition)] = FieldWorksOwnsThem,
        [nameof(IMiniLcmApi.DeleteCustomFieldDefinition)] = FieldWorksOwnsThem,
        [nameof(IMiniLcmApi.SetCustomFieldTexts)] = FieldWorksOwnsThem,
        [nameof(IMiniLcmApi.CreateCustomView)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.UpdateCustomView)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.DeleteCustomView)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.CreatePlugin)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.UpdatePlugin)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.DeletePlugin)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.CreateCommentThread)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.AddUserComment)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.EditUserComment)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.SetCommentThreadStatus)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.DeleteUserComment)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.DeleteCommentThread)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.MarkCommentRead)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.MarkCommentThreadUnread)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.MarkCommentThreadRead)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.MarkAllCommentsRead)] = NotInFieldWorks,
        [nameof(IMiniLcmApi.MarkCommentsUnread)] = NotInFieldWorks,
    };

    private static readonly MethodInfo[] Writes = typeof(IMiniLcmWriteApi).GetMethods();

    private static readonly HashSet<string> Compared = [.. typeof(SameEditComparison).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(SameEditComparison)))
        .SelectMany(t => t.GetMethods()).SelectMany(m => m.GetCustomAttribute<ComparesAttribute>()?.Writes ?? [])];

    /// <summary>The Submit methods are the sync's own way to make the same edit, which every comparison uses when it syncs.</summary>
    [Fact]
    public void EveryWrite_IsComparedWithFlex() =>
        Writes.Select(m => m.Name.StartsWith("Submit") ? m.Name["Submit".Length..] : m.Name).Distinct().Except(Compared).Should().BeEquivalentTo(NotCompared.Keys,
            "a new way to write needs a comparison with FLEx, see SameEditComparison, or a reason why it can't have one");

    /// <summary>The names above can't tell overloads apart. Those that take a patch are what the others call.</summary>
    [Fact]
    public void NoWrite_HasAnOverloadThatIsNotCompared() =>
        Writes.Where(m => !m.GetParameters().Any(p => p.ParameterType.IsGenericType && p.ParameterType.GetGenericTypeDefinition() == typeof(UpdateObjectInput<>)))
            .Select(m => m.Name).Should().OnlyHaveUniqueItems();
}
