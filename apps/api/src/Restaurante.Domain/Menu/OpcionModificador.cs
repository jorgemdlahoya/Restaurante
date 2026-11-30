using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Menu;

/// <summary>Opción elegible de un grupo de modificadores, con costo extra y orden (011/RF-02).</summary>
public sealed class OpcionModificador : IEntidadDeRestaurante, IEliminable
{
    public const int LongitudMaximaNombre = 24;

    // Requerido por EF Core.
    private OpcionModificador()
    {
        Nombre = string.Empty;
        NombreNormalizado = string.Empty;
    }

    private OpcionModificador(Guid id, Guid restauranteId, Guid grupoId, DatosOpcionModificador datos, DateTimeOffset creadaEn)
    {
        Id = id;
        RestauranteId = restauranteId;
        GrupoId = grupoId;
        Activa = true;
        CreadaEn = creadaEn;
        Nombre = string.Empty;
        NombreNormalizado = string.Empty;
        Aplicar(datos);
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid GrupoId { get; private set; }
    public string Nombre { get; private set; }
    public string NombreNormalizado { get; private set; }
    public decimal PrecioExtra { get; private set; }
    public int Orden { get; private set; }
    public bool Activa { get; private set; }
    public DateTimeOffset CreadaEn { get; private set; }
    public DateTimeOffset? EliminadaEn { get; private set; }

    public static string NormalizarNombre(string nombre) => nombre.Trim().ToLowerInvariant();

    public static OpcionModificador Crear(Guid restauranteId, Guid grupoId, DatosOpcionModificador datos, DateTimeOffset creadaEn)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return new OpcionModificador(Guid.NewGuid(), restauranteId, grupoId, datos, creadaEn);
    }

    public void Editar(DatosOpcionModificador datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        Aplicar(datos);
    }

    public void Activar() => Activa = true;

    public void Desactivar() => Activa = false;

    public void Eliminar(DateTimeOffset ahora) => EliminadaEn = ahora;

    // Valida todo antes de asignar, para no dejar la entidad a medias si algo falla.
    private void Aplicar(DatosOpcionModificador datos)
    {
        var nombre = datos.Nombre?.Trim() ?? string.Empty;
        if (nombre.Length is 0 || nombre.Length > LongitudMaximaNombre)
        {
            throw new ArgumentException(
                $"El nombre debe tener entre 1 y {LongitudMaximaNombre} caracteres.", nameof(datos));
        }

        var errores = Menu.PrecioExtra.Errores(datos.PrecioExtra);
        if (errores.Count > 0)
        {
            throw new ArgumentException(string.Join("; ", errores), nameof(datos));
        }

        if (datos.Orden < 1)
        {
            throw new ArgumentException("El orden debe ser un entero mayor o igual que 1", nameof(datos));
        }

        Nombre = nombre;
        NombreNormalizado = NormalizarNombre(nombre);
        PrecioExtra = datos.PrecioExtra;
        Orden = datos.Orden;
    }
}
