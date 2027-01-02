using Android.App;
using Android.Content;
using Android.OS;
using FwLiteShared.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FwLiteMaui;

/// <summary>
/// Receives links to a project (<c>https://lexbox.org/open/{id}</c>), then opens the app as its icon does.
/// Shows nothing itself: the viewer asks the user what to do with <see cref="OpenProjectService.PendingRequest"/>.
/// It has a task of its own, so that a link never becomes what Android restarts the app with.
/// </summary>
[Activity(Exported = true, NoHistory = true, ExcludeFromRecents = true, TaskAffinity = "",
    Theme = "@android:style/Theme.NoDisplay")]
//Android 11 and older only trust the link if every host in the manifest is verified, so no test servers in a release
[IntentFilter([Intent.ActionView],
    Categories = [Intent.CategoryBrowsable, Intent.CategoryDefault],
    DataScheme = "https", DataHost = "lexbox.org", DataPathPrefix = "/open/", AutoVerify = true)]
#if DEBUG
[IntentFilter([Intent.ActionView],
    Categories = [Intent.CategoryBrowsable, Intent.CategoryDefault],
    DataScheme = "https", DataHost = "staging.languagedepot.org", DataPathPrefix = "/open/")]
#endif
public class ProjectLinkActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var services = IPlatformApplication.Current?.Services;
        try
        {
            //only the address: any app can start this, with any extras
            if (Intent?.Action == Intent.ActionView) services?.GetRequiredService<OpenProjectService>().Receive(Intent.DataString);
            //brings a running app to the front as it is, e.g. with its login page open
            if (PackageName is not null && PackageManager?.GetLaunchIntentForPackage(PackageName) is { } launchApp)
            {
                //the app's icon sets no package, and Android 10 and older then see another intent: they would start a
                //second main activity, with a second web view, on top of the login page
                launchApp.SetPackage(null);
                StartActivity(launchApp);
            }
        }
        catch (Exception e)
        {
            services?.GetService<ILogger<ProjectLinkActivity>>()?.LogError(e, "Failed to handle a link to a project");
        }
        //a NoDisplay activity has to finish before it resumes
        Finish();
    }
}
