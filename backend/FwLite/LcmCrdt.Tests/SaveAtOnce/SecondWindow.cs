using Microsoft.Extensions.DependencyInjection;

namespace LcmCrdt.Tests.SaveAtOnce;

/// <summary>Opens a project file once more, with services of its own scope like a second window or a sync.</summary>
public sealed class SecondWindow(ServiceProvider services, AsyncServiceScope scope) : IAsyncDisposable
{
    public CrdtMiniLcmApi Api => (CrdtMiniLcmApi)scope.ServiceProvider.GetRequiredService<IMiniLcmApi>();
    public DataModel DataModel => scope.ServiceProvider.GetRequiredService<DataModel>();

    public static async Task<SecondWindow> Open(string dbPath, Action<IServiceCollection>? configure = null)
    {
        var collection = new ServiceCollection().AddTestLcmCrdtClient();
        configure?.Invoke(collection);
        var services = collection.BuildServiceProvider();
        var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CurrentProjectService>().SetupProjectContext(new CrdtProject("sena-3", dbPath));
        return new SecondWindow(services, scope);
    }

    public async ValueTask DisposeAsync()
    {
        await scope.DisposeAsync();
        await services.DisposeAsync();
    }
}
