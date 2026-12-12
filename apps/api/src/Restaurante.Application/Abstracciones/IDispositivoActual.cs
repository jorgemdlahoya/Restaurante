using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Abstracciones;

/// <summary>
/// Impresora (teléfono) autenticada con su código de vinculación en la petición en curso (021/RF-13). Sólo existe en
/// los endpoints de la cola del teléfono; leerla fuera de ellos es un error de programación.
/// </summary>
public interface IDispositivoActual
{
    Guid Id { get; }

    /// <summary>Estaciones que atiende la impresora.</summary>
    EstacionImpresion Estaciones { get; }

    /// <summary>Ancho del papel de la impresora: fija las columnas del ticket (022/RF-02).</summary>
    AnchoPapel Ancho { get; }
}
