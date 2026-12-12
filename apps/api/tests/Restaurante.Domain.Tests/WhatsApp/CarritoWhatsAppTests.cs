using Restaurante.Domain.WhatsApp;

namespace Restaurante.Domain.Tests.WhatsApp;

public class CarritoWhatsAppTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private static CarritoWhatsApp Nuevo() =>
        CarritoWhatsApp.Crear(Guid.NewGuid(), Guid.NewGuid(), "+525512345678", Inicio);

    [Fact(DisplayName = "024/RF-07: agregar la misma variante suma la cantidad en la misma línea")]
    public void Agregar_MismaVariante_Suma()
    {
        var carrito = Nuevo();
        var variante = Guid.NewGuid();

        Assert.IsType<ResultadoAgregarCarrito.Agregada>(carrito.Agregar(variante, 2, "m1", Inicio));
        var resultado = carrito.Agregar(variante, 3, "m2", Inicio.AddMinutes(1));

        var sumada = Assert.IsType<ResultadoAgregarCarrito.Sumada>(resultado);
        Assert.Equal(5, sumada.Total);
        var linea = Assert.Single(carrito.Lineas);
        Assert.Equal(5, linea.Cantidad);
        Assert.Equal(Inicio.AddMinutes(1), carrito.UltimoCambio);
        Assert.Equal("m2", carrito.UltimoMensajeAplicado);
    }

    [Fact(DisplayName = "024/RF-07: otra variante crea una línea nueva con OpcionIds vacía")]
    public void Agregar_OtraVariante_LineaNueva()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        carrito.Agregar(a, 1, "m1", Inicio);
        carrito.Agregar(b, 4, "m2", Inicio);

        Assert.Equal(2, carrito.Lineas.Count);
        Assert.Equal(new[] { a, b }, carrito.Lineas.Select(l => l.VarianteId));
        Assert.Equal(new[] { 0, 1 }, carrito.Lineas.Select(l => l.Orden));
        Assert.All(carrito.Lineas, l =>
        {
            Assert.Empty(l.OpcionIds);
            Assert.Equal(carrito.Id, l.CarritoId);
        });
    }

    [Fact(DisplayName = "024/RF-08: 98 + 2 devuelve ExcedeMaximoPorLinea(98) sin cambiar el carrito")]
    public void Agregar_ExcedeMaximoPorLinea()
    {
        var carrito = Nuevo();
        var variante = Guid.NewGuid();
        carrito.Agregar(variante, 98, "m1", Inicio);

        var resultado = carrito.Agregar(variante, 2, "m2", Inicio.AddMinutes(5));

        var exceso = Assert.IsType<ResultadoAgregarCarrito.ExcedeMaximoPorLinea>(resultado);
        Assert.Equal(98, exceso.Actual);
        Assert.Equal(98, Assert.Single(carrito.Lineas).Cantidad);
        Assert.Equal(Inicio, carrito.UltimoCambio);
        Assert.Equal("m1", carrito.UltimoMensajeAplicado);
    }

    [Fact(DisplayName = "024/RF-08: 98 + 1 deja 99")]
    public void Agregar_LlegaAlMaximo()
    {
        var carrito = Nuevo();
        var variante = Guid.NewGuid();
        carrito.Agregar(variante, 98, "m1", Inicio);

        var resultado = carrito.Agregar(variante, 1, "m2", Inicio);

        Assert.Equal(99, Assert.IsType<ResultadoAgregarCarrito.Sumada>(resultado).Total);
        Assert.Equal(99, Assert.Single(carrito.Lineas).Cantidad);
    }

    [Fact(DisplayName = "024/RF-08: una cantidad fuera de 1 a 99 lanza ArgumentOutOfRangeException")]
    public void Agregar_CantidadFueraDeRango()
    {
        var carrito = Nuevo();

        Assert.Throws<ArgumentOutOfRangeException>(() => carrito.Agregar(Guid.NewGuid(), 0, "m1", Inicio));
        Assert.Throws<ArgumentOutOfRangeException>(() => carrito.Agregar(Guid.NewGuid(), 100, "m1", Inicio));
    }

    [Fact(DisplayName = "024/RF-09: la línea 21 devuelve ExcedeMaximoLineas; sumar a una línea existente con 20 líneas sí se permite")]
    public void Agregar_MaximoLineas()
    {
        var carrito = Nuevo();
        var variantes = Enumerable.Range(0, CarritoWhatsApp.MaximoLineas).Select(_ => Guid.NewGuid()).ToList();
        for (var i = 0; i < variantes.Count; i++)
            carrito.Agregar(variantes[i], 1, $"m{i}", Inicio);

        var rechazada = carrito.Agregar(Guid.NewGuid(), 1, "m-extra", Inicio.AddMinutes(1));
        Assert.IsType<ResultadoAgregarCarrito.ExcedeMaximoLineas>(rechazada);
        Assert.Equal(20, carrito.Lineas.Count);
        Assert.Equal(Inicio, carrito.UltimoCambio);

        var sumada = carrito.Agregar(variantes[3], 2, "m-suma", Inicio.AddMinutes(2));
        Assert.Equal(3, Assert.IsType<ResultadoAgregarCarrito.Sumada>(sumada).Total);
        Assert.Equal(20, carrito.Lineas.Count);
    }

    [Fact(DisplayName = "024/RF-17: el carrito sigue vigente a 1:59:59 del último cambio y caduca a las 2:00:00")]
    public void EstaVigente_Limite()
    {
        var carrito = Nuevo();
        carrito.Agregar(Guid.NewGuid(), 1, "m1", Inicio);

        Assert.True(carrito.EstaVigente(Inicio.AddHours(1).AddMinutes(59).AddSeconds(59)));
        Assert.False(carrito.EstaVigente(Inicio.AddHours(2)));
    }

    [Fact(DisplayName = "024/RNF-03: un segundo Agregar con el mismo idMensaje devuelve YaAplicado y no suma")]
    public void Agregar_MismoIdMensaje_YaAplicado()
    {
        var carrito = Nuevo();
        var variante = Guid.NewGuid();
        carrito.Agregar(variante, 2, "m1", Inicio);

        var resultado = carrito.Agregar(variante, 2, "m1", Inicio.AddMinutes(10));

        Assert.IsType<ResultadoAgregarCarrito.YaAplicado>(resultado);
        Assert.Equal(2, Assert.Single(carrito.Lineas).Cantidad);
        Assert.Equal(Inicio, carrito.UltimoCambio);
    }

    [Fact(DisplayName = "024/RF-07: Vaciar quita las líneas y borra el último mensaje aplicado")]
    public void Vaciar_QuitaLineas()
    {
        var carrito = Nuevo();
        carrito.Agregar(Guid.NewGuid(), 2, "m1", Inicio);

        carrito.Vaciar();

        Assert.Empty(carrito.Lineas);
        Assert.Null(carrito.UltimoMensajeAplicado);
    }

    [Fact(DisplayName = "024/RF-07: crear un carrito con un teléfono no E.164 lanza ArgumentException")]
    public void Crear_TelefonoInvalido()
    {
        Assert.Throws<ArgumentException>(() =>
            CarritoWhatsApp.Crear(Guid.NewGuid(), Guid.NewGuid(), "55 1234", Inicio));
    }
}
