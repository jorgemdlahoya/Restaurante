namespace Restaurante.Application.Features.Tablero.Cancelacion;

/// <summary>Respuesta de la cancelación desde Caja; <c>AvisoEnviado</c> indica si salió el WhatsApp (018/RF-10, RF-11).</summary>
public sealed record CancelacionPedidoDto(Guid Id, string Estado, bool Pagado, bool AvisoEnviado);
