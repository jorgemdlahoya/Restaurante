using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Platillos.EliminarPlatillo;

/// <summary>
/// Elimina un platillo (borrado lógico): sale de la lista y libera su nombre y nombre corto (006/RF-09). También
/// elimina sus variantes con la misma fecha, liberando nombres y SKU (007/RF-13).
/// </summary>
public sealed class EliminarPlatilloHandler(IPlatilloRepository platillos, IVarianteRepository variantes, IReloj reloj)
    : IRequestHandler<EliminarPlatilloCommand>
{
    public async Task Handle(EliminarPlatilloCommand request, CancellationToken cancellationToken)
    {
        var platillo = await platillos.ObtenerPorIdAsync(request.Id, cancellationToken)
            ?? throw new NoEncontradoException(MensajesPlatillo.NoEncontrado);

        var ahora = reloj.Ahora;
        platillo.Eliminar(ahora);
        foreach (var variante in await variantes.ListarParaModificarAsync(platillo.Id, cancellationToken))
        {
            variante.Eliminar(ahora);
        }

        // Un único guardado: platillos y variantes comparten el DbContext, así que la cascada es atómica.
        await platillos.GuardarCambiosAsync(cancellationToken);
    }
}
