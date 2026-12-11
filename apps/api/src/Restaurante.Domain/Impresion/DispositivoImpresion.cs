using Restaurante.Domain.Comun;

namespace Restaurante.Domain.Impresion;

/// <summary>
/// Impresora (teléfono con la app de impresión) registrada en una sucursal. Sólo guarda la huella del código de
/// vinculación, nunca el código (021/RF-02, RF-05).
/// </summary>
public sealed class DispositivoImpresion : IEntidadDeSucursal, IEliminable
{
    public const int LongitudMaximaNombre = 60;

    // Requerido por EF Core.
    private DispositivoImpresion()
    {
        Nombre = string.Empty;
        HuellaCodigo = string.Empty;
    }

    private DispositivoImpresion(
        Guid restauranteId, Guid sucursalId, string nombre, AnchoPapel ancho, EstacionImpresion estaciones,
        string huella, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        RestauranteId = restauranteId;
        SucursalId = sucursalId;
        Nombre = NombreValido(nombre);
        Ancho = ancho;
        Estaciones = EstacionesValidas(estaciones);
        HuellaCodigo = huella;
        CreadoEn = ahora;
    }

    public Guid Id { get; private set; }
    public Guid RestauranteId { get; private set; }
    public Guid SucursalId { get; private set; }
    public string Nombre { get; private set; }
    public AnchoPapel Ancho { get; private set; }
    public EstacionImpresion Estaciones { get; private set; }
    public string HuellaCodigo { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? EliminadaEn { get; private set; }

    public static DispositivoImpresion Crear(
        Guid restauranteId, Guid sucursalId, string nombre, AnchoPapel ancho, EstacionImpresion estaciones,
        string huella, DateTimeOffset ahora) =>
        new(restauranteId, sucursalId, nombre, ancho, estaciones, huella, ahora);

    public void Editar(string nombre, AnchoPapel ancho, EstacionImpresion estaciones)
    {
        var nombreValido = NombreValido(nombre);
        var estacionesValidas = EstacionesValidas(estaciones);
        Nombre = nombreValido;
        Ancho = ancho;
        Estaciones = estacionesValidas;
    }

    public void CambiarCodigo(string huella) => HuellaCodigo = huella;

    public void DarDeBaja(DateTimeOffset ahora) => EliminadaEn = ahora;

    public bool Atiende(EstacionImpresion estacion) => estacion != EstacionImpresion.Ninguna && Estaciones.HasFlag(estacion);

    private static string NombreValido(string nombre)
    {
        var recortado = nombre?.Trim() ?? string.Empty;
        if (recortado.Length == 0 || recortado.Length > LongitudMaximaNombre)
        {
            throw new ArgumentException($"El nombre debe tener entre 1 y {LongitudMaximaNombre} caracteres.", nameof(nombre));
        }

        return recortado;
    }

    private static EstacionImpresion EstacionesValidas(EstacionImpresion estaciones)
    {
        if (estaciones == EstacionImpresion.Ninguna)
        {
            throw new ArgumentException("La impresora debe atender al menos una estación.", nameof(estaciones));
        }

        return estaciones;
    }
}
