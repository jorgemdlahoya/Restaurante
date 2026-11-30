using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Disponibilidad.CambiarDisponibilidadPlatillo;

/// <summary>
/// Marca o desmarca un platillo como agotado en la sucursal del contexto (010/RF-02). Es idempotente: pedir el
/// estado en el que ya está no cambia nada ni guarda. Un platillo inactivo también se puede marcar.
/// </summary>
public sealed class CambiarDisponibilidadPlatilloHandler(
    IPlatilloRepository platillos,
    IVarianteRepository variantes,
    IDisponibilidadRepository disponibilidad,
    IUsuarioActual usuario,
    IContextoRestaurante contextoRestaurante,
    IContextoSucursal contextoSucursal,
    IReloj reloj)
    : IRequestHandler<CambiarDisponibilidadPlatilloCommand, DisponibilidadPlatilloDto>
{
    public async Task<DisponibilidadPlatilloDto> Handle(
        CambiarDisponibilidadPlatilloCommand request, CancellationToken cancellationToken)
    {
        var platillo = await platillos.ObtenerPorIdAsync(request.PlatilloId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesPlatillo.NoEncontrado);

        var marca = await disponibilidad.ObtenerPlatilloAgotadoAsync(platillo.Id, cancellationToken);
        var cambio = false;

        // El validador (pipeline) garantiza que Agotado tiene valor.
        if (request.Agotado is true && marca is null)
        {
            disponibilidad.Agregar(PlatilloAgotado.Crear(
                contextoRestaurante.RestauranteId!.Value, contextoSucursal.SucursalId!.Value, platillo.Id,
                usuario.Id, reloj.Ahora));
            cambio = true;
        }
        else if (request.Agotado is false && marca is not null)
        {
            disponibilidad.Quitar(marca);
            cambio = true;
        }

        if (cambio)
        {
            await disponibilidad.GuardarCambiosAsync(cancellationToken);
        }

        var activas = (await variantes.ListarPorPlatilloAsync(platillo.Id, cancellationToken)).Where(v => v.Activa);
        var variantesAgotadas = await disponibilidad.ListarVariantesAgotadasAsync(cancellationToken);
        return DisponibilidadPlatilloDto.Desde(platillo, activas, request.Agotado is true, variantesAgotadas);
    }
}
