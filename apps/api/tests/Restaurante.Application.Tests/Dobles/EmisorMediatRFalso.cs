using MediatR;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>Doble de <see cref="ISender"/> que responde siempre lo configurado y anota las peticiones recibidas.</summary>
public sealed class EmisorMediatRFalso(object respuesta) : ISender
{
    public List<object> Peticiones { get; } = new();

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        Peticiones.Add(request);
        return Task.FromResult((TResponse)respuesta);
    }

    public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
        where TRequest : IRequest
    {
        Peticiones.Add(request);
        return Task.CompletedTask;
    }

    public Task<object?> Send(object request, CancellationToken cancellationToken = default)
    {
        Peticiones.Add(request);
        return Task.FromResult<object?>(respuesta);
    }

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
        IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
