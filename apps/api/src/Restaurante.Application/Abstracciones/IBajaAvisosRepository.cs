namespace Restaurante.Application.Abstracciones;

/// <summary>Bajas de avisos por (sucursal, teléfono) (023/RF-20); las consultas respetan el filtro de restaurante.</summary>
public interface IBajaAvisosRepository
{
    Task<bool> EstaDadoDeBajaAsync(Guid sucursalId, string telefono, CancellationToken ct);

    /// <summary>Idempotente; no guarda.</summary>
    Task DarDeBajaAsync(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora, CancellationToken ct);

    /// <summary>Marca para borrar si existe; no guarda.</summary>
    Task QuitarAsync(Guid sucursalId, string telefono, CancellationToken ct);
}
