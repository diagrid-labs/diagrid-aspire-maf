using Dapr.Workflow;
using EnterpriseDiagnostics.ApiService.Activities;
using EnterpriseDiagnostics.ApiService.Models;
using EnterpriseDiagnostics.ApiService.Tools;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace EnterpriseDiagnostics.Tests;

public class NotifyBridgeActivityTests
{
    [Fact]
    public async Task AcknowledgesTheAlertAndLogsTheSummary()
    {
        var logger = new RecordingLogger<NotifyBridgeActivity>();

        var result = await new NotifyBridgeActivity(logger)
            .RunAsync(Substitute.For<WorkflowActivityContext>(), new NotifyBridgeInput("47988.1", "Red alert."));

        Assert.True(result);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("Bridge notified for stardate 47988.1: Red alert.", entry.Message);
    }
}

internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}

public class MetricToolsTests
{
    [Fact]
    public void ReturnsAPercentageBetween0And100()
    {
        var values = Enumerable.Range(0, 500).Select(_ => MetricTools.GetRandomPercentage()).ToList();

        Assert.All(values, v => Assert.InRange(v, 0, 100));
        Assert.True(values.Distinct().Count() > 1);
    }
}
