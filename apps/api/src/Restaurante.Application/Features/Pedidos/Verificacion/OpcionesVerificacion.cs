namespace Restaurante.Application.Features.Pedidos.Verificacion;

/// <summary>
/// Configuración de la verificación del pedido web. <c>ModoPruebas</c> (variable <c>WHATSAPP_MODO_PRUEBAS</c>, apagado
/// por defecto) incluye el código en claro (<c>codigoPrueba</c>) en las respuestas que lo generan (016/RF-04).
/// </summary>
public sealed record OpcionesVerificacion(bool ModoPruebas);
