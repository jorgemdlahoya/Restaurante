using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Variantes;

namespace Restaurante.Application.Features.GruposModificadores.ObtenerGruposDeVariante;

/// <summary>
/// Grupos que aplican a una variante (009/RF-17): los de todo su platillo y después los propios. Un grupo vinculado
/// sólo a otra variante no aparece.
/// </summary>
public sealed class ObtenerGruposDeVarianteHandler(
    IPlatilloRepository platillos, IVarianteRepository variantes, IGrupoModificadoresRepository grupos)
    : IRequestHandler<ObtenerGruposDeVarianteQuery, IReadOnlyList<GrupoModificadoresDto>>
{
    public async Task<IReadOnlyList<GrupoModificadoresDto>> Handle(
        ObtenerGruposDeVarianteQuery request, CancellationToken cancellationToken)
    {
        var variante = await VarianteDelContexto.ObtenerAsync(platillos, variantes, request.VarianteId, cancellationToken);
        var delPlatillo = await grupos.ListarDePlatilloAsync(variante.PlatilloId, cancellationToken);
        var propios = await grupos.ListarDeVariantesAsync([variante.Id], cancellationToken);

        return delPlatillo.Select(GrupoModificadoresDto.Desde)
            .Concat(propios.Select(g => GrupoModificadoresDto.Desde(g.Grupo)))
            .ToList();
    }
}
