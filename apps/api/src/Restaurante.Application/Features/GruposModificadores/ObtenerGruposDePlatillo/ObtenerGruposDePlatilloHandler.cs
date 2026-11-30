using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;

namespace Restaurante.Application.Features.GruposModificadores.ObtenerGruposDePlatillo;

/// <summary>
/// Grupos de un platillo y de cada una de sus variantes (009/RF-16). Tres consultas fijas, sin una por grupo ni por
/// variante (RNF-02). Las variantes van en el orden de 007/RF-05; las que no tienen grupos, con la lista vacía.
/// </summary>
public sealed class ObtenerGruposDePlatilloHandler(
    IPlatilloRepository platillos, IVarianteRepository variantes, IGrupoModificadoresRepository grupos)
    : IRequestHandler<ObtenerGruposDePlatilloQuery, GruposDePlatilloDto>
{
    public async Task<GruposDePlatilloDto> Handle(
        ObtenerGruposDePlatilloQuery request, CancellationToken cancellationToken)
    {
        var platillo = await platillos.ObtenerPorIdAsync(request.PlatilloId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesPlatillo.NoEncontrado);

        var lista = await variantes.ListarPorPlatilloAsync(platillo.Id, cancellationToken);
        var propios = await grupos.ListarDePlatilloAsync(platillo.Id, cancellationToken);
        var deVariantes = await grupos.ListarDeVariantesAsync(lista.Select(v => v.Id).ToList(), cancellationToken);
        var porVariante = deVariantes.ToLookup(g => g.VarianteId);

        return new GruposDePlatilloDto(
            propios.Select(GrupoModificadoresDto.Desde).ToList(),
            lista.Select(v => new GruposDeVarianteDto(
                v.Id, v.Nombre, porVariante[v.Id].Select(g => GrupoModificadoresDto.Desde(g.Grupo)).ToList())).ToList());
    }
}
