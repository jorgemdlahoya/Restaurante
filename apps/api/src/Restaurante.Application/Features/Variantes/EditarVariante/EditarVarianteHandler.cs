using MediatR;
using Restaurante.Application.Abstracciones;

namespace Restaurante.Application.Features.Variantes.EditarVariante;

public sealed class EditarVarianteHandler(
    IPlatilloRepository platillos,
    IVarianteRepository variantes,
    ComprobadorUnicidadVariante unicidad) : IRequestHandler<EditarVarianteCommand, VarianteDto>
{
    public async Task<VarianteDto> Handle(EditarVarianteCommand request, CancellationToken cancellationToken)
    {
        var variante = await VarianteDelContexto.ObtenerAsync(platillos, variantes, request.Id, cancellationToken);

        var datos = request.Datos.ADominio();
        await unicidad.ComprobarAsync(variante.PlatilloId, datos.Nombre, datos.Sku, variante.Id, cancellationToken);

        variante.Editar(datos);
        await variantes.GuardarCambiosAsync(cancellationToken);
        return VarianteDto.Desde(variante);
    }
}
