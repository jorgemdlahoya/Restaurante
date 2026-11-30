using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Variantes.EliminarVariante;

/// <summary>
/// Elimina una variante (borrado lógico): sale de la lista y libera su nombre y SKU (007/RF-09). La única variante
/// de un platillo no se puede eliminar (007/RF-10). Quita sus vínculos con grupos de modificadores (009/RF-15).
/// </summary>
public sealed class EliminarVarianteHandler(
    IPlatilloRepository platillos, IVarianteRepository variantes, IGrupoModificadoresRepository grupos, IReloj reloj)
    : IRequestHandler<EliminarVarianteCommand>
{
    public async Task Handle(EliminarVarianteCommand request, CancellationToken cancellationToken)
    {
        var variante = await VarianteDelContexto.ObtenerAsync(platillos, variantes, request.Id, cancellationToken);

        if (await variantes.ContarPorPlatilloAsync(variante.PlatilloId, cancellationToken) <= 1)
        {
            throw new UnicaVarianteException();
        }

        variante.Eliminar(reloj.Ahora);
        foreach (var vinculo in await grupos.ListarVinculosDeVariantesParaModificarAsync([variante.Id], cancellationToken))
        {
            grupos.QuitarVinculo(vinculo);
        }

        // Comparten el DbContext: este guardado persiste también los vínculos quitados.
        await variantes.GuardarCambiosAsync(cancellationToken);
    }
}
