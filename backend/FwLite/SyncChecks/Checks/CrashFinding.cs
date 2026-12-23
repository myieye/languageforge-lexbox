using System.Diagnostics;

namespace SyncChecks.Checks;

public static class CrashFinding
{
    // Our own namespaces. The frames of libraries they call say little about which sync step went wrong.
    private static readonly string[] SyncNamespaces = ["FwLiteProjectSync", "MiniLcm", "LcmCrdt", "FwDataMiniLcmBridge"];

    /// <summary>Names the exception and where it came from, but not its message, which can quote project content.</summary>
    public static Finding From(string step, Exception exception)
    {
        exception = exception.GetBaseException();
        var origin = new StackTrace(exception).GetFrames()
            .Select(f => f.GetMethod()?.DeclaringType)
            .FirstOrDefault(t => t?.Namespace is { } name && SyncNamespaces.Contains(name.Split('.')[0]));
        // The compiler puts an async method in a nested type named <Method>d__1
        var method = origin?.Name.Split('<', '>') is [_, { Length: > 0 } name, ..] ? $"{origin.DeclaringType?.Name}.{name}" : origin?.Name;
        return new Finding(FindingKind.Crash, $"{step}: {exception.GetType().Name} in {method ?? "unknown"}");
    }
}
