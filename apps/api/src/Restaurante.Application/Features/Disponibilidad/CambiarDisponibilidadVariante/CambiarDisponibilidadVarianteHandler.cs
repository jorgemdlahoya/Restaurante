using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Variantes;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadVariante;

/// <summary>
/// Marca o desmarca una variante como agotada en la sucursal del contexto (010/RF-03). Es idempotente: pedir el
/// estado en el que ya está no cambia nada ni guarda.
/// </summary>
public sealed class CambiarDisponibilidadVarianteHandler(
    IPlatilloRepository platillos,
    IVarianteRepository variantes,
    IDisponibilidadRepository disponibilidad,
    IUsuarioActual usuario,
    IContextoRestaurante contextoRestaurante,
    IContextoSucursal contextoSucursal,
    IReloj reloj)
    : IRequestHandler<CambiarDisponibilidadVarianteCommand, DisponibilidadVarianteEstadoDto>
{
    public async Task<DisponibilidadVarianteEstadoDto> Handle(
        CambiarDisponibilidadVarianteCommand request, CancellationToken cancellationToken)
    {
        var variante = await VarianteDelContexto.ObtenerAsync(platillos, variantes, request.VarianteId, cancellationToken);

        var marca = await disponibilidad.ObtenerVarianteAgotadaAsync(variante.Id, cancellationToken);
        var cambio = false;

        // El validador (pipeline) garantiza que Agotada tiene valor.
        if (request.Agotada is true && marca is null)
        {
            disponibilidad.Agregar(VarianteAgotada.Crear(
                contextoRestaurante.RestauranteId!.Value, contextoSucursal.SucursalId!.Value, variante.Id,
                usuario.Id, reloj.Ahora));
            cambio = true;
        }
        else if (request.Agotada is false && marca is not null)
        {
            disponibilidad.Quitar(marca);
            cambio = true;
        }

        if (cambio)
        {
            await disponibilidad.GuardarCambiosAsync(cancellationToken);
        }

        return new DisponibilidadVarianteEstadoDto(variante.Id, request.Agotada is true);
    }
}
