using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Variantes.CambiarEstadoVariante;

/// <summary>
/// Activa o desactiva una variante; sigue en la lista y conserva su nombre y SKU reservados. Desactivar la única
/// activa se permite (007/RF-08): el platillo deja de mostrarse a los clientes.
/// </summary>
public sealed class CambiarEstadoVarianteHandler(IPlatilloRepository platillos, IVarianteRepository variantes)
    : IRequestHandler<CambiarEstadoVarianteCommand, VarianteDto>
{
    public async Task<VarianteDto> Handle(CambiarEstadoVarianteCommand request, CancellationToken cancellationToken)
    {
        var variante = await variantes.ObtenerPorIdAsync(request.Id, cancellationToken)
            ?? throw new NoEncontradoException(MensajesVariante.NoEncontrada);
        // Mientras no se eliminen en cascada, la variante de un platillo eliminado se trata como inexistente (RF-11).
        _ = await platillos.ObtenerPorIdAsync(variante.PlatilloId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesVariante.NoEncontrada);

        // El validador (pipeline) garantiza que Activa tiene valor.
        if (request.Activa is true)
        {
            variante.Activar();
        }
        else
        {
            variante.Desactivar();
        }

        await variantes.GuardarCambiosAsync(cancellationToken);
        return VarianteDto.Desde(variante);
    }
}
