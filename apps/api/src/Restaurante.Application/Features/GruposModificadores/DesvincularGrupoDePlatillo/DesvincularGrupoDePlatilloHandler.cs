using MediatR;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;

namespace Restaurante.Application.Features.GruposModificadores.DesvincularGrupoDePlatillo;

/// <summary>Quita el vínculo de un grupo con todo el platillo (009/RF-14).</summary>
public sealed class DesvincularGrupoDePlatilloHandler(IPlatilloRepository platillos, IGrupoModificadoresRepository grupos)
    : IRequestHandler<DesvincularGrupoDePlatilloCommand>
{
    public async Task Handle(DesvincularGrupoDePlatilloCommand request, CancellationToken cancellationToken)
    {
        var platillo = await platillos.ObtenerPorIdAsync(request.PlatilloId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesPlatillo.NoEncontrado);
        var vinculo = await grupos.ObtenerVinculoPlatilloAsync(request.GrupoId, platillo.Id, cancellationToken)
            ?? throw new NoEncontradoException(MensajesGrupo.VinculoNoEncontrado);

        grupos.QuitarVinculo(vinculo);
        await grupos.GuardarCambiosAsync(cancellationToken);
    }
}
