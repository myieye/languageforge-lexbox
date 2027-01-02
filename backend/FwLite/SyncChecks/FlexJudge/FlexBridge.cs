using Chorus.FileTypeHandlers;
using FwDataMiniLcmBridge;
using FwHeadless.Services;
using SIL.Progress;
using SyncChecks.Projects;
using SyncChecks.RawFwData;

namespace SyncChecks.FlexJudge;

/// <summary>
/// FLEx Bridge as in a Send/Receive: it splits the project into files, Chorus validates each before it commits them, and FLEx Bridge builds
/// the project again. Chorus takes back a commit with an invalid file, and nobody receives what the files don't hold.
/// </summary>
public static class FlexBridge
{
    /// <param name="copy">A copy, because the project is taken apart and built again</param>
    public static IReadOnlyList<Complaint> Judge(FwDataProject copy)
    {
        var before = ReadObjects(copy);
        var complaints = new List<Complaint>();
        lock (ProjectHistory.FlexBridgeLock)
        {
            FlexBridgeMetadataCache.Reset();
            LfMergeBridge.LfMergeBridge.DisassembleFwdataFile(new NullProgress(), false, copy.FilePath);
            complaints.AddRange(Validate(copy.ProjectFolder));
            LfMergeBridge.LfMergeBridge.ReassembleFwdataFile(new NullProgress(), false, copy.FilePath);
        }
        complaints.AddRange(RawComparison.FindDamage(before, ReadObjects(copy))
            .SelectMany(f => Enumerable.Repeat(new Complaint($"FLEx Bridge: round trip, {f.Kind} {f.Subject}", ""), f.Count)));
        return complaints;
    }

    // The way CommitCop does it: the first handler that knows a file decides
    private static IEnumerable<Complaint> Validate(string folder)
    {
        var handlers = ChorusFileTypeHandlerCollection.CreateWithInstalledHandlers();
        var validated = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (handlers.Handlers.FirstOrDefault(h => h.CanValidateFile(file)) is not { } handler) continue;
            validated++;
            if (handler.ValidateFile(file, new NullProgress()) is { Length: > 0 } message)
                yield return new($"FLEx Bridge: invalid {Path.GetExtension(file)} file", $"{Path.GetRelativePath(folder, file)}: {message}");
        }
        // Without the plugin that knows these files, everything would pass
        if (!handlers.Handlers.Any(h => h.GetType().Assembly.GetName().Name == "LibFLExBridge-ChorusPlugin") || validated < 20)
            throw new InvalidOperationException($"Chorus validated only {validated} files");
    }

    private static RawProject ReadObjects(FwDataProject project) => RawProject.Parse(File.ReadAllText(project.FilePath));
}
