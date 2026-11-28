using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;

namespace Restaurante.Application.Features.Variantes.EditarVariante;

public sealed class EditarVarianteHandler(
    IPlatilloRepository platillos,
    IVarianteRepository variantes,
    ComprobadorUnicidadVariante unicidad) : IRequestHandler<EditarVarianteCommand, VarianteDto>
{
    public async Task<VarianteDto> Handle(EditarVarianteCommand request, CancellationToken cancellationToken)
    {
        var variante = await variantes.ObtenerPorIdAsync(request.Id, cancellationToken)
            ?? throw new NoEncontradoException(MensajesVariante.NoEncontrada);
        // Mientras no se eliminen en cascada, la variante de un platillo eliminado se trata como inexistente (RF-11).
        _ = await platillos.ObtenerPorIdAsync(variante.PlatilloId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesVariante.NoEncontrada);

        var datos = request.Datos.ADominio();
        await unicidad.ComprobarAsync(variante.PlatilloId, datos.Nombre, datos.Sku, variante.Id, cancellationToken);

        variante.Editar(datos);
        await variantes.GuardarCambiosAsync(cancellationToken);
        return VarianteDto.Desde(variante);
    }
}
