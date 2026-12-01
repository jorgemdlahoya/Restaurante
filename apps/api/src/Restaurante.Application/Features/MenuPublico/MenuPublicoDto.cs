namespace Restaurante.Application.Features.MenuPublico;

/// <summary>Opción elegible de un grupo del menú público; sólo las activas salen (013/RF-03).</summary>
public sealed record MenuPublicoOpcionDto(Guid Id, string Nombre, decimal PrecioExtra);

/// <summary>Grupo de modificadores visible (activo y completo) con sus opciones activas (013/RF-01).</summary>
public sealed record MenuPublicoGrupoDto(
    Guid Id, string Nombre, int Minimo, int Maximo, bool EsObligatorio, IReadOnlyList<MenuPublicoOpcionDto> Opciones);

/// <summary>Variante ofrecida de un platillo configurable con los grupos propios de la variante (013/RF-01).</summary>
public sealed record MenuPublicoVarianteDto(Guid Id, string Nombre, decimal Precio, IReadOnlyList<MenuPublicoGrupoDto> Grupos);

/// <summary>
/// Platillo del menú público: simple (con variante y precio; <c>Ingredientes</c>, <c>Grupos</c> y <c>Variantes</c> nulos)
/// o configurable (con precio "desde", ingredientes, grupos del platillo y variantes ofrecidas). No expone estados.
/// </summary>
public sealed record MenuPublicoPlatilloDto(
    Guid Id, string Nombre, string? Descripcion, string Tipo, Guid? VarianteId, decimal? Precio, decimal? PrecioDesde,
    IReadOnlyList<string>? Ingredientes = null,
    IReadOnlyList<MenuPublicoGrupoDto>? Grupos = null,
    IReadOnlyList<MenuPublicoVarianteDto>? Variantes = null);

/// <summary>Categoría del menú público con sus platillos a la venta.</summary>
public sealed record MenuPublicoCategoriaDto(Guid Id, string Nombre, IReadOnlyList<MenuPublicoPlatilloDto> Platillos);

/// <summary>Menú que ve un comensal sin sesión en una sucursal (012/RF-01).</summary>
public sealed record MenuPublicoDto(IReadOnlyList<MenuPublicoCategoriaDto> Categorias);
