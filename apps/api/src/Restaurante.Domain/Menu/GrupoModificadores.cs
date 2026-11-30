using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Menu;

/// <summary>Grupo reutilizable de modificadores con su regla de selección (009/RF-02, RF-04).</summary>
public sealed class GrupoModificadores : IEntidadDeRestaurante, IEliminable
{
    public const int LongitudMaximaNombre = 24;

    // Requerido por EF Core.
    private GrupoModificadores()
    {
        Nombre = string.Empty;
        NombreNormalizado = string.Empty;
    }

    private GrupoModificadores(Guid id, Guid restauranteId, DatosGrupoModificadores datos, DateTimeOffset creadoEn)
    {
        Id = id;
        RestauranteId = restauranteId;
        Activo = true;
        CreadoEn = creadoEn;
        Nombre = string.Empty;
        NombreNormalizado = string.Empty;
        Aplicar(datos);
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public string Nombre { get; private set; }
    public string NombreNormalizado { get; private set; }
    public int Minimo { get; private set; }
    public int Maximo { get; private set; }
    public bool Activo { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? EliminadaEn { get; private set; }

    public bool EsObligatorio => Minimo > 0;

    public static string NormalizarNombre(string nombre) => nombre.Trim().ToLowerInvariant();

    public static GrupoModificadores Crear(Guid restauranteId, DatosGrupoModificadores datos, DateTimeOffset creadoEn)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return new GrupoModificadores(Guid.NewGuid(), restauranteId, datos, creadoEn);
    }

    public void Editar(DatosGrupoModificadores datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        Aplicar(datos);
    }

    public void Activar() => Activo = true;

    public void Desactivar() => Activo = false;

    public void Eliminar(DateTimeOffset ahora) => EliminadaEn = ahora;

    // Valida todo antes de asignar, para no dejar la entidad a medias si algo falla.
    private void Aplicar(DatosGrupoModificadores datos)
    {
        var nombre = datos.Nombre?.Trim() ?? string.Empty;
        if (nombre.Length is 0 || nombre.Length > LongitudMaximaNombre)
        {
            throw new ArgumentException(
                $"El nombre debe tener entre 1 y {LongitudMaximaNombre} caracteres.", nameof(datos));
        }

        var errores = ReglaSeleccion.Errores(datos.Minimo, datos.Maximo);
        if (errores.Count > 0)
        {
            throw new ArgumentException(
                string.Join("; ", errores.Values.SelectMany(mensajes => mensajes)), nameof(datos));
        }

        Nombre = nombre;
        NombreNormalizado = NormalizarNombre(nombre);
        Minimo = datos.Minimo;
        Maximo = datos.Maximo;
    }
}
