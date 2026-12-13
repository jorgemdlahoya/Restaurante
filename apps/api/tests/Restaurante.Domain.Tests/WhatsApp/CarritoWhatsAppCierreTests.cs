using Restaurante.Domain.WhatsApp;

namespace Restaurante.Domain.Tests.WhatsApp;

public class CarritoWhatsAppCierreTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private static CarritoWhatsApp Nuevo() =>
        CarritoWhatsApp.Crear(Guid.NewGuid(), Guid.NewGuid(), "+525512345678", Inicio);

    private static Guid IdLinea(CarritoWhatsApp carrito, Guid varianteId) =>
        carrito.Lineas.Single(l => l.VarianteId == varianteId).Id;

    [Fact(DisplayName = "025/RF-03: un carrito nuevo empieza en Ninguno, sin nombre y con VersionResumen 0")]
    public void Nuevo_EmpiezaSinCierre()
    {
        var carrito = Nuevo();

        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Null(carrito.NombreCliente);
        Assert.Equal(0, carrito.VersionResumen);
    }

    [Fact(DisplayName = "025/RF-01: EsperarNombre pasa a EsperandoNombre y DejarDeEsperarNombre vuelve a Ninguno; desde ResumenMostrado DejarDeEsperarNombre no cambia nada")]
    public void EsperarNombre_Y_DejarDeEsperar()
    {
        var carrito = Nuevo();

        carrito.EsperarNombre();
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
        carrito.DejarDeEsperarNombre();
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);

        carrito.Agregar(Guid.NewGuid(), 1, "m1", Inicio);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal>());
        carrito.DejarDeEsperarNombre();
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-05: MostrarResumen guarda el nombre, el precio mostrado de cada línea, pasa a ResumenMostrado e incrementa VersionResumen (1, luego 2)")]
    public void MostrarResumen_GuardaTodo()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        carrito.Agregar(a, 1, "m1", Inicio);
        carrito.Agregar(b, 2, "m2", Inicio);

        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [IdLinea(carrito, a)] = 50m });

        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Assert.Equal("Ana", carrito.NombreCliente);
        Assert.Equal(1, carrito.VersionResumen);
        Assert.Equal(50m, carrito.Lineas.Single(l => l.VarianteId == a).PrecioMostrado);
        Assert.Null(carrito.Lineas.Single(l => l.VarianteId == b).PrecioMostrado);

        carrito.MostrarResumen(
            "Ana", new Dictionary<Guid, decimal> { [IdLinea(carrito, a)] = 55m, [IdLinea(carrito, b)] = 10m });

        Assert.Equal(2, carrito.VersionResumen);
        Assert.Equal(55m, carrito.Lineas.Single(l => l.VarianteId == a).PrecioMostrado);
        Assert.Equal(10m, carrito.Lineas.Single(l => l.VarianteId == b).PrecioMostrado);
    }

    [Fact(DisplayName = "025/RF-12: agregar o vaciar desde ResumenMostrado deja Ninguno, borra los precios mostrados y conserva NombreCliente")]
    public void AgregarOVaciar_ReiniciaCierre()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        carrito.Agregar(a, 1, "m1", Inicio);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [IdLinea(carrito, a)] = 50m });

        carrito.Agregar(a, 1, "m2", Inicio.AddMinutes(1));

        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Null(carrito.Lineas.Single().PrecioMostrado);
        Assert.Equal("Ana", carrito.NombreCliente);

        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [IdLinea(carrito, a)] = 50m });
        carrito.Vaciar();

        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Empty(carrito.Lineas);
        Assert.Equal("Ana", carrito.NombreCliente);
    }

    [Fact(DisplayName = "025/RF-12: un Agregar YaAplicado o que excede un tope no reinicia el cierre")]
    public void AgregarSinCambio_NoReiniciaCierre()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        carrito.Agregar(a, CarritoWhatsApp.MaximoPorLinea, "m1", Inicio);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [IdLinea(carrito, a)] = 50m });

        Assert.IsType<ResultadoAgregarCarrito.YaAplicado>(carrito.Agregar(a, 1, "m1", Inicio));
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);

        Assert.IsType<ResultadoAgregarCarrito.ExcedeMaximoPorLinea>(carrito.Agregar(a, 1, "m2", Inicio));
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Assert.Equal(50m, carrito.Lineas.Single().PrecioMostrado);

        for (var i = 1; i < CarritoWhatsApp.MaximoLineas; i++)
            carrito.Agregar(Guid.NewGuid(), 1, $"x{i}", Inicio);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal>());

        Assert.IsType<ResultadoAgregarCarrito.ExcedeMaximoLineas>(carrito.Agregar(Guid.NewGuid(), 1, "z", Inicio));
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-02: ReiniciarCierre conserva NombreCliente y VersionResumen")]
    public void ReiniciarCierre_Conserva()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        carrito.Agregar(a, 1, "m1", Inicio);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [IdLinea(carrito, a)] = 50m });

        carrito.ReiniciarCierre();

        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Equal("Ana", carrito.NombreCliente);
        Assert.Equal(1, carrito.VersionResumen);
        Assert.Null(carrito.Lineas.Single().PrecioMostrado);
    }

    [Fact(DisplayName = "025/RF-13: Quitar elimina la línea de la variante, reordena las demás y no cambia UltimoCambio")]
    public void Quitar_ReordenaYConservaUltimoCambio()
    {
        var carrito = Nuevo();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        carrito.Agregar(a, 1, "m1", Inicio);
        carrito.Agregar(b, 1, "m2", Inicio);
        carrito.Agregar(c, 1, "m3", Inicio.AddMinutes(5));

        carrito.Quitar(IdLinea(carrito, b));

        Assert.Equal(new[] { a, c }, carrito.Lineas.Select(l => l.VarianteId));
        Assert.Equal(new[] { 0, 1 }, carrito.Lineas.Select(l => l.Orden));
        Assert.Equal(Inicio.AddMinutes(5), carrito.UltimoCambio);
    }

    [Fact(DisplayName = "026/RF-19: con dos líneas de la misma variante y otras opciones, MostrarResumen fija el precio de cada una por su id y Quitar sólo quita la línea indicada")]
    public void LineasDeLaMismaVariante_SeTratanPorSuId()
    {
        var carrito = Nuevo();
        var variante = Guid.NewGuid();
        var queso = Guid.NewGuid();
        carrito.Agregar(variante, [], 1, "m1", Inicio);
        carrito.Agregar(variante, [queso], 1, "m2", Inicio);
        var sinOpciones = carrito.Lineas.Single(l => l.OpcionIds.Count == 0);
        var conQueso = carrito.Lineas.Single(l => l.OpcionIds.Count == 1);

        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [sinOpciones.Id] = 100m, [conQueso.Id] = 115m });

        Assert.Equal(100m, sinOpciones.PrecioMostrado);
        Assert.Equal(115m, conQueso.PrecioMostrado);

        carrito.Quitar(sinOpciones.Id);

        var restante = Assert.Single(carrito.Lineas);
        Assert.Equal(conQueso.Id, restante.Id);
        Assert.Equal(0, restante.Orden);
        Assert.Equal(115m, restante.PrecioMostrado);
    }
}
