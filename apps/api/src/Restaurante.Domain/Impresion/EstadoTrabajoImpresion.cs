namespace Restaurante.Domain.Impresion;

/// <summary>Ciclo de vida de un trabajo de impresión.</summary>
public enum EstadoTrabajoImpresion
{
    Pendiente,
    Enviado,
    Impreso,
    Fallido,

    /// <summary>El pedido se canceló antes de imprimir: el trabajo ya no se reclama ni aparece en la cola (022/RF-12).</summary>
    Descartado,
}
