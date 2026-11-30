using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.GruposModificadores;

namespace Restaurante.Application.Features.OpcionesModificador.ListarOpciones;

/// <summary>Lista, sin paginar, las opciones vigentes del grupo (activas e inactivas) por orden, nombre e id.</summary>
public sealed class ListarOpcionesHandler(IGrupoModificadoresRepository grupos, IOpcionModificadorRepository opciones)
    : IRequestHandler<ListarOpcionesQuery, IReadOnlyList<OpcionDto>>
{
    public async Task<IReadOnlyList<OpcionDto>> Handle(ListarOpcionesQuery request, CancellationToken cancellationToken)
    {
        var grupo = await GrupoDelContexto.ObtenerAsync(grupos, request.GrupoId, cancellationToken);
        var lista = await opciones.ListarPorGrupoAsync(grupo.Id, cancellationToken);
        return lista.Select(OpcionDto.Desde).ToList();
    }
}
