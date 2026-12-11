using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Impresoras;

public sealed record RegenerarCodigoImpresoraCommand(Guid Id) : IRequest<ImpresoraConCodigoDto>;

/// <summary>Cambia la huella y devuelve el código nuevo; el anterior deja de valer (021/RF-05).</summary>
public sealed class RegenerarCodigoImpresoraHandler(
    IDispositivoImpresionRepository impresoras, IGeneradorCodigoVinculacion generador)
    : IRequestHandler<RegenerarCodigoImpresoraCommand, ImpresoraConCodigoDto>
{
    public async Task<ImpresoraConCodigoDto> Handle(RegenerarCodigoImpresoraCommand request, CancellationToken ct)
    {
        var dispositivo = await impresoras.ObtenerPorIdAsync(request.Id, ct)
            ?? throw new NoEncontradoException(MensajesImpresoras.NoEncontrada);

        var (codigo, huella) = generador.Generar();
        dispositivo.CambiarCodigo(huella);
        await impresoras.GuardarCambiosAsync(ct);

        return ImpresoraConCodigoDto.Desde(dispositivo, codigo);
    }
}
