using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Variantes;

namespace Restaurante.Application.Features.GruposModificadores.DesvincularGrupoDeVariante;

/// <summary>Quita el vínculo de un grupo con una variante (009/RF-14).</summary>
public sealed class DesvincularGrupoDeVarianteHandler(
    IPlatilloRepository platillos, IVarianteRepository variantes, IGrupoModificadoresRepository grupos)
    : IRequestHandler<DesvincularGrupoDeVarianteCommand>
{
    public async Task Handle(DesvincularGrupoDeVarianteCommand request, CancellationToken cancellationToken)
    {
        var variante = await VarianteDelContexto.ObtenerAsync(platillos, variantes, request.VarianteId, cancellationToken);
        var vinculo = await grupos.ObtenerVinculoVarianteAsync(request.GrupoId, variante.Id, cancellationToken)
            ?? throw new NoEncontradoException(MensajesGrupo.VinculoNoEncontrado);

        grupos.QuitarVinculo(vinculo);
        await grupos.GuardarCambiosAsync(cancellationToken);
    }
}
