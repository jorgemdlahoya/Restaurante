namespace Restaurante.Application.Features.Pedidos.ObtenerPedidoPublico;

/// <summary>
/// Datos públicos del pedido (016/RF-15): sin nombre, teléfono completo, hash ni sal. <c>Verificacion</c> sólo existe
/// mientras el estado efectivo es <c>PendienteConfirmacion</c>; el código nunca viaja aquí.
/// </summary>
public sealed record PedidoPublicoDto(
    int Numero, string Estado, decimal Total, string TelefonoTerminacion, VerificacionPublicaDto? Verificacion);

/// <summary>Estado de la verificación: vencimiento del código, intentos y reenvíos que quedan, y si el último envío falló.</summary>
public sealed record VerificacionPublicaDto(
    DateTimeOffset VenceEn, int IntentosRestantes, int ReenviosRestantes, bool UltimoEnvioFallido);
