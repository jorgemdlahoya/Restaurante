using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.GruposModificadores.ListarGrupos;

/// <summary>Lista, sin paginar, los grupos vigentes del restaurante (activos e inactivos) por nombre, con su uso.</summary>
public sealed class ListarGruposHandler(IGrupoModificadoresRepository grupos)
    : IRequestHandler<ListarGruposQuery, IReadOnlyList<GrupoModificadoresDto>>
{
    public async Task<IReadOnlyList<GrupoModificadoresDto>> Handle(
        ListarGruposQuery request, CancellationToken cancellationToken)
    {
        var lista = await grupos.ListarConUsoAsync(cancellationToken);
        return lista.Select(GrupoModificadoresDto.Desde).ToList();
    }
}
