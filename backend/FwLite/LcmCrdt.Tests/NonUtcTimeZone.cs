using System.Runtime.CompilerServices;

namespace LcmCrdt.Tests;

// Timezone bugs don't show on a machine that runs in UTC, so DateTimeOffsetOrmParityTests fails there.
// Cloud machines run in UTC: give the test process the timezone that CI uses.
// Windows ignores TZ, so there the tests still ask for a timezone.
internal static class NonUtcTimeZone
{
    [ModuleInitializer]
    internal static void Set()
    {
        if (TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.UtcNow) != TimeSpan.Zero) return;
        Environment.SetEnvironmentVariable("TZ", "America/New_York");
        TimeZoneInfo.ClearCachedData();
    }
}
