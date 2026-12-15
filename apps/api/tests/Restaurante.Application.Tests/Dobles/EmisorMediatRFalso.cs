using MediatR;

namespace Restaurante.Application.Tests.Dobles;

/// <summary>
/// Doble de <see cref="ISender"/> que responde lo configurado (o lo que calcule <see cref="Responder"/>, si se fija) y
/// anota las peticiones recibidas.
/// </summary>
public sealed class EmisorMediatRFalso(object respuesta) : ISender
{
    public List<object> Peticiones { get; } = new();

    /// <summary>Regla opcional que calcula la respuesta a partir de la petición; sin ella se responde lo configurado.</summary>
    public Func<object, object>? Responder { get; set; }

    private object Respuesta(object request) => Responder?.Invoke(request) ?? respuesta;

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        Peticiones.Add(request);
        return Task.FromResult((TResponse)Respuesta(request));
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
        return Task.FromResult<object?>(Respuesta(request));
    }

    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
        IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
