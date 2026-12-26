namespace FwLiteWeb;

public class FwLiteWebConfig
{
    /// <summary>
    /// One folder for the projects, the sign-in and failed syncs, created when missing. <c>LcmCrdt:ProjectPath</c> and
    /// <c>Auth:CacheFileName</c> still win for their own part. Without any of these it is all in the working directory.
    /// </summary>
    public string? BaseDataDir { get; init; } = null;
    /// <summary>Lets every website the user visits read and change their dictionaries. See <see cref="OtherSiteGuard"/>.</summary>
    public bool CorsAllowAny { get; init; } = false;
    public bool OpenBrowser { get; init; } = true;
    public string? LogFileName { get; init; } = null;
    public bool EnableFileLogging { get; init; } = true;
}
