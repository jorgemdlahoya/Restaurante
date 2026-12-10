namespace Restaurante.Application.Comun.Excepciones;

/// <summary>Otro proceso cambió la fila desde que se leyó (concurrencia optimista, 016/RNF-02): recargar y repetir.</summary>
public sealed class ConflictoConcurrenciaException(Exception interna)
    : Exception("Los datos cambiaron mientras se guardaban.", interna);
