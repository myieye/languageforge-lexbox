using MiniLcm;
using SIL.Harmony.Config;
using FwDataMiniLcmBridge;
using FwLiteProjectSync;
using SIL.Harmony;
using FwLiteShared;
using FwLiteShared.Analytics;
using FwLiteShared.Auth;
using FwLiteShared.Services;
using FwLiteWeb.Routes;
using MiniLcmWeb;
using LcmCrdt;
using FwLiteWeb.Services;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace FwLiteWeb;

public static class FwLiteWebKernel
{
    public static IServiceCollection AddFwLiteWebServices(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddHttpContextAccessor();
        // Before the services that read their own settings, so that those win
        services.UseBaseDataDir();
        services.AddSingleton<UrlContext>();
        services.AddSingleton<IRedirectUrlProvider, ServerRedirectUrlProvider>();
        services.AddFwDataBridge();
        services.AddFwLiteProjectSync();
        services.AddMiniLcmRouteServices();
        services.AddFwLiteShared(environment);
        services.Configure<AnalyticsConfig>(config => config.Host = MixpanelAnalytics.WebHost);
        services.AddSingleton<IPreferencesService, JsonFilePreferencesService>();

        services.AddSingleton<ITroubleshootingService, WebTroubleshootingService>();
        services.AddSingleton<IHostedService, NetworkChangeSyncTrigger>();
        services.AddOptions<FwLiteWebConfig>().BindConfiguration("FwLiteWeb");

        services.AddOptions<JsonOptions>().PostConfigure<IOptions<HarmonyConfig>>((jsonOptions, harmonyConfig) =>
        {
            // Runs after AddMiniLcmRouteServices' MiniLcm modifiers. Harmony adds its IChange/IObject polymorphism
            // (type-info modifier + change converter) so ChangeEntity<IChange> fields in sync payloads deserialize.
            harmonyConfig.Value.ConfigureExternalJsonOptions(jsonOptions.SerializerOptions);
        });
        return services;
    }

    private static void UseBaseDataDir(this IServiceCollection services)
    {
        SetFromBaseDataDir<LcmCrdtConfig>((config, dir) => config.ProjectPath = dir);
        SetFromBaseDataDir<AuthConfig>((config, dir) => config.CacheFileName = Path.Combine(dir, "msal.json"));
        SetFromBaseDataDir<HarmonyConfig>((config, dir) => config.FailedSyncOutputPath = Path.Combine(dir, "failedSyncs"));

        void SetFromBaseDataDir<TConfig>(Action<TConfig, string> set) where TConfig : class
        {
            services.AddOptions<TConfig>().Configure<IOptions<FwLiteWebConfig>>((config, webConfig) =>
            {
                if (webConfig.Value.BaseDataDir is { Length: > 0 } dir) set(config, Path.GetFullPath(dir));
            });
        }
    }
}
