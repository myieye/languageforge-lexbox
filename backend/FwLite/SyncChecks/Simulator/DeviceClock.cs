namespace SyncChecks.Simulator;

/// <summary>The clock of one device. It is as wrong as <paramref name="offset"/> says, and can be stopped.</summary>
/// <param name="wholeMicroseconds">Whether times survive being stored in Postgres unchanged</param>
public class DeviceClock(TimeSpan offset = default, bool wholeMicroseconds = false) : TimeProvider
{
    private DateTimeOffset? _stoppedAt;

    public override DateTimeOffset GetUtcNow()
    {
        if (_stoppedAt is { } stoppedAt) return stoppedAt;
        var now = System.GetUtcNow() + offset;
        return wholeMicroseconds ? ToWholeMicroseconds(now) : now;
    }

    /// <summary>Everything done from now on happens at the same moment.</summary>
    public void Stop() => _stoppedAt = GetUtcNow();

    /// <summary>Stops at a time that Postgres can't store exactly, as nine in ten times are.</summary>
    public void StopBetweenMicroseconds() => _stoppedAt = ToWholeMicroseconds(GetUtcNow()).AddTicks(5);

    public static DateTimeOffset ToWholeMicroseconds(DateTimeOffset time) => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond));
}
