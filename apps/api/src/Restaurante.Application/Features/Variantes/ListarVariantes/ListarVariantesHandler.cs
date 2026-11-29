using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;

namespace Restaurante.Application.Features.Variantes.ListarVariantes;

/// <summary>Lista, sin paginar, las variantes vigentes del platillo (activas e inactivas) por precio y nombre.</summary>
public sealed class ListarVariantesHandler(IPlatilloRepository platillos, IVarianteRepository variantes)
    : IRequestHandler<ListarVariantesQuery, IReadOnlyList<VarianteDto>>
{
    public async Task<IReadOnlyList<VarianteDto>> Handle(ListarVariantesQuery request, CancellationToken cancellationToken)
    {
        // Ajeno, eliminado e inexistente son lo mismo.
        var platillo = await platillos.ObtenerPorIdAsync(request.PlatilloId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesPlatillo.NoEncontrado);

        var lista = await variantes.ListarPorPlatilloAsync(platillo.Id, cancellationToken);
        return lista.Select(VarianteDto.Desde).ToList();
    }
}
