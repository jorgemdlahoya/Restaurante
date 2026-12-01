namespace Restaurante.Application.Features.MenuPublico;

/// <summary>Platillo del menú público: simple (con variante y precio) o configurable (con precio "desde"). No expone grupos ni estados.</summary>
public sealed record MenuPublicoPlatilloDto(
    Guid Id, string Nombre, string? Descripcion, string Tipo, Guid? VarianteId, decimal? Precio, decimal? PrecioDesde);

/// <summary>Categoría del menú público con sus platillos a la venta.</summary>
public sealed record MenuPublicoCategoriaDto(Guid Id, string Nombre, IReadOnlyList<MenuPublicoPlatilloDto> Platillos);

/// <summary>Menú que ve un comensal sin sesión en una sucursal (012/RF-01).</summary>
public sealed record MenuPublicoDto(IReadOnlyList<MenuPublicoCategoriaDto> Categorias);
