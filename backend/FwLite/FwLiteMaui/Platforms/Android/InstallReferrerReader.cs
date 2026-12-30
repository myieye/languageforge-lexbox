using System.Globalization;
using Android.Content;
using FwLiteShared.Projects;
using FwLiteShared.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xamarin.Android.InstallReferrer.Api;

namespace FwLiteMaui;

/// <summary>
/// Picks up the project from the Google Play link that the app was installed with.
/// Play keeps answering the same for 90 days, so it is asked once per install. A saved flag wouldn't do:
/// Android restores preferences from a backup when the app is installed again.
/// </summary>
public sealed class InstallReferrerReader(
    IPreferencesService preferences,
    OpenProjectService openProjectService,
    ILogger<InstallReferrerReader> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var context = Android.App.Application.Context;
        var installTime = GetInstallTime(context);
        if (installTime is null || preferences.Get(nameof(PreferenceKey.InstallReferrerReadFor)) == installTime) return Task.CompletedTask;

        var client = InstallReferrerClient.NewBuilder(context)?.Build();
        client?.StartConnection(new Listener(this, client, installTime));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static string? GetInstallTime(Context context)
    {
        if (context.PackageName is null) return null;
        return context.PackageManager?.GetPackageInfo(context.PackageName, default(Android.Content.PM.PackageInfoFlags))
            ?.FirstInstallTime.ToString(CultureInfo.InvariantCulture);
    }

    private void OnConnected(InstallReferrerClient client, int responseCode, string installTime)
    {
        try
        {
            //try again on the next start
            if (responseCode is ServiceUnavailable or ServiceDisconnected) return;
            var referrer = responseCode == Ok ? client.InstallReferrer?.InstallReferrer : null;
            preferences.Set(nameof(PreferenceKey.InstallReferrerReadFor), installTime);
            if (OpenProjectRequest.GetLinkFromReferrer(referrer) is { } link) openProjectService.Receive(link);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Couldn't read the install referrer");
        }
        finally
        {
            client.EndConnection();
        }
    }

    //https://developer.android.com/reference/com/android/installreferrer/api/InstallReferrerClient.InstallReferrerResponse
    private const int ServiceDisconnected = -1;
    private const int Ok = 0;
    private const int ServiceUnavailable = 1;

    private sealed class Listener(InstallReferrerReader reader, InstallReferrerClient client, string installTime)
        : Java.Lang.Object, IInstallReferrerStateListener
    {
        public void OnInstallReferrerSetupFinished(int responseCode) => reader.OnConnected(client, responseCode, installTime);

        public void OnInstallReferrerServiceDisconnected()
        {
        }
    }
}
