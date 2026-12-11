namespace Restaurante.Domain.Impresion;

/// <summary>Ciclo de vida de un trabajo de impresión.</summary>
public enum EstadoTrabajoImpresion
{
    Pendiente,
    Enviado,
    Impreso,
    Fallido,
}
