using Microsoft.Extensions.DependencyInjection;

namespace LcmCrdt;

/// <summary>
/// A copy of a CRDT project's db, open in its own scope
/// </summary>
public sealed class CrdtProjectCopy(CrdtMiniLcmApi api, AsyncServiceScope scope, Func<Task> cleanup) : IAsyncDisposable
{
    public CrdtMiniLcmApi Api { get; } = api;
    public IServiceProvider Services => scope.ServiceProvider;

    public async ValueTask DisposeAsync()
    {
        // finally so the files are deleted or released even if scope disposal throws.
        try
        {
            await scope.DisposeAsync();
        }
        finally
        {
            await cleanup();
        }
    }
}
