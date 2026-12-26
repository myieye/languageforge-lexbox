namespace MiniLcm.Push;

public static class SyncHttpHeaders
{
    /// <summary>The version of the app that syncs. Apps from before December 2026 don't send it.</summary>
    public const string AppVersion = "FwLite-App-Version";
}
