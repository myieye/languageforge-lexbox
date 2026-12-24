namespace FwLiteProjectSync;

public static class AtomicFile
{
    /// <summary>
    /// Writes beside the file and then moves the result into place, so that there is always a complete file: the old one or the new one.
    /// </summary>
    public static async Task Write(string path, Func<Stream, Task> write)
    {
        // Unique, so that two writes at once can't move each other's unfinished file
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var file = new FileStream(tempPath, FileMode.CreateNew))
            {
                await write(file);
                // The content has to be on disk before the move, or a power cut could leave an empty file under the final name.
                // It can still undo the whole move.
                file.Flush(flushToDisk: true);
            }
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
}
