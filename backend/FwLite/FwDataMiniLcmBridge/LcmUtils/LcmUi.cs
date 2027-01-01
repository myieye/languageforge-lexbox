using System.ComponentModel;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.LcmUtils;

public class LfLcmUi(ISynchronizeInvoke synchronizeInvoke) : ILcmUI
{
    /// <summary>The caption liblcm gives every message about a failed save</summary>
    public const string SaveErrorCaption = "Problem Writing File";

    /// <summary>
    /// The first save error since the project was loaded. A later save doesn't make up for it: liblcm never writes the lost changes again.
    /// Not thrown, because liblcm saves on its own thread: that would swallow the exception and then hang when the project is closed.
    /// </summary>
    public string? SaveError { get; private set; }

    /// <summary>For every save that lost changes, on the thread that saves</summary>
    public event Action<string>? SaveFailed;

    private void OnSaveFailed(string error)
    {
        SaveError ??= error;
        SaveFailed?.Invoke(error);
    }

    /// <summary>Not a <see cref="SaveFailed"/>: the words are in another file. The error's own message can contain the project's path, so it's left out</summary>
    public void WritingSystemsNotSaved(Exception error) =>
        SaveError ??= $"The writing systems couldn't be saved ({error.GetType().Name})";

    /// <summary>
    /// Set once liblcm couldn't load all of an object that FW Lite reads or changes. It keeps such an object half empty, so from then on nothing may be read or saved.
    /// </summary>
    public UnreadableFwDataException? LoadError { get; private set; }

    public void DisplayCircularRefBreakerReport(string msg, string caption)
    {
        Console.WriteLine(msg);
    }

    public bool ConflictingSave()
    {
        Console.WriteLine("ConsoleLcmUI.ConflictingSave...");
        OnSaveFailed("The changes conflicted with those of another program and were dropped");
        // Revert to saved state
        return true;
    }

    public bool ConnectionLost()
    {
        throw new NotImplementedException();
    }

    public FileSelection ChooseFilesToUse()
    {
        throw new NotImplementedException();
    }

    public bool RestoreLinkedFilesInProjectFolder()
    {
        throw new NotImplementedException();
    }

    public YesNoCancel CannotRestoreLinkedFilesToOriginalLocation()
    {
        throw new NotImplementedException();
    }

    public void DisplayMessage(MessageType type, string message, string caption, string helpTopic)
    {
        if (caption == SaveErrorCaption) OnSaveFailed(message);
        Console.WriteLine("{0}: {1}", type, message);
    }

    public void ReportException(Exception error, bool isLethal)
    {
        Console.WriteLine("Got exception: {0}: {1}\n{2}", error.GetType(), error.Message, error);
        // liblcm copies records that nobody changed to the new file as they are, so an unreadable one outside the lexicon loses nothing
        if (!isLethal || UnreadableFwDataException.IsOutsideLexicon(error)) return;
        LoadError ??= new UnreadableFwDataException(error);
        // Also here, or whoever asked for the object would go on with it
        throw LoadError;
    }

    public void ReportDuplicateGuids(string errorText)
    {
        Console.WriteLine("Duplicate GUIDs: " + errorText);
    }

    public bool Retry(string msg, string caption)
    {
        Console.WriteLine(msg);
        return true;
    }

    public bool OfferToRestore(string projectPath, string backupPath)
    {
        return false;
    }

    public void Exit()
    {
        Console.WriteLine("Exiting");
    }

    public ISynchronizeInvoke SynchronizeInvoke => synchronizeInvoke;

    public DateTime LastActivityTime => DateTime.Now;
}
