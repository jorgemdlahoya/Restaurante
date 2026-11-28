using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Variantes.CrearVariante;

public sealed class CrearVarianteHandler(
    IPlatilloRepository platillos,
    IVarianteRepository variantes,
    ComprobadorUnicidadVariante unicidad,
    IReloj reloj,
    IContextoRestaurante contexto) : IRequestHandler<CrearVarianteCommand, VarianteDto>
{
    public async Task<VarianteDto> Handle(CrearVarianteCommand request, CancellationToken cancellationToken)
    {
        var restauranteId = contexto.RestauranteId
            ?? throw new InvalidOperationException("No se puede crear una variante fuera del ámbito de un restaurante.");

        // El repositorio filtra por restaurante y excluye eliminados: ajeno, eliminado e inexistente son lo mismo.
        var platillo = await platillos.ObtenerPorIdAsync(request.PlatilloId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesPlatillo.NoEncontrado);

        var datos = request.Datos.ADominio();
        await unicidad.ComprobarAsync(platillo.Id, datos.Nombre, datos.Sku, null, cancellationToken);

        var variante = Variante.Crear(restauranteId, platillo.Id, datos, reloj.Ahora);
        variantes.Agregar(variante);
        await variantes.GuardarCambiosAsync(cancellationToken);

        return VarianteDto.Desde(variante);
    }
}
