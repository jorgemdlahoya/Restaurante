namespace Restaurante.Domain.Pedidos;

/// <summary>Nombre visible de cada estado del pedido para mensajes al personal (017/RF-08).</summary>
public static class NombresEstado
{
    public static string Visible(EstadoPedido estado) => estado switch
    {
        EstadoPedido.PendienteConfirmacion => "Pendiente de confirmación",
        EstadoPedido.Confirmada => "Nuevo",
        EstadoPedido.EnPreparacion => "En preparación",
        EstadoPedido.ListaParaEntrega => "Lista para entregar",
        EstadoPedido.Entregada => "Entregada",
        EstadoPedido.Expirada => "Expirada",
        EstadoPedido.Cancelada => "Cancelada",
        _ => throw new ArgumentOutOfRangeException(nameof(estado), estado, "Estado de pedido desconocido."),
    };
}
