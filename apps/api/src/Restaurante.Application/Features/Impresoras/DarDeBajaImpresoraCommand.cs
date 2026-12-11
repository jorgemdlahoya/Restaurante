using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Impresoras;

public sealed record DarDeBajaImpresoraCommand(Guid Id) : IRequest;

/// <summary>Baja lógica: libera el nombre y el teléfono deja de imprimir (021/RF-06).</summary>
public sealed class DarDeBajaImpresoraHandler(IDispositivoImpresionRepository impresoras, IReloj reloj)
    : IRequestHandler<DarDeBajaImpresoraCommand>
{
    public async Task Handle(DarDeBajaImpresoraCommand request, CancellationToken ct)
    {
        var dispositivo = await impresoras.ObtenerPorIdAsync(request.Id, ct)
            ?? throw new NoEncontradoException(MensajesImpresoras.NoEncontrada);

        dispositivo.DarDeBaja(reloj.Ahora);
        await impresoras.GuardarCambiosAsync(ct);
    }
}
