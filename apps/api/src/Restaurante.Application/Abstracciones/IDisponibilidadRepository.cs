using Restaurante.Application.Features.Disponibilidad;
using Restaurante.Domain.Menu;

namespace Restaurante.Application.Abstracciones;

/// <summary>
/// Disponibilidad (agotados) por sucursal. Las lecturas de marcas y las <c>Obtener…</c> ven sólo la sucursal del
/// contexto; los <c>…ParaModificar</c> ven las de todas las sucursales del restaurante.
/// </summary>
public interface IDisponibilidadRepository
{
    /// <summary>Tres consultas sin seguimiento: categorías, platillos y variantes activos y no eliminados.</summary>
    Task<MenuSucursal> CargarMenuALaVentaAsync(CancellationToken ct);

    Task<IReadOnlySet<Guid>> ListarPlatillosAgotadosAsync(CancellationToken ct);

    Task<IReadOnlySet<Guid>> ListarVariantesAgotadasAsync(CancellationToken ct);

    /// <summary>Con seguimiento, para poder quitarla.</summary>
    Task<PlatilloAgotado?> ObtenerPlatilloAgotadoAsync(Guid platilloId, CancellationToken ct);

    /// <summary>Con seguimiento, para poder quitarla.</summary>
    Task<VarianteAgotada?> ObtenerVarianteAgotadaAsync(Guid varianteId, CancellationToken ct);

    /// <summary>Marcas del platillo en todas las sucursales del restaurante, con seguimiento.</summary>
    Task<IReadOnlyList<PlatilloAgotado>> ListarMarcasDePlatilloParaModificarAsync(Guid platilloId, CancellationToken ct);

    /// <summary>Marcas de las variantes en todas las sucursales del restaurante, con seguimiento.</summary>
    Task<IReadOnlyList<VarianteAgotada>> ListarMarcasDeVariantesParaModificarAsync(
        IReadOnlyCollection<Guid> varianteIds, CancellationToken ct);

    void Agregar(PlatilloAgotado marca);

    void Agregar(VarianteAgotada marca);

    void Quitar(PlatilloAgotado marca);

    void Quitar(VarianteAgotada marca);

    Task GuardarCambiosAsync(CancellationToken ct);
}
