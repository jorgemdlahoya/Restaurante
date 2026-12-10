namespace Restaurante.Application.Features.Pedidos.ReenviarCodigoPedido;

/// <summary>
/// Respuesta del reenvío (016/RF-09, RF-04): reenvíos que quedan, vencimiento del código nuevo, si el envío salió y,
/// sólo con el modo de pruebas, el código en claro.
/// </summary>
public sealed record CodigoReenviadoDto(int ReenviosRestantes, DateTimeOffset VenceEn, bool CodigoEnviado, string? CodigoPrueba);
