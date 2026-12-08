namespace Restaurante.Domain.Pedidos;

/// <summary>Opción de un grupo tal como el menú público de la sucursal la ofrece.</summary>
public sealed record OpcionOfrecida(Guid Id, string NombreGrupo, string Nombre, decimal PrecioExtra);

/// <summary>Grupo de opciones con su mínimo y máximo de elecciones.</summary>
public sealed record GrupoOfrecido(Guid Id, string Nombre, int Minimo, int Maximo, IReadOnlyList<OpcionOfrecida> Opciones);

/// <summary>Variante ofrecida; <c>Grupos</c> son los que aplican (los del platillo y los de la variante).</summary>
public sealed record VarianteOfrecida(
    Guid Id,
    Guid PlatilloId,
    string NombrePlatillo,
    string NombreVariante,
    bool PlatilloTieneVariasVariantes,
    decimal Precio,
    IReadOnlyList<GrupoOfrecido> Grupos);

/// <summary>Lo que la sucursal ofrece hoy, indexado por variante; lo que no está aquí no se puede pedir.</summary>
public sealed record MenuOfrecido(IReadOnlyDictionary<Guid, VarianteOfrecida> Variantes);
