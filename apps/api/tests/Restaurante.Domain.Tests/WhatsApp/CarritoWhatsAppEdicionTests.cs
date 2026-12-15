using Restaurante.Domain.WhatsApp;

namespace Restaurante.Domain.Tests.WhatsApp;

public class CarritoWhatsAppEdicionTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Despues = Inicio.AddMinutes(10);

    private static CarritoWhatsApp Nuevo() =>
        CarritoWhatsApp.Crear(Guid.NewGuid(), Guid.NewGuid(), "+525512345678", Inicio);

    private static Guid IdLinea(CarritoWhatsApp carrito, Guid varianteId) =>
        carrito.Lineas.Single(l => l.VarianteId == varianteId).Id;

    [Fact(DisplayName = "027/RF-06: QuitarLinea quita la línea, reordena las demás, cambia UltimoCambio y UltimoMensajeAplicado y devuelve true")]
    public void QuitarLinea_QuitaYReordena()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        carrito.Agregar(a, 1, "m1", Inicio);
        carrito.Agregar(b, 1, "m2", Inicio);
        carrito.Agregar(c, 1, "m3", Inicio);

        var quitada = carrito.QuitarLinea(IdLinea(carrito, b), "m4", Despues);

        Assert.True(quitada);
        Assert.Equal([a, c], carrito.Lineas.Select(l => l.VarianteId).ToArray());
        Assert.Equal([0, 1], carrito.Lineas.Select(l => l.Orden).ToArray());
        Assert.Equal(Despues, carrito.UltimoCambio);
        Assert.Equal("m4", carrito.UltimoMensajeAplicado);
    }

    [Fact(DisplayName = "027/RF-14: QuitarLinea y CambiarCantidad con el resumen mostrado dejan PasoCierre en Ninguno y borran los precios mostrados")]
    public void Editar_ReiniciaElCierre()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        carrito.Agregar(a, 1, "m1", Inicio);
        carrito.Agregar(b, 1, "m2", Inicio);
        var idA = IdLinea(carrito, a);
        var idB = IdLinea(carrito, b);
        var precios = new Dictionary<Guid, decimal> { [idA] = 10m, [idB] = 20m };

        carrito.MostrarResumen("Ana", precios);
        carrito.CambiarCantidad(idA, 3, "m3", Despues);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.All(carrito.Lineas, l => Assert.Null(l.PrecioMostrado));

        carrito.MostrarResumen("Ana", precios);
        carrito.QuitarLinea(idB, "m4", Despues);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.All(carrito.Lineas, l => Assert.Null(l.PrecioMostrado));
    }

    [Fact(DisplayName = "027/RF-08: CambiarCantidad fija la cantidad (de 2 a 5 queda 5) y devuelve Cambiada")]
    public void CambiarCantidad_Fija()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        carrito.Agregar(a, 2, "m1", Inicio);

        var resultado = carrito.CambiarCantidad(IdLinea(carrito, a), 5, "m2", Despues);

        Assert.Equal(ResultadoCambiarCantidad.Cambiada, resultado);
        Assert.Equal(5, carrito.Lineas.Single().Cantidad);
        Assert.Equal(Despues, carrito.UltimoCambio);
    }

    [Fact(DisplayName = "027/RF-08: CambiarCantidad a la misma cantidad devuelve SinCambio sin tocar UltimoCambio, el cierre ni UltimoMensajeAplicado")]
    public void CambiarCantidad_Igual_SinCambio()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        carrito.Agregar(a, 2, "m1", Inicio);
        var id = IdLinea(carrito, a);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [id] = 10m });

        var resultado = carrito.CambiarCantidad(id, 2, "m2", Despues);

        Assert.Equal(ResultadoCambiarCantidad.SinCambio, resultado);
        Assert.Equal(Inicio, carrito.UltimoCambio);
        Assert.Equal("m1", carrito.UltimoMensajeAplicado);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Assert.Equal(10m, carrito.Lineas.Single().PrecioMostrado);
    }

    [Theory(DisplayName = "027/RF-08: CambiarCantidad con 0 o 100 lanza ArgumentOutOfRangeException")]
    [InlineData(0)]
    [InlineData(100)]
    public void CambiarCantidad_FueraDeRango_Lanza(int cantidad)
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        carrito.Agregar(a, 2, "m1", Inicio);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => carrito.CambiarCantidad(IdLinea(carrito, a), cantidad, "m2", Despues));
    }

    [Fact(DisplayName = "027/RF-12: QuitarLinea y CambiarCantidad de una línea inexistente no cambian nada (false / LineaNoEncontrada)")]
    public void LineaInexistente_NoCambiaNada()
    {
        var carrito = Nuevo();
        carrito.Agregar(Guid.NewGuid(), 2, "m1", Inicio);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal>());

        Assert.False(carrito.QuitarLinea(Guid.NewGuid(), "m2", Despues));
        Assert.Equal(
            ResultadoCambiarCantidad.LineaNoEncontrada, carrito.CambiarCantidad(Guid.NewGuid(), 5, "m3", Despues));

        Assert.Single(carrito.Lineas);
        Assert.Equal(2, carrito.Lineas.Single().Cantidad);
        Assert.Equal(Inicio, carrito.UltimoCambio);
        Assert.Equal("m1", carrito.UltimoMensajeAplicado);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
    }

    [Fact(DisplayName = "027/RF-16: una línea se quita y cambia sin mirar el menú")]
    public void SinDependenciaDelMenu()
    {
        var carrito = Nuevo();
        var variante = Guid.NewGuid();
        carrito.Agregar(variante, [Guid.NewGuid()], 1, "m1", Inicio);
        carrito.Agregar(Guid.NewGuid(), 1, "m2", Inicio);
        var id = IdLinea(carrito, variante);

        Assert.Equal(ResultadoCambiarCantidad.Cambiada, carrito.CambiarCantidad(id, 4, "m3", Despues));
        Assert.True(carrito.QuitarLinea(id, "m4", Despues));
        Assert.Single(carrito.Lineas);
    }

    [Fact(DisplayName = "027/RF-17: QuitarLinea y CambiarCantidad dejan UltimoMensajeAplicado con el id del mensaje")]
    public void DejanElIdDelMensaje()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        carrito.Agregar(a, 1, "m1", Inicio);
        carrito.Agregar(b, 1, "m2", Inicio);

        carrito.CambiarCantidad(IdLinea(carrito, a), 3, "cambio-1", Despues);
        Assert.Equal("cambio-1", carrito.UltimoMensajeAplicado);

        carrito.QuitarLinea(IdLinea(carrito, b), "quitar-1", Despues);
        Assert.Equal("quitar-1", carrito.UltimoMensajeAplicado);
    }
}
