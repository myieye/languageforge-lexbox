namespace FwLiteWeb;

public class FwLiteWebConfig
{
    /// <summary>Lets every website the user visits read and change their dictionaries. See <see cref="OtherSiteGuard"/>.</summary>
    public bool CorsAllowAny { get; init; } = false;
    public bool OpenBrowser { get; init; } = true;
    public string? LogFileName { get; init; } = null;
    public bool EnableFileLogging { get; init; } = true;
}
