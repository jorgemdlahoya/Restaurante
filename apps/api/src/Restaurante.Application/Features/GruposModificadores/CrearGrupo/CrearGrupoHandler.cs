using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.GruposModificadores.CrearGrupo;

public sealed class CrearGrupoHandler(
    IGrupoModificadoresRepository grupos,
    IReloj reloj,
    IContextoRestaurante contexto) : IRequestHandler<CrearGrupoCommand, GrupoModificadoresDto>
{
    public async Task<GrupoModificadoresDto> Handle(CrearGrupoCommand request, CancellationToken cancellationToken)
    {
        var restauranteId = contexto.RestauranteId
            ?? throw new InvalidOperationException("No se puede crear un grupo fuera del ámbito de un restaurante.");

        var datos = request.Datos.ADominio();
        if (await grupos.ExisteNombreAsync(GrupoModificadores.NormalizarNombre(datos.Nombre), null, cancellationToken))
        {
            throw new ConflictoCamposException(new Dictionary<string, string[]>
            {
                ["nombre"] = [MensajesGrupo.NombreRepetido],
            });
        }

        var grupo = GrupoModificadores.Crear(restauranteId, datos, reloj.Ahora);
        grupos.Agregar(grupo);
        await grupos.GuardarCambiosAsync(cancellationToken);

        // Un grupo recién creado no tiene vínculos: nadie lo usa todavía.
        return GrupoModificadoresDto.Desde(new GrupoConUso(grupo, 0));
    }
}
