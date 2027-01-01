using System.Runtime.CompilerServices;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FwLiteShared.Tests;

public class LoggingConfigTests
{
    /// <summary>At Information, linq2db logs each statement with its values: a word's texts on every save, and the whole dictionary on a download</summary>
    [Theory]
    [InlineData("LinqToDB.Data.DataConnection")]
    [InlineData("Microsoft.EntityFrameworkCore.Database.Command")]
    public void TheAppDoesNotLogTheTextsOfTheDictionary(string category)
    {
        using var factory = CreateFactory();

        var logger = factory.CreateLogger(category);

        logger.IsEnabled(LogLevel.Information).Should().BeFalse();
        logger.IsEnabled(LogLevel.Warning).Should().BeTrue();
        factory.CreateLogger("LcmCrdt.Test").IsEnabled(LogLevel.Information).Should().BeTrue();
    }

    /// <summary>At Debug, SignalR logs each call of the page with its arguments, so the same texts</summary>
    [Fact]
    public void TheAppDoesNotLogTheCallsOfThePage()
    {
        using var factory = CreateFactory();

        factory.CreateLogger("Microsoft.AspNetCore.SignalR.Internal.DefaultHubDispatcher").IsEnabled(LogLevel.Debug).Should().BeFalse();
    }

    private static ILoggerFactory CreateFactory([CallerFilePath] string thisFile = "")
    {
        var settings = Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "FwLiteWeb", "appsettings.json");
        var configuration = new ConfigurationBuilder().AddJsonFile(Path.GetFullPath(settings)).Build();
        return new ServiceCollection()
            .AddLogging(b => b.AddConfiguration(configuration.GetSection("Logging")).AddProvider(new AnyProvider()))
            .BuildServiceProvider().GetRequiredService<ILoggerFactory>();
    }

    private sealed class AnyProvider : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) { }
        public void Dispose() { }
    }
}
