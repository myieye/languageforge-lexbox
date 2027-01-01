using System.Reflection;

namespace LcmCrdt;

public class AppVersion
{
    public static readonly string Version = (typeof(AppVersion).Assembly)
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";

    /// <summary>like v2026-12-01-e0dd571c, the version that FW Lite shows and reports</summary>
    public static readonly string DisplayVersion = Version.Split('+')[0];
}
