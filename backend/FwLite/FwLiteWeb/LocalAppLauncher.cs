using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FwLiteWeb;

public class LocalAppLauncher
{
    /// <summary>
    /// A server that listens on every address reports [::] or 0.0.0.0, which AllowedHosts refuses.
    /// </summary>
    public static string ToBrowserUrl(string serverUrl)
    {
        return serverUrl.Replace("://[::]", "://localhost").Replace("://0.0.0.0", "://localhost");
    }

    public static void LaunchBrowser(string url)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = true });
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Process.Start("open", url);
        }
    }
}
