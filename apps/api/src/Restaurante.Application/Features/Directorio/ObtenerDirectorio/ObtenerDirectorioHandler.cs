using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Sucursales.EstadoAtencion;

namespace Restaurante.Application.Features.Directorio.ObtenerDirectorio;

public sealed class ObtenerDirectorioHandler(
    ISucursalRepository sucursales, IContextoRestaurante contexto, IEstadoAtencionPorSucursal estados)
    : IRequestHandler<ObtenerDirectorioQuery, IReadOnlyList<DirectorioSucursalDto>>
{
    public async Task<IReadOnlyList<DirectorioSucursalDto>> Handle(ObtenerDirectorioQuery request, CancellationToken cancellationToken)
    {
        var restauranteId = contexto.RestauranteId
            ?? throw new InvalidOperationException("El directorio requiere un restaurante en el contexto.");

        var activas = (await sucursales.ListarAsync(cancellationToken))
            .Where(s => s.Activa)
            .OrderBy(s => s.Nombre, StringComparer.Ordinal)
            .ToList();

        var directorio = new List<DirectorioSucursalDto>(activas.Count);
        foreach (var s in activas)
        {
            EstadoAtencionDetalle detalle;
            try
            {
                detalle = await estados.CalcularAsync(restauranteId, s.Id, cancellationToken);
            }
            catch (SucursalNoDisponibleException)
            {
                // Se desactivó entre el listado y el cálculo: se omite y el resto del directorio sigue.
                continue;
            }

            directorio.Add(new DirectorioSucursalDto(
                s.Nombre, s.Slug, s.Direccion, s.WhatsApp, detalle.Abierta, TextoEstadoDirectorio.De(detalle),
                detalle.AceptaPedidos));
        }

        return directorio;
    }
}
