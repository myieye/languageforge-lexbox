using MiniLcm.Models;

namespace MiniLcm;

/// <summary>
/// For tests that edit alone. The app itself always has to say whether somebody else's text may be replaced,
/// so that a wrapper can't forget to pass on that it may not.
/// </summary>
public static class UnconditionalSaves
{
    public static Task<Entry> UpdateEntry(this IMiniLcmWriteApi writeApi, Entry before, Entry after, IMiniLcmApi? api = null) =>
        writeApi.UpdateEntry(before, after, api, onlyIfUnchanged: false);

    public static Task DeleteEntry(this IMiniLcmWriteApi writeApi, Guid id) => writeApi.DeleteEntry(id, onlyIfStill: null);
}
