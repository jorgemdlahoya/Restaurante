using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Restaurante.Infrastructure.Tests.WhatsApp;

/// <summary>Una entrada de log: nivel, mensaje ya formateado y valores estructurados.</summary>
internal sealed record Entrada(LogLevel Nivel, string Mensaje, IReadOnlyList<KeyValuePair<string, object?>> Estado);

/// <summary>Logger de prueba que guarda lo que se registra.</summary>
internal sealed class RegistroLogs<T> : ILogger<T>
{
    public ConcurrentQueue<Entrada> Entradas { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        var pares = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
        Entradas.Enqueue(new Entrada(logLevel, formatter(state, exception), pares));
    }
}
