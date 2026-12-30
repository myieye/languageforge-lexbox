using System.Diagnostics.CodeAnalysis;
using System.Text;
using MiniLcm.Models;
using MiniLcm.Wrappers;

namespace MiniLcm.Normalization;

public class MiniLcmApiQueryNormalizationWrapperFactory() : IMiniLcmWrapperFactory
{
    public IMiniLcmApi Create(IMiniLcmApi api, IProjectIdentifier _unused) => Create(api);

    public IMiniLcmApi Create(IMiniLcmApi api)
    {
        return new MiniLcmApiQueryNormalizationWrapper(api);
    }
}

public partial class MiniLcmApiQueryNormalizationWrapper(
    IMiniLcmApi api) : IMiniLcmApi
{
    public const NormalizationForm Form = NormalizationForm.FormD;

    [BeaKona.AutoInterface(IncludeBaseInterfaces = true, MemberMatch = BeaKona.MemberMatchTypes.Any)]
    private readonly IMiniLcmApi _api = api;

    // ********** Overrides go here **********

    public IAsyncEnumerable<Entry> SearchEntries(string query, QueryOptions? options = null)
    {
        return _api.SearchEntries(NormalizeQuery(query), options?.Normalized(Form));
    }

    public Task<int> CountEntries(string? query = null, FilterQueryOptions? options = null)
    {
        return _api.CountEntries(NormalizeQuery(query), options?.Normalized(Form));
    }

    public IAsyncEnumerable<Entry> GetEntries(QueryOptions? options = null)
    {
        return _api.GetEntries(options?.Normalized(Form));
    }

    public Task<int> GetEntryIndex(Guid entryId, string? query = null, IndexQueryOptions? options = null)
    {
        return _api.GetEntryIndex(entryId, NormalizeQuery(query), options?.Normalized(Form));
    }

    public IAsyncEnumerable<GlossRow> GetGlossRows(string? query = null, GlossRowOptions? options = null)
    {
        return _api.GetGlossRows(NormalizeQuery(query), options?.Normalized(Form));
    }

    public Task<GlossRowCount> CountGlossRows(string? query = null, GlossRowOptions? options = null)
    {
        return _api.CountGlossRows(NormalizeQuery(query), options?.Normalized(Form));
    }

    public Task<int> GetGlossRowIndex(Guid entryId, Guid? senseId = null, string? query = null, GlossRowOptions? options = null)
    {
        return _api.GetGlossRowIndex(entryId, senseId, NormalizeQuery(query), options?.Normalized(Form));
    }

    public Task<EntryLetter[]> GetGlossLetters(string? query = null, GlossRowOptions? options = null)
    {
        return _api.GetGlossLetters(NormalizeQuery(query), options?.Normalized(Form));
    }

    public Task<EntryLetter[]> GetEntryLetters(string? query = null, IndexQueryOptions? options = null)
    {
        return _api.GetEntryLetters(NormalizeQuery(query), options?.Normalized(Form));
    }

    /// <summary>A space typed before or after the search text is not part of what the user is looking for.</summary>
    [return: NotNullIfNotNull(nameof(query))]
    private static string? NormalizeQuery(string? query)
    {
        return query?.Trim().Normalize(Form);
    }

    public Task<Guid[]> FindReversalEntries(WritingSystemId writingSystem, string? query = null, bool matchDiacritics = false)
    {
        return _api.FindReversalEntries(writingSystem, query?.Normalize(Form), matchDiacritics);
    }

    void IDisposable.Dispose()
    {
    }
}
