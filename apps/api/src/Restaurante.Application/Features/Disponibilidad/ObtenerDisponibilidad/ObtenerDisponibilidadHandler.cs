using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.Disponibilidad.ObtenerDisponibilidad;

public sealed class ObtenerDisponibilidadHandler(IDisponibilidadRepository disponibilidad)
    : IRequestHandler<ObtenerDisponibilidadQuery, DisponibilidadDto>
{
    public async Task<DisponibilidadDto> Handle(ObtenerDisponibilidadQuery request, CancellationToken cancellationToken)
    {
        var menu = await disponibilidad.CargarMenuALaVentaAsync(cancellationToken);
        var platillosAgotados = await disponibilidad.ListarPlatillosAgotadosAsync(cancellationToken);
        var variantesAgotadas = await disponibilidad.ListarVariantesAgotadasAsync(cancellationToken);

        var variantesPorPlatillo = menu.Variantes.ToLookup(v => v.PlatilloId);
        var platillosPorCategoria = menu.Platillos.ToLookup(p => p.CategoriaId);

        var categorias = new List<DisponibilidadCategoriaDto>();
        foreach (var categoria in menu.Categorias
                     .OrderBy(c => c.Orden).ThenBy(c => c.NombreNormalizado, StringComparer.Ordinal).ThenBy(c => c.Id))
        {
            var platillos = platillosPorCategoria[categoria.Id]
                .OrderBy(p => p.Orden).ThenBy(p => p.NombreNormalizado, StringComparer.Ordinal).ThenBy(p => p.Id)
                .Where(p => variantesPorPlatillo[p.Id].Any())
                .Select(p => DisponibilidadPlatilloDto.Desde(
                    p, variantesPorPlatillo[p.Id], platillosAgotados.Contains(p.Id), variantesAgotadas))
                .ToList();
            if (platillos.Count > 0)
            {
                categorias.Add(new DisponibilidadCategoriaDto(categoria.Id, categoria.Nombre, platillos));
            }
        }

        return new DisponibilidadDto(categorias);
    }
}
