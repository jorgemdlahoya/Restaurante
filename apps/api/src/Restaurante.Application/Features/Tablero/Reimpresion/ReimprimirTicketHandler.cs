using MediatR;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Usuarios;

namespace Restaurante.Application.Features.Tablero.Reimpresion;

/// <summary>
/// Crea el trabajo de reimpresión de un pedido del contexto. Comprueba en orden: pedido (030/RF-02), rol (RF-16),
/// estado (RF-03), impresora activa (RF-07), trabajo fallido (RF-06) y esperando (RF-05); si una regla falla no crea
/// nada. Tras guardar registra quién la pidió, sólo con ids (RF-20), y avisa a los teléfonos (RF-08).
/// </summary>
public sealed class ReimprimirTicketHandler(
    IPedidoRepository pedidos,
    IUsuarioActual usuario,
    IDispositivoImpresionRepository dispositivos,
    ITrabajoImpresionRepository trabajos,
    IReloj reloj,
    INotificadorImpresion notificador,
    ILogger<ReimprimirTicketHandler> logger)
    : IRequestHandler<ReimprimirTicketCommand, ReimpresionDto>
{
    private static readonly EstadoPedido[] EstadosReimprimibles =
        [EstadoPedido.Confirmada, EstadoPedido.EnPreparacion, EstadoPedido.ListaParaEntrega];

    public async Task<ReimpresionDto> Handle(ReimprimirTicketCommand request, CancellationToken cancellationToken)
    {
        var estacion = request.Estacion!.Value;
        var pedido = await pedidos.ObtenerPorIdAsync(request.PedidoId, cancellationToken)
            ?? throw new NoEncontradoException(MensajesVerificacion.PedidoNoEncontrado);

        if (usuario.Rol == Rol.Cocinero && estacion != EstacionImpresion.Cocina)
        {
            throw new ProhibidoException("Un cocinero sólo puede reimprimir la comanda de Cocina.");
        }

        if (!EstadosReimprimibles.Contains(pedido.Estado))
        {
            throw new ReimpresionNoPermitidaException(MensajesReimpresion.NoReimprimible);
        }

        var atendidas = await dispositivos.EstacionesAtendidasAsync(pedido.SucursalId, cancellationToken);
        if (!atendidas.HasFlag(estacion))
        {
            throw new ConflictoException(MensajesReimpresion.SinImpresora(estacion));
        }

        var anteriores = await trabajos.ListarPorPedidoAsync(pedido.Id, estacion, cancellationToken);
        if (anteriores.Any(t => t.Estado == EstadoTrabajoImpresion.Fallido))
        {
            throw new ConflictoException(MensajesReimpresion.Fallido(estacion));
        }

        if (anteriores.Any(t => t.EstaEsperando()))
        {
            throw new ConflictoException(MensajesReimpresion.Esperando(estacion));
        }

        var usuarioId = usuario.Id;
        var trabajo = TrabajoImpresion.CrearReimpresion(pedido, estacion, usuarioId, reloj.Ahora);
        trabajos.Agregar(trabajo);
        try
        {
            await trabajos.GuardarCambiosAsync(cancellationToken);
        }
        catch (TrabajoEsperandoException)
        {
            // Otra petición simultánea creó el suyo primero (030/RF-09).
            throw new ConflictoException(MensajesReimpresion.Esperando(estacion));
        }

        logger.LogInformation(
            "Reimpresión solicitada: pedido {PedidoId}, estación {Estacion}, usuario {UsuarioId}",
            pedido.Id, estacion, usuarioId);
        await AvisarTelefonosAsync(pedido);

        return new ReimpresionDto(trabajo.Id, pedido.Id, estacion.ToString());
    }

    /// <summary>
    /// Sin el token de la petición: el trabajo ya está guardado y los teléfonos deben saberlo. Un fallo del aviso no
    /// se propaga (030/RF-08).
    /// </summary>
    private async Task AvisarTelefonosAsync(Pedido pedido)
    {
        try
        {
            await notificador.NuevoPedidoGuardadoAsync(
                pedido.RestauranteId, pedido.SucursalId, pedido.Id, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo avisar a los teléfonos de impresión del pedido {PedidoId}", pedido.Id);
        }
    }
}
