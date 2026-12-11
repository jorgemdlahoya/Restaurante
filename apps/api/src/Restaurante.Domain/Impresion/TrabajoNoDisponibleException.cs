namespace Restaurante.Domain.Impresion;

/// <summary>El trabajo no se puede reclamar: otro dispositivo lo tiene vigente o ya se imprimió (021/RF-16).</summary>
public sealed class TrabajoNoDisponibleException()
    : Exception("El trabajo ya lo tomó otro dispositivo.");
