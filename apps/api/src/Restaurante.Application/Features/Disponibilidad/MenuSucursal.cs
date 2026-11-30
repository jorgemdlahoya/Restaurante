using Restaurante.Domain.Menu;

namespace Restaurante.Application.Features.Disponibilidad;

/// <summary>
/// Menú a la venta del restaurante (010/RF-01): categorías activas, sus platillos activos y sus variantes activas,
/// sin eliminados. Sin orden garantizado: el caso de uso lo ordena.
/// </summary>
public sealed record MenuSucursal(
    IReadOnlyList<Categoria> Categorias,
    IReadOnlyList<Platillo> Platillos,
    IReadOnlyList<Variante> Variantes);
