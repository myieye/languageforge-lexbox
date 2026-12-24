using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace FwLiteShared.Events;

public class JsEventListener : IDisposable
{
    private readonly ILogger<JsEventListener> _logger;

    private readonly GlobalEventBus _globalEventBus;

    // Holds events while JS is busy or not yet listening. A circuit whose tab is gone is kept for a few minutes
    // and fills this up, so being full is expected there; we log once per full spell rather than per event.
    internal const int MaxJsEventQueueSize = 100;
    private readonly Channel<IFwEvent> _jsEventChannel = Channel.CreateBounded<IFwEvent>(
        new BoundedChannelOptions(MaxJsEventQueueSize) { SingleReader = true });
    private readonly IDisposable _globalBusSubscription;
    private int _droppedEventCount;

    private readonly Lock _readLock = new();
    private CancellationTokenSource? _waitingRead;
    private (int Number, IFwEvent[] Events)? _lastRead;

    private static readonly Type[] ValidEventTypes = typeof(IFwEvent).GetCustomAttributes<JsonDerivedTypeAttribute>()
        .Select(a => a.DerivedType).ToArray();

    public JsEventListener(ILogger<JsEventListener> logger, GlobalEventBus globalEventBus)
    {
        _logger = logger;
        _globalEventBus = globalEventBus;
        _globalBusSubscription = globalEventBus.OnGlobalEvent.Subscribe(e =>
        {
            if (_jsEventChannel.Writer.TryWrite(e))
            {
                return;
            }
            if (Interlocked.Increment(ref _droppedEventCount) == 1)
                _logger.LogError("JS event queue is full ({Size}), dropping events until JS catches up", MaxJsEventQueueSize);
        });
    }

    /// <summary>
    /// Waits for at least one event, then returns every event that is queued, oldest first.
    /// Returns an empty array when the listener is closed and there are no more events to read.
    /// </summary>
    /// <param name="readNumber">
    /// Goes up with each read. The web version loses an answer when its connection drops, so JS then repeats
    /// the number and gets the same events again. The read still waiting under that number returns an empty array.
    /// </param>
    [JSInvokable]
    public async ValueTask<IFwEvent[]> NextEventsAsync(int readNumber)
    {
        CancellationTokenSource read;
        lock (_readLock)
        {
            if (_lastRead?.Number == readNumber) return _lastRead.Value.Events;
            _waitingRead?.Cancel();
            _waitingRead = read = new CancellationTokenSource();
        }
        return await ReadEventsAsync(readNumber, read.Token);
    }

    /// <inheritdoc cref="NextEventsAsync(int)"/>
    /// <remarks>Also returns an empty array once <paramref name="cancellationToken"/> is cancelled.</remarks>
    public ValueTask<IFwEvent[]> NextEventsAsync(CancellationToken cancellationToken) => ReadEventsAsync(null, cancellationToken);

    private async ValueTask<IFwEvent[]> ReadEventsAsync(int? readNumber, CancellationToken cancellationToken)
    {
        try
        {
            if (!await _jsEventChannel.Reader.WaitToReadAsync(cancellationToken)) return [];
            lock (_readLock)
            {
                // Replaced just as an event arrived: leave it to the read that JS is waiting for.
                if (cancellationToken.IsCancellationRequested) return [];
                var events = TakeQueuedEvents();
                if (readNumber is not null) _lastRead = (readNumber.Value, events);
                return events;
            }
        }
        catch (ChannelClosedException)
        {
            return [];
        }
        catch (OperationCanceledException)
        {
            return [];
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error reading js event");
            throw;
        }
    }

    private IFwEvent[] TakeQueuedEvents()
    {
        var events = new List<IFwEvent>();
        while (_jsEventChannel.Reader.TryRead(out var e))
        {
            if (_logger.IsEnabled(LogLevel.Trace))
                _logger.LogTrace("Received js event {Event}, json: {Json}", e.Type, JsonSerializer.Serialize(e));
            if (!ValidEventTypes.Contains(e.GetType()))
            {
                _logger.LogError("Received invalid event type {Type}", e.GetType());
            }
            events.Add(e);
        }

        var dropped = Interlocked.Exchange(ref _droppedEventCount, 0);
        if (dropped > 0)
            _logger.LogWarning("JS event queue drained after dropping {Count} events", dropped);
        return [.. events];
    }

    [JSInvokable]
    public ValueTask<IFwEvent?> LastEvent(FwEventType type)
    {
        return ValueTask.FromResult(_globalEventBus.GetLastEvent(type));
    }

    public void Dispose()
    {
        _globalBusSubscription.Dispose();
        _jsEventChannel.Writer.Complete();
    }
}
