using Restaurante.Domain.Impresion;

namespace Restaurante.Domain.Tests.Impresion;

public class DispositivoImpresionTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));
    private static readonly string Huella = new('a', 64);

    private static DispositivoImpresion Nuevo(string nombre = "Barra", EstacionImpresion estaciones = EstacionImpresion.Mostrador) =>
        DispositivoImpresion.Crear(Guid.NewGuid(), Guid.NewGuid(), nombre, AnchoPapel.Mm58, estaciones, Huella, Ahora);

    [Fact(DisplayName = "021/RF-02: Crear recorta el nombre y guarda ancho, estaciones y huella")]
    public void CrearGuardaDatos()
    {
        var restauranteId = Guid.NewGuid();
        var sucursalId = Guid.NewGuid();

        var d = DispositivoImpresion.Crear(restauranteId, sucursalId, "  Cocina 1  ", AnchoPapel.Mm80,
            EstacionImpresion.Mostrador | EstacionImpresion.Cocina, Huella, Ahora);

        Assert.NotEqual(Guid.Empty, d.Id);
        Assert.Equal(restauranteId, d.RestauranteId);
        Assert.Equal(sucursalId, d.SucursalId);
        Assert.Equal("Cocina 1", d.Nombre);
        Assert.Equal(AnchoPapel.Mm80, d.Ancho);
        Assert.Equal(EstacionImpresion.Mostrador | EstacionImpresion.Cocina, d.Estaciones);
        Assert.Equal(Huella, d.HuellaCodigo);
        Assert.Equal(Ahora, d.CreadoEn);
        Assert.Null(d.EliminadaEn);
        Assert.True(d.Atiende(EstacionImpresion.Cocina));
        Assert.True(d.Atiende(EstacionImpresion.Mostrador));
    }

    [Theory(DisplayName = "021/RF-02: Crear rechaza nombre vacío, de más de 60 caracteres o sin estaciones")]
    [InlineData("", 1)]
    [InlineData("   ", 1)]
    [InlineData("x", 0)]
    [InlineData("LONGITUD61", 1)]
    public void CrearRechazaInvalidos(string nombre, int estaciones)
    {
        if (nombre == "LONGITUD61")
        {
            nombre = new string('n', 61);
        }

        Assert.Throws<ArgumentException>(() => DispositivoImpresion.Crear(Guid.NewGuid(), Guid.NewGuid(), nombre,
            AnchoPapel.Mm58, (EstacionImpresion)estaciones, Huella, Ahora));
    }

    [Fact(DisplayName = "021/RF-02: Crear acepta un nombre de exactamente 60 caracteres")]
    public void CrearAceptaSesentaCaracteres()
    {
        var d = Nuevo(new string('n', 60));
        Assert.Equal(60, d.Nombre.Length);
    }

    [Fact(DisplayName = "021/RF-04: Editar cambia nombre, ancho y estaciones y conserva la huella")]
    public void EditarCambiaDatos()
    {
        var d = Nuevo();

        d.Editar("  Pase  ", AnchoPapel.Mm80, EstacionImpresion.Cocina);

        Assert.Equal("Pase", d.Nombre);
        Assert.Equal(AnchoPapel.Mm80, d.Ancho);
        Assert.Equal(EstacionImpresion.Cocina, d.Estaciones);
        Assert.Equal(Huella, d.HuellaCodigo);
        Assert.False(d.Atiende(EstacionImpresion.Mostrador));
        Assert.Throws<ArgumentException>(() => d.Editar(" ", AnchoPapel.Mm58, EstacionImpresion.Cocina));
        Assert.Throws<ArgumentException>(() => d.Editar("Pase", AnchoPapel.Mm58, EstacionImpresion.Ninguna));
    }

    [Fact(DisplayName = "021/RF-05: CambiarCodigo reemplaza la huella")]
    public void CambiarCodigoReemplazaHuella()
    {
        var d = Nuevo();
        var nueva = new string('b', 64);

        d.CambiarCodigo(nueva);

        Assert.Equal(nueva, d.HuellaCodigo);
    }

    [Fact(DisplayName = "021/RF-06: DarDeBaja marca EliminadaEn con la hora dada")]
    public void DarDeBajaMarcaEliminadaEn()
    {
        var d = Nuevo();
        var baja = Ahora.AddHours(3);

        d.DarDeBaja(baja);

        Assert.Equal(baja, d.EliminadaEn);
    }
}
