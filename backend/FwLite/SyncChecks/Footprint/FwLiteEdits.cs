using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MiniLcm;
using MiniLcm.Models;
using SyncChecks.Checks;
using SyncChecks.RawFwData;

namespace SyncChecks.Footprint;

public static class FwLiteEdits
{
    /// <summary>Saves a changed copy of an entry, like the app does.</summary>
    public static Task EditEntry(this IMiniLcmApi api, RawObject entry, Action<Entry> edit) => api.EditEntry(entry.Guid, edit);

    public static async Task EditEntry(this IMiniLcmApi api, Guid id, Action<Entry> edit)
    {
        var before = await api.GetEntry(id) ?? throw new InvalidOperationException("FwLite doesn't have the entry");
        var after = before.Copy();
        edit(after);
        await api.UpdateEntry(before, after.Copy());
        await ThrowIfNotSaved(api, after);
    }

    public static async Task CreateAndCheckEntry(this IMiniLcmApi api, Entry entry)
    {
        await api.CreateEntry(entry.Copy());
        await ThrowIfNotSaved(api, entry);
    }

    // The same code saves an edit and syncs it, so what gets lost on saving is missing on both sides
    private static async Task ThrowIfNotSaved(IMiniLcmApi api, Entry edited)
    {
        var saved = await api.GetEntry(edited.Id);
        var project = ProjectSnapshot.Empty with { SemanticDomains = await api.GetSemanticDomains().ToArrayAsync() };
        var lost = SnapshotComparison.Compare(FindingKind.EditNotSaved,
            project with { Entries = [Normalized(edited)] }, project with { Entries = saved is null ? [] : [saved] })
            // FwLite fills in headwords, the ids of owners and homograph numbers itself
            .Where(f => !f.Subject.EndsWith("Headword") && f.Subject != "Entries.HomographNumber" && !f.Subject.EndsWith(".SenseId") && !f.Subject.EndsWith("Senses.EntryId")).ToArray();
        if (lost.Length > 0) throw new EditNotSavedException(lost);
    }

    // People type composed text, and FwLite saves it decomposed
    private static Entry Normalized(Entry entry) =>
        JsonSerializer.Deserialize<Entry>(JsonSerializer.Serialize(entry, NotEscaped).Normalize(NormalizationForm.FormD), NotEscaped)!;

    private static readonly JsonSerializerOptions NotEscaped = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}

public class EditNotSavedException(IReadOnlyList<Finding> findings) : Exception("FwLite saved something else than the edit")
{
    public IReadOnlyList<Finding> Findings => findings;
}
