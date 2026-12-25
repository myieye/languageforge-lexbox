using System.Text.Json;
using FwLiteShared.Events;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace FwLiteWeb.Routes;

public static class EventRoutes
{
    // Node's fetch (the PT10 extension's) drops a response that sends nothing for 5 minutes.
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);

    public static void MapEventRoutes(this IEndpointRouteBuilder endpoints)
    {
        // Every project's events and sign-in changes as server-sent events, for clients outside the Blazor UI. Best
        // effort, like the UI's own feed (JsEventListener): events are dropped while a client is too far behind.
        endpoints.MapGet("/api/events",
            async (JsEventListener listener, IHostApplicationLifetime lifetime, IOptions<JsonOptions> jsonOptions,
                HttpContext context) =>
            {
                // An open stream would otherwise hold up a graceful shutdown until the host gives up waiting.
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
                    context.RequestAborted, lifetime.ApplicationStopping);
                var token = cancellation.Token;
                var response = context.Response;
                response.ContentType = "text/event-stream";
                response.Headers.CacheControl = "no-cache,no-store";
                context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
                try
                {
                    // Sends the headers now rather than with the first event, so a client knows it is subscribed.
                    await response.Body.FlushAsync(token);
                    var next = listener.NextEventsAsync(token).AsTask();
                    var heartbeat = Task.Delay(HeartbeatInterval, token);
                    while (true)
                    {
                        // A ping keeps the same pending read: starting a second one could lose the events the first
                        // takes. Lines starting with ':' are SSE comments, which clients ignore.
                        if (await Task.WhenAny(next, heartbeat) == heartbeat)
                        {
                            await response.WriteAsync(": ping\n\n", token);
                            heartbeat = Task.Delay(HeartbeatInterval, token);
                            continue;
                        }

                        var events = await next;
                        if (events.Length == 0) return;
                        foreach (var e in events)
                        {
                            var message = ToMessage(e, jsonOptions.Value.SerializerOptions);
                            if (message is not null) await response.WriteAsync(message, token);
                        }
                        next = listener.NextEventsAsync(token).AsTask();
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                }
            });
    }

    private static string? ToMessage(IFwEvent e, JsonSerializerOptions options)
    {
        return e switch
        {
            ProjectEvent project => Message(project.Event.Type, JsonSerializer.Serialize<IFwEvent>(project, options)),
            // Only which server and why: this API has no login, so whoever asks can read the stream.
            AuthenticationChangedEvent auth => Message(auth.Type,
                JsonSerializer.Serialize(new { Authority = auth.Server.Id, auth.Cause }, options)),
            _ => null
        };

        static string Message(FwEventType type, string json) => $"event: {type}\ndata: {json}\n\n";
    }
}
