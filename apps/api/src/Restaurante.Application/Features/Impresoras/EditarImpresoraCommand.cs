using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Impresoras;

public sealed record EditarImpresoraCommand(Guid Id, string Nombre, int? Ancho, IReadOnlyList<string> Estaciones)
    : IRequest<ImpresoraDto>, IDatosImpresora;

public sealed class EditarImpresoraValidator : ValidadorDatosImpresora<EditarImpresoraCommand>;

/// <summary>Cambia nombre, ancho y estaciones; la huella del código no cambia (021/RF-04).</summary>
public sealed class EditarImpresoraHandler(IDispositivoImpresionRepository impresoras)
    : IRequestHandler<EditarImpresoraCommand, ImpresoraDto>
{
    public async Task<ImpresoraDto> Handle(EditarImpresoraCommand request, CancellationToken ct)
    {
        var dispositivo = await impresoras.ObtenerPorIdAsync(request.Id, ct)
            ?? throw new NoEncontradoException(MensajesImpresoras.NoEncontrada);

        var nombre = request.Nombre.Trim();
        if (await impresoras.ExisteNombreAsync(nombre, dispositivo.Id, ct))
        {
            throw new ConflictoException(MensajesImpresoras.NombreRepetido);
        }

        dispositivo.Editar(nombre, ConversorEstaciones.Ancho(request.Ancho), ConversorEstaciones.Unir(request.Estaciones));
        await impresoras.GuardarCambiosAsync(ct);

        return ImpresoraDto.Desde(dispositivo);
    }
}
