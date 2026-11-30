using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.GruposModificadores.CrearGrupo;

public sealed class CrearGrupoHandler(
    IGrupoModificadoresRepository grupos,
    ComprobadorUnicidadGrupo unicidad,
    IReloj reloj,
    IContextoRestaurante contexto) : IRequestHandler<CrearGrupoCommand, GrupoModificadoresDto>
{
    public async Task<GrupoModificadoresDto> Handle(CrearGrupoCommand request, CancellationToken cancellationToken)
    {
        var restauranteId = contexto.RestauranteId
            ?? throw new InvalidOperationException("No se puede crear un grupo fuera del ámbito de un restaurante.");

        var datos = request.Datos.ADominio();
        await unicidad.ComprobarAsync(datos.Nombre, null, cancellationToken);

        var grupo = GrupoModificadores.Crear(restauranteId, datos, reloj.Ahora);
        grupos.Agregar(grupo);
        await grupos.GuardarCambiosAsync(cancellationToken);

        // Un grupo recién creado no tiene vínculos: nadie lo usa todavía.
        return GrupoModificadoresDto.Desde(new GrupoConUso(grupo, 0));
    }
}
