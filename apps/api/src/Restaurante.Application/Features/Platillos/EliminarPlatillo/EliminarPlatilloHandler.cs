using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Platillos.EliminarPlatillo;

/// <summary>
/// Elimina un platillo (borrado lógico): sale de la lista y libera su nombre y nombre corto (006/RF-09). También
/// elimina sus variantes con la misma fecha, liberando nombres y SKU (007/RF-13), y quita los vínculos con grupos de
/// modificadores del platillo y de sus variantes (009/RF-15).
/// </summary>
public sealed class EliminarPlatilloHandler(
    IPlatilloRepository platillos, IVarianteRepository variantes, IGrupoModificadoresRepository grupos, IReloj reloj)
    : IRequestHandler<EliminarPlatilloCommand>
{
    public async Task Handle(EliminarPlatilloCommand request, CancellationToken cancellationToken)
    {
        var platillo = await platillos.ObtenerPorIdAsync(request.Id, cancellationToken)
            ?? throw new NoEncontradoException(MensajesPlatillo.NoEncontrado);

        var ahora = reloj.Ahora;
        platillo.Eliminar(ahora);
        var propias = await variantes.ListarParaModificarAsync(platillo.Id, cancellationToken);
        foreach (var variante in propias)
        {
            variante.Eliminar(ahora);
        }

        // Los vínculos se leen con seguimiento: sin él, EF no los borraría (los "ParaModificar" existen por eso).
        foreach (var vinculo in await grupos.ListarVinculosDePlatilloParaModificarAsync(platillo.Id, cancellationToken))
        {
            grupos.QuitarVinculo(vinculo);
        }

        var ids = propias.Select(v => v.Id).ToList();
        foreach (var vinculo in await grupos.ListarVinculosDeVariantesParaModificarAsync(ids, cancellationToken))
        {
            grupos.QuitarVinculo(vinculo);
        }

        // Un único guardado: platillos, variantes y grupos comparten el DbContext, así que la cascada es atómica.
        await platillos.GuardarCambiosAsync(cancellationToken);
    }
}
