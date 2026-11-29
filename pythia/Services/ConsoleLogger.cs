using Microsoft.Extensions.Logging;
using Spectre.Console;
using System;

namespace Pythia.Cli.Services;

/// <summary>
/// A logger writing messages to the console, and forwarding them to the
/// CLI log.
/// </summary>
internal sealed class ConsoleLogger(ILogger inner) : ILogger
{
    private readonly ILogger _inner = inner
        ?? throw new ArgumentNullException(nameof(inner));

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        => _inner.BeginScope(state);

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
        Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _inner.Log(logLevel, eventId, state, exception, formatter);
        if (!IsEnabled(logLevel)) return;

        string message = Markup.Escape(formatter(state, exception));
        AnsiConsole.MarkupLine(logLevel switch
        {
            LogLevel.Warning => $"[yellow]{message}[/]",
            >= LogLevel.Error => $"[red]{message}[/]",
            _ => message
        });
    }
}
