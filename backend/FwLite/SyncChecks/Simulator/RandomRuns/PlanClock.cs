namespace SyncChecks.Simulator.RandomRuns;

/// <summary>The real time in a plan. It only goes on between steps, so that a plan does the same every time.</summary>
public class PlanTime
{
    public DateTimeOffset Now { get; private set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public void Pass(TimeSpan time) => Now += time;
}

/// <summary>The clock of one device in a plan</summary>
/// <param name="device">The number of the device. Two devices never have exactly the same time, because then chance would decide whose edit is later.</param>
/// <param name="tenthsOfMicroseconds">Whether times are too exact for Lexbox to store, as they really are</param>
public class PlanClock(PlanTime time, int device, TimeSpan offset, bool tenthsOfMicroseconds) : DeviceClock
{
    public TimeSpan Offset { get; set; } = offset;

    public override DateTimeOffset GetUtcNow() => time.Now + Offset + TimeSpan.FromMicroseconds(device) + TimeSpan.FromTicks(tenthsOfMicroseconds ? 5 : 0);
}
