using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace SyncChecks.Checks;

/// <summary>Turns logged errors into findings, because the code under test often logs a problem and carries on.</summary>
public sealed class ErrorRecorder : ILoggerProvider
{
    /// <summary>Set it to a file that gets the messages too. They can quote the project.</summary>
    public const string MessagesVariable = "SYNC_CHECKS_ERROR_MESSAGES";

    /// <summary>LinqToDB read a row without a headword first, and has to read the next one in another way. Nothing failed: what it reads is right.</summary>
    public const string SlowMode = "LinqToDB.Data.DataConnection (mapper switched to slow mode)";
    private readonly ConcurrentQueue<string> _errors = [];

    public IReadOnlyList<Finding> TakeErrors()
    {
        var errors = new List<string>();
        while (_errors.TryDequeue(out var error)) errors.Add(error);
        return [.. errors.CountBy(e => e).Select(e => new Finding(FindingKind.ErrorLogged, e.Key, e.Value))];
    }

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _errors);

    public void Dispose()
    {
    }

    private sealed class Logger(string category, ConcurrentQueue<string> errors) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        // The message can quote project content, so only say who logged it
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            if (Environment.GetEnvironmentVariable(MessagesVariable) is { Length: > 0 } file) File.AppendAllText(file, $"{category}: {formatter(state, exception)}\n{exception}\n{Environment.StackTrace}\n\n");
            var isSlowMode = category == "LinqToDB.Data.DataConnection" && formatter(state, exception).Contains("Mapper has switched to slow mode");
            errors.Enqueue(isSlowMode ? SlowMode : exception is null ? category : $"{category}: {exception.GetType().Name}");
        }
    }
}
