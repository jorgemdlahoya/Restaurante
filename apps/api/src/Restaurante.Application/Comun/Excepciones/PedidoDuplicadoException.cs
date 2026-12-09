namespace Restaurante.Application.Comun.Excepciones;

/// <summary>La clave de idempotencia ya registró un pedido en la sucursal (015/RF-07).</summary>
public sealed class PedidoDuplicadoException() : Exception("Ya existe un pedido con esa clave de idempotencia.");
