using FwDataMiniLcmBridge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SyncChecks.Checks;

namespace SyncChecks.Simulator;

/// <summary>What it takes to open FLEx projects, without anything of FwLite or FwHeadless.</summary>
public static class FlexServices
{
    public static ServiceProvider Create() => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
        .AddLogging()
        .AddMemoryCache()
        .AddFwDataBridge(ServiceLifetime.Singleton)
        .AddSingleton<ErrorRecorder>()
        .AddSingleton<ILoggerProvider>(s => s.GetRequiredService<ErrorRecorder>())
        .BuildServiceProvider();
}
