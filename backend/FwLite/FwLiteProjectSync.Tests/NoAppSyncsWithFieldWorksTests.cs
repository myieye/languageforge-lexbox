using System.Runtime.CompilerServices;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// A sync that is stopped after it has saved FieldWorks and before it has saved the snapshot costs people edits, unless something finishes it.
/// Only FwHeadless does that, with its PendingMergeService. The apps only import a FieldWorks project, which doesn't write to it.
/// The command line of FwLiteProjectSync and the LcmDebugger do sync, without that protection. Both are for developers and aren't released.
/// </summary>
public class NoAppSyncsWithFieldWorksTests
{
    [Theory]
    [InlineData("FwLiteShared")]
    [InlineData("FwLiteWeb")]
    [InlineData("FwLiteMaui")]
    public void AnAppThatStartsToSync_HasToFinishStoppedSyncsFirst(string app)
    {
        var files = Directory.GetFiles(Path.Join(FwLiteFolder(), app), "*.cs", SearchOption.AllDirectories);
        files.Should().NotBeEmpty();
        files.Where(file => File.ReadAllText(file).Contains(nameof(CrdtFwdataProjectSyncService))).Should().BeEmpty();
    }

    private static string FwLiteFolder([CallerFilePath] string thisFile = "") => Path.GetFullPath(Path.Join(Path.GetDirectoryName(thisFile), ".."));
}
