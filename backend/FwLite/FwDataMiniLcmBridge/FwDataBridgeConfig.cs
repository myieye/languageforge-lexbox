using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Gridify;
using Microsoft.Win32;
using MiniLcm.Filtering;
using SIL.LCModel;

namespace FwDataMiniLcmBridge;

public class FwDataBridgeConfig
{
    private static string UnixDataFolder =>
        Environment.GetEnvironmentVariable("XDG_DATA_HOME") ??
        Path.Join(Environment.GetEnvironmentVariable("HOME") ?? "", ".local", "share");

    private static string UnixProgramFolder => UnixDataFolder;

    [SupportedOSPlatform("windows")]
    private static string WindowsDataFolder =>
        (string?)Registry.GetValue(@"HKEY_CURRENT_USER\Software\SIL\FieldWorks\9", "ProjectsDir", null)
        ?? (string?)Registry.GetValue(@"HKEY_LOCAL_MACHINE\Software\SIL\FieldWorks\9", "ProjectsDir", null)
        ?? @"C:\ProgramData\SIL\FieldWorks\Projects";

    [SupportedOSPlatform("windows")]
    private static string WindowsProgramFolder =>
        (string?)Registry.GetValue(@"HKEY_CURRENT_USER\Software\SIL\FieldWorks\9", "RootCodeDir", null)
        ?? (string?)Registry.GetValue(@"HKEY_LOCAL_MACHINE\Software\SIL\FieldWorks\9", "RootCodeDir", null)
        ?? @"C:\Program Files\SIL\FieldWorks 9";

    private static readonly string DataFolder =
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? WindowsDataFolder
            : Path.Join(UnixDataFolder, "fieldworks", "Projects");

    private static readonly string ProgramFolder =
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? WindowsProgramFolder
            : Path.Join(UnixProgramFolder, "fieldworks");

    public string ProjectsFolder { get; set; } = DataFolder;
    public string TemplatesFolder { get; set; } = Path.Join(ProgramFolder, "Templates");
    public bool AutoMigrateLcmData { get; set; } = false;

    /// <summary>
    /// For projects opened directly. Off until the app shows custom fields: then entries come with null <see cref="MiniLcm.Models.Entry.CustomFields"/>,
    /// which means "not known". The sync and the import read them in any case.
    /// </summary>
    public bool ReadCustomFieldValues { get; set; } = false;

    public GridifyMapper<ILexEntry> Mapper { get; set; } = EntryFilter.NewMapper(new LexEntryFilterMapProvider());
    internal GridifyMapper<LexSenseRow> SenseRowMapper { get; } = EntryFilter.NewMapper(new LexSenseRowFilterMapProvider());
}
