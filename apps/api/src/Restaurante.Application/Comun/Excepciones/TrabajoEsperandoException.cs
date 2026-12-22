namespace Restaurante.Application.Comun.Excepciones;

/// <summary>El pedido ya tiene un trabajo de impresión sin terminar en esa estación (030/RF-09).</summary>
public sealed class TrabajoEsperandoException(Exception? interna = null)
    : Exception("Ya hay un ticket de esa estación esperando impresión.", interna);
