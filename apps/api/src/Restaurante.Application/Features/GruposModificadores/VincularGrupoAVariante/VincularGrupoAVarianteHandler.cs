using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Variantes;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.GruposModificadores.VincularGrupoAVariante;

/// <summary>
/// Vincula un grupo a una variante concreta (009/RF-11). Si el grupo ya aplica a todo su platillo, no se puede
/// vincular a la variante (009/RF-12).
/// </summary>
public sealed class VincularGrupoAVarianteHandler(
    IPlatilloRepository platillos,
    IVarianteRepository variantes,
    IGrupoModificadoresRepository grupos,
    IReloj reloj) : IRequestHandler<VincularGrupoAVarianteCommand>
{
    public async Task Handle(VincularGrupoAVarianteCommand request, CancellationToken cancellationToken)
    {
        var variante = await VarianteDelContexto.ObtenerAsync(platillos, variantes, request.VarianteId, cancellationToken);
        // El validador (pipeline) garantiza que GrupoId tiene valor.
        var grupo = await GrupoDelContexto.ObtenerAsync(grupos, request.GrupoId!.Value, cancellationToken);

        if (await grupos.ObtenerVinculoVarianteAsync(grupo.Id, variante.Id, cancellationToken) is not null)
        {
            throw new ConflictoException(MensajesGrupo.YaVinculado);
        }

        if (await grupos.ObtenerVinculoPlatilloAsync(grupo.Id, variante.PlatilloId, cancellationToken) is not null)
        {
            throw new ConflictoException(MensajesGrupo.YaEnPlatillo);
        }

        grupos.AgregarVinculo(GrupoVariante.Crear(variante.RestauranteId, grupo.Id, variante.Id, reloj.Ahora));
        await grupos.GuardarCambiosAsync(cancellationToken);
    }
}
