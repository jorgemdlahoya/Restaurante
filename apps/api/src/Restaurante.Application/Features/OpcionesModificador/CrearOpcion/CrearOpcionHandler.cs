using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.OpcionesModificador.CrearOpcion;

public sealed class CrearOpcionHandler(
    IGrupoModificadoresRepository grupos,
    IOpcionModificadorRepository opciones,
    ComprobadorUnicidadOpcion unicidad,
    IReloj reloj,
    IContextoRestaurante contexto) : IRequestHandler<CrearOpcionCommand, OpcionDto>
{
    public async Task<OpcionDto> Handle(CrearOpcionCommand request, CancellationToken cancellationToken)
    {
        var restauranteId = contexto.RestauranteId
            ?? throw new InvalidOperationException("No se puede crear una opción fuera del ámbito de un restaurante.");

        var grupo = await GrupoDelContexto.ObtenerAsync(grupos, request.GrupoId, cancellationToken);
        var datos = request.Datos.ADominio();
        await unicidad.ComprobarAsync(grupo.Id, datos.Nombre, null, cancellationToken);

        var opcion = OpcionModificador.Crear(restauranteId, grupo.Id, datos, reloj.Ahora);
        opciones.Agregar(opcion);
        await opciones.GuardarCambiosAsync(cancellationToken);

        return OpcionDto.Desde(opcion);
    }
}
