using Restaurante.Domain.Impresion;

namespace Restaurante.Application.Abstracciones;

public interface IDispositivoImpresionRepository
{
    /// <summary>Impresoras activas de la sucursal del contexto; sin seguimiento.</summary>
    Task<IReadOnlyList<DispositivoImpresion>> ListarAsync(CancellationToken ct);

    /// <summary>Impresora activa de la sucursal del contexto; con seguimiento.</summary>
    Task<DispositivoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Indica si otra impresora activa de la sucursal ya usa el nombre (sin distinguir mayúsculas);
    /// <paramref name="excepto"/> excluye la impresora que se edita.
    /// </summary>
    Task<bool> ExisteNombreAsync(string nombre, Guid? excepto, CancellationToken ct);

    /// <summary>Impresora activa de la sucursal del contexto con esa huella de código; sin seguimiento.</summary>
    Task<DispositivoImpresion?> ObtenerPorHuellaAsync(string huella, CancellationToken ct);

    /// <summary>Unión de las estaciones de las impresoras activas de la sucursal.</summary>
    Task<EstacionImpresion> EstacionesAtendidasAsync(Guid sucursalId, CancellationToken ct);

    void Agregar(DispositivoImpresion dispositivo);

    Task GuardarCambiosAsync(CancellationToken ct);
}
