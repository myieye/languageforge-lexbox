namespace LexCore.Sync;

/// <summary>
/// The contract between Lexbox, which checks auth on /api/media requests and forwards them, and FwHeadless, which serves them.
/// </summary>
public static class MediaFileApi
{
    /// <summary>
    /// The id of the project the caller can manage, set by Lexbox on writes. FwHeadless trusts it, so Lexbox drops any copy the caller sent.
    /// </summary>
    public const string ManagedProjectHeader = "X-Lexbox-Managed-Project";
}
