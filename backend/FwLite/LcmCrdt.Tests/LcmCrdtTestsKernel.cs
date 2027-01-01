using LinqToDB.Internal.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using MiniLcm.Project;

namespace LcmCrdt.Tests;

public static class LcmCrdtTestsKernel
{
    private static int _count;

    public static IServiceCollection AddTestLcmCrdtClient(this IServiceCollection services)
    {
        // Each test project leaves its compiled queries in linq2db's cache for the whole process. Once 10,000 are there, it keeps
        // the older ones that were used often and drops new ones, so a test that reads much compiles the same query thousands of times.
        if (Interlocked.Increment(ref _count) % 200 == 0) Query.ClearCaches();
        services.TryAddSingleton<IConfiguration>(new ConfigurationRoot([]));
        services.AddLogging(builder => builder.AddDebug());
        services.AddSingleton<IServerHttpClientProvider, FakeHttpClientProvider>();
        services.AddLcmCrdtClient();
        services.Configure<LcmCrdtConfig>(config => config.EnableProjectDataFileCache = false);
        return services;
    }

    private class FakeHttpClientProvider : IServerHttpClientProvider
    {
        public ValueTask<HttpClient> GetHttpClient()
        {
            throw new NotImplementedException();
        }

        public ValueTask<ConnectionStatus> ConnectionStatus(bool forceRefresh = false)
        {
            return ValueTask.FromResult(MiniLcm.Project.ConnectionStatus.Offline);
        }
    }
}
