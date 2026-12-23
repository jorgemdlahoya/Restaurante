using MediatR;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Features.Tablero.Acciones;

/// <summary>
/// Marca el pedido como lista (017/RF-07). Sólo si el pedido cambió avisa al cliente por WhatsApp desde el número de
/// la sucursal (020/RF-01, RF-02); un envío fallido no cambia la respuesta (RF-04) y marca el pedido para que Caja
/// vocee al cliente (RF-05). El log lleva sólo el id del pedido (RF-09).
/// </summary>
public sealed class MarcarListaHandler(
    AccionTablero accion,
    ISucursalRepository sucursales,
    IEnviadorWhatsApp enviador,
    IBajaAvisosRepository bajas,
    ILogger<MarcarListaHandler> logger)
    : IRequestHandler<MarcarListaCommand, AccionTableroDto>
{
    public async Task<AccionTableroDto> Handle(MarcarListaCommand request, CancellationToken cancellationToken)
    {
        var (pedido, cambio) = await accion.AplicarAsync(request.PedidoId, p => p.MarcarLista(), cancellationToken);

        // La respuesta se toma antes de marcar: la marca recarga el pedido y no debe cambiar lo que ve Cocina.
        var dto = new AccionTableroDto(pedido.Id, pedido.Estado.ToString(), pedido.Pagado, pedido.PagadoEn);

        if (cambio && !await AvisarClienteAsync(pedido))
        {
            logger.LogWarning("No se pudo avisar por WhatsApp que el pedido {PedidoId} está listo", pedido.Id);
            await accion.MarcarAsync(pedido.Id, p => p.MarcarAvisoListaFallido());
        }

        return dto;
    }

    /// <summary>
    /// Sin el token de la petición: el pedido ya está listo y guardado. Cualquier excepción cuenta como envío
    /// fallido y no se adjunta al log porque su mensaje podría incluir el teléfono o el texto (Art. 1.5).
    /// </summary>
    private async Task<bool> AvisarClienteAsync(Pedido pedido)
    {
        try
        {
            var sucursal = await sucursales.ObtenerPorIdAsync(pedido.SucursalId, CancellationToken.None);
            // 023/RF-21: con baja de avisos de esa sucursal no se envía y cuenta como aviso fallido para que Caja vocee.
            if (sucursal is null || await bajas.EstaDadoDeBajaAsync(sucursal.Id, pedido.TelefonoCliente, CancellationToken.None))
            {
                return false;
            }

            return await enviador.EnviarAsync(
                OrigenWhatsApp.De(sucursal), pedido.TelefonoCliente,
                new AvisoWhatsApp.OrdenLista(pedido.NombreCliente, pedido.Numero), CancellationToken.None);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
