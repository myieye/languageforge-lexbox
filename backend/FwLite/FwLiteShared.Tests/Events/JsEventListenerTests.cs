using FwLiteShared.Events;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FwLiteShared.Tests.Events;

public class JsEventListenerTests
{
    private readonly GlobalEventBus _bus = new(NullLogger<GlobalEventBus>.Instance);
    private readonly CapturingLogger _logger = new();

    [Fact]
    public async Task NextEventsAsync_ReturnsAllQueuedEventsInPublishOrder()
    {
        using var listener = new JsEventListener(_logger, _bus);
        _bus.PublishEvent(new UserNotificationEvent("first"));
        _bus.PublishEvent(new UserNotificationEvent("second"));
        _bus.PublishEvent(new UserNotificationEvent("third"));

        var events = await listener.NextEventsAsync(1);

        Messages(events).Should().Equal("first", "second", "third");
    }

    [Fact]
    public async Task NextEventsAsync_WaitsForTheNextEventWhenNoneAreQueued()
    {
        using var listener = new JsEventListener(_logger, _bus);

        var pending = listener.NextEventsAsync(1).AsTask();
        pending.IsCompleted.Should().BeFalse();

        _bus.PublishEvent(new UserNotificationEvent("late"));

        Messages(await pending).Should().Equal("late");
    }

    [Fact]
    public async Task FullQueue_KeepsTheFirst100Events_AndLogsOneErrorAndOneWarning()
    {
        using var listener = new JsEventListener(_logger, _bus);
        for (var i = 1; i <= 105; i++)
            _bus.PublishEvent(new UserNotificationEvent($"event {i}"));

        var events = await listener.NextEventsAsync(1);

        var expected = Enumerable.Range(1, 100).Select(i => $"event {i}");
        Messages(events).Should().Equal(expected);
        _logger.Entries.Should().Equal(
            (LogLevel.Error, "JS event queue is full (100), dropping events until JS catches up"),
            (LogLevel.Warning, "JS event queue drained after dropping 5 events"));
    }

    [Fact]
    public async Task FullQueue_LogsAgain_AfterItDrainsAndFillsUpAgain()
    {
        using var listener = new JsEventListener(_logger, _bus);
        for (var i = 0; i < 101; i++) _bus.PublishEvent(new UserNotificationEvent("first spell"));
        await listener.NextEventsAsync(1);
        for (var i = 0; i < 101; i++) _bus.PublishEvent(new UserNotificationEvent("second spell"));
        await listener.NextEventsAsync(2);

        _logger.Entries.Should().Equal(
            (LogLevel.Error, "JS event queue is full (100), dropping events until JS catches up"),
            (LogLevel.Warning, "JS event queue drained after dropping 1 events"),
            (LogLevel.Error, "JS event queue is full (100), dropping events until JS catches up"),
            (LogLevel.Warning, "JS event queue drained after dropping 1 events"));
    }

    [Fact]
    public async Task NextEventsAsync_ReturnsEmpty_OnceDisposed()
    {
        var listener = new JsEventListener(_logger, _bus);
        var pending = listener.NextEventsAsync(1).AsTask();

        listener.Dispose();

        (await pending).Should().BeEmpty();
    }

    [Fact]
    public async Task NextEventsAsync_ReturnsEmpty_OnceCancelled()
    {
        using var listener = new JsEventListener(_logger, _bus);
        using var cancellation = new CancellationTokenSource();
        var pending = listener.NextEventsAsync(cancellation.Token).AsTask();

        await cancellation.CancelAsync();

        (await pending).Should().BeEmpty();
    }

    [Fact]
    public async Task NextEventsAsync_ReturnsTheSameEvents_WhenAskedAgain()
    {
        using var listener = new JsEventListener(_logger, _bus);
        _bus.PublishEvent(new UserNotificationEvent("answer lost with the connection"));
        await listener.NextEventsAsync(1);
        _bus.PublishEvent(new UserNotificationEvent("later"));

        Messages(await listener.NextEventsAsync(1)).Should().Equal("answer lost with the connection");
        Messages(await listener.NextEventsAsync(1)).Should().Equal("answer lost with the connection");
        Messages(await listener.NextEventsAsync(2)).Should().Equal("later");
    }

    [Fact]
    public async Task NextEventsAsync_EndsTheReadThatIsStillWaiting_SoItTakesNoEvents()
    {
        using var listener = new JsEventListener(_logger, _bus);
        var beforeReconnect = listener.NextEventsAsync(1).AsTask();
        var afterReconnect = listener.NextEventsAsync(1).AsTask();

        _bus.PublishEvent(new UserNotificationEvent("after reconnecting"));

        Messages(await afterReconnect.WaitAsync(TimeSpan.FromSeconds(5))).Should().Equal("after reconnecting");
        (await beforeReconnect.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeEmpty();
    }

    [Fact]
    public async Task NextEventsAsync_KeepsTheEvents_WhenAReplacedReadWakesUpForThemLate()
    {
        using var listener = new JsEventListener(_logger, _bus);
        var context = new ManualSynchronizationContext();
        var beforeReconnect = StartRead(listener, context);
        _bus.PublishEvent(new UserNotificationEvent("event"));

        Messages(await listener.NextEventsAsync(1)).Should().Equal("event");
        context.RunUntilCompleted(beforeReconnect);

        (await beforeReconnect).Should().BeEmpty();
        Messages(await listener.NextEventsAsync(1)).Should().Equal("event");
    }

    private static Task<IFwEvent[]> StartRead(JsEventListener listener, SynchronizationContext context)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            return listener.NextEventsAsync(1).AsTask();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private class ManualSynchronizationContext : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _posted = [];

        public override void Post(SendOrPostCallback d, object? state) => _posted.Add((d, state));

        public void RunUntilCompleted(Task task)
        {
            while (!task.IsCompleted)
            {
                _posted.TryTake(out var work, TimeSpan.FromSeconds(5)).Should().BeTrue("the read should have woken up");
                work.Callback(work.State);
            }
        }
    }

    private static string[] Messages(IFwEvent[] events) =>
        events.Cast<UserNotificationEvent>().Select(e => e.Message).ToArray();

    private class CapturingLogger : ILogger<JsEventListener>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (Entries) Entries.Add((logLevel, formatter(state, exception)));
        }

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    }
}
