namespace Restaurante.Application.Features.Tablero.ObtenerTableroCaja;

/// <summary>Tablero de Caja: pedidos activos de la sucursal y su zona horaria (017/RF-10).</summary>
public sealed record TableroCajaDto(string ZonaHoraria, IReadOnlyList<PedidoCajaDto> Pedidos);

/// <summary>
/// Pedido de Caja con cliente, total y pago; no lleva líneas (017/RF-10). <c>AvisoListaFallido</c>: el WhatsApp de
/// orden lista no llegó al cliente (020/RF-06).
/// </summary>
public sealed record PedidoCajaDto(
    Guid Id, int Numero, string Canal, string Estado, DateTimeOffset CreadoEn, string NombreCliente,
    string TelefonoCliente, decimal Total, bool Pagado, DateTimeOffset? PagadoEn, bool AvisoListaFallido);
