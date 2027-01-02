namespace LexBoxApi.Config;

public class ProjectLinksConfig
{
    public bool Enabled { get; set; } = false;
    public string AndroidPackageName { get; set; } = "org.sil.FwLiteMaui";
    /// <summary>
    /// SHA-256 fingerprints (AB:CD:...) of the certificates the Android app is signed with. A list, because the app from
    /// Google Play can have another one than a downloaded app. Empty: links open in the browser instead of the app.
    /// </summary>
    public string[] AndroidCertFingerprints { get; set; } = [];
}
