using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.GruposModificadores.VincularGrupoAPlatillo;

/// <summary>
/// Vincula un grupo a todo el platillo (009/RF-10). Absorbe los vínculos del mismo grupo en las variantes del
/// platillo y guarda una sola vez. Un grupo inactivo se puede vincular (009/RF-13).
/// </summary>
public sealed class VincularGrupoAPlatilloHandler(
    IPlatilloRepository platillos,
    IVarianteRepository variantes,
    IGrupoModificadoresRepository grupos,
    IReloj reloj) : IRequestHandler<VincularGrupoAPlatilloCommand>
{
    public async Task Handle(VincularGrupoAPlatilloCommand request, CancellationToken cancellationToken)
    {
        var platillo = await platillos.ObtenerPorIdAsync(request.PlatilloId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesPlatillo.NoEncontrado);
        // El validador (pipeline) garantiza que GrupoId tiene valor.
        var grupo = await GrupoDelContexto.ObtenerAsync(grupos, request.GrupoId!.Value, cancellationToken);

        if (await grupos.ObtenerVinculoPlatilloAsync(grupo.Id, platillo.Id, cancellationToken) is not null)
        {
            throw new ConflictoException(MensajesGrupo.YaVinculado);
        }

        var ids = (await variantes.ListarPorPlatilloAsync(platillo.Id, cancellationToken))
            .Select(v => v.Id).ToList();
        var absorbidos = await grupos.ListarVinculosDeVariantesParaModificarAsync(ids, cancellationToken);
        foreach (var vinculo in absorbidos.Where(v => v.GrupoId == grupo.Id))
        {
            grupos.QuitarVinculo(vinculo);
        }

        grupos.AgregarVinculo(GrupoPlatillo.Crear(platillo.RestauranteId, grupo.Id, platillo.Id, reloj.Ahora));
        await grupos.GuardarCambiosAsync(cancellationToken);
    }
}
