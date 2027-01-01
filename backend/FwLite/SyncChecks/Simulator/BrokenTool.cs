namespace SyncChecks.Simulator;

/// <summary>Makes a program that takes part in merging fail every time, until this is disposed.</summary>
public sealed class BrokenTool : IDisposable
{
    public const string MergeTool = "chorusmerge";
    public const string RepairTool = "FixFwData";

    private readonly string _path;

    public BrokenTool(string name)
    {
        _path = Path.Combine(AppContext.BaseDirectory, name);
        File.Move(_path, _path + ".working");
        PrivateRuntime.WriteScript(_path, "echo Broken by a test >&2; exit 5");
    }

    public void Dispose() => File.Move(_path + ".working", _path, overwrite: true);
}
