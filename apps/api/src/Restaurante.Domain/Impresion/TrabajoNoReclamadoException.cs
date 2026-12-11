namespace Restaurante.Domain.Impresion;

/// <summary>El dispositivo informa un resultado de un trabajo que no tiene reclamado (021/RF-17).</summary>
public sealed class TrabajoNoReclamadoException()
    : Exception("El trabajo no está reclamado por este dispositivo.");
