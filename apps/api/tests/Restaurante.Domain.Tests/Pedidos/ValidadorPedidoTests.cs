using Restaurante.Domain.Pedidos;

namespace Restaurante.Domain.Tests.Pedidos;

public class ValidadorPedidoTests
{
    private static readonly Guid PizzaChica = Guid.NewGuid();
    private static readonly Guid PizzaGrande = Guid.NewGuid();
    private static readonly Guid OpQueso = Guid.NewGuid();
    private static readonly Guid OpTocino = Guid.NewGuid();
    private static readonly Guid OpMasaDelgada = Guid.NewGuid();
    private static readonly Guid OpMasaGruesa = Guid.NewGuid();
    private static readonly Guid OpAjeno = Guid.NewGuid();

    private static MenuOfrecido Menu()
    {
        var extras = new GrupoOfrecido(Guid.NewGuid(), "Extras", 0, 1, new[]
        {
            new OpcionOfrecida(OpQueso, "Extras", "Queso", 10m),
            new OpcionOfrecida(OpTocino, "Extras", "Tocino", 15m),
        });
        var masa = new GrupoOfrecido(Guid.NewGuid(), "Masa", 1, 1, new[]
        {
            new OpcionOfrecida(OpMasaDelgada, "Masa", "Delgada", 0m),
            new OpcionOfrecida(OpMasaGruesa, "Masa", "Gruesa", 5m),
        });
        var platillo = Guid.NewGuid();
        var chica = new VarianteOfrecida(PizzaChica, platillo, "Pizza", "Chica", true, 90m, new[] { extras });
        var grande = new VarianteOfrecida(PizzaGrande, platillo, "Pizza", "Grande", true, 120m, new[] { extras, masa });
        return new MenuOfrecido(new Dictionary<Guid, VarianteOfrecida>
        {
            [PizzaChica] = chica,
            [PizzaGrande] = grande,
        });
    }

    private static LineaSolicitada Linea(Guid variante, Guid[] opciones, int cantidad, decimal visto) =>
        new(variante, opciones, cantidad, visto);

    [Fact(DisplayName = "015/RF-04: calcula el precio con extras y el total")]
    public void Validar_CalculaPrecioConExtrasYTotal()
    {
        var r = ValidadorPedido.Validar(Menu(), new[]
        {
            Linea(PizzaGrande, new[] { OpMasaDelgada, OpQueso }, 2, 130m),
        });

        Assert.Empty(r.Cambios);
        var linea = Assert.Single(r.Lineas);
        Assert.Equal(130m, linea.PrecioUnitario);
        Assert.Equal(2, linea.Cantidad);
        Assert.Equal(2, linea.Opciones.Count);
        Assert.Equal(260m, r.Total);
    }

    [Fact(DisplayName = "015/RF-04: el total suma sólo las líneas no quitadas")]
    public void Validar_TotalIgnoraLineasQuitadas()
    {
        var r = ValidadorPedido.Validar(Menu(), new[]
        {
            Linea(PizzaChica, Array.Empty<Guid>(), 1, 90m),
            Linea(Guid.NewGuid(), Array.Empty<Guid>(), 5, 10m),
            Linea(PizzaChica, new[] { OpTocino }, 3, 105m),
        });

        Assert.Equal(2, r.Lineas.Count);
        Assert.Equal(90m + 105m * 3, r.Total);
    }

    [Fact(DisplayName = "015/RF-04: un grupo repetido en la variante cuenta una sola vez")]
    public void Validar_GrupoRepetidoEnLaVarianteCuentaUnaVez()
    {
        var menu = Menu();
        var original = menu.Variantes[PizzaChica];
        var duplicada = original with { Grupos = new[] { original.Grupos[0], original.Grupos[0] } };
        var conDuplicado = new MenuOfrecido(new Dictionary<Guid, VarianteOfrecida> { [PizzaChica] = duplicada });

        var r = ValidadorPedido.Validar(conDuplicado, new[] { Linea(PizzaChica, new[] { OpQueso }, 1, 100m) });

        Assert.Empty(r.Cambios);
        Assert.Single(r.Lineas);
        Assert.Equal(100m, r.Total);
    }

    public static TheoryData<string, LineaSolicitada, string, decimal?, decimal?> Casos => new()
    {
        { "variante ausente", Linea(Guid.NewGuid(), Array.Empty<Guid>(), 1, 90m), "quitada", null, null },
        { "opción de otro grupo", Linea(PizzaChica, new[] { OpMasaGruesa }, 1, 95m), "quitada", null, null },
        { "opción ajena al menú", Linea(PizzaChica, new[] { OpAjeno }, 1, 90m), "quitada", null, null },
        { "obligatorio sin elegir", Linea(PizzaGrande, new[] { OpQueso }, 1, 130m), "quitada", null, null },
        { "máximo superado", Linea(PizzaChica, new[] { OpQueso, OpTocino }, 1, 115m), "quitada", null, null },
        { "opción repetida", Linea(PizzaGrande, new[] { OpMasaDelgada, OpMasaDelgada }, 1, 120m), "quitada", null, null },
        { "precio distinto", Linea(PizzaChica, new[] { OpQueso }, 1, 95m), "precio", 95m, 100m },
    };

    [Theory(DisplayName = "015/RF-10: detecta líneas quitadas y precios cambiados")]
    [MemberData(nameof(Casos))]
    public void Validar_DetectaCambios(string _, LineaSolicitada linea, string tipo, decimal? anterior, decimal? nuevo)
    {
        var r = ValidadorPedido.Validar(Menu(), new[] { linea });

        var cambio = Assert.Single(r.Cambios);
        Assert.Equal(0, cambio.Indice);
        Assert.Equal(tipo, cambio.Tipo);
        Assert.Equal(anterior, cambio.PrecioAnterior);
        Assert.Equal(nuevo, cambio.PrecioNuevo);
        if (tipo == "quitada")
        {
            Assert.Empty(r.Lineas);
            Assert.Equal(0m, r.Total);
        }
        else
        {
            Assert.Single(r.Lineas);
            Assert.Equal(100m, r.Total);
        }
    }

    [Fact(DisplayName = "015/RF-10: el índice del cambio es el de la línea solicitada")]
    public void Validar_IndiceCorrespondeALaLineaSolicitada()
    {
        var r = ValidadorPedido.Validar(Menu(), new[]
        {
            Linea(PizzaChica, Array.Empty<Guid>(), 1, 90m),
            Linea(Guid.NewGuid(), Array.Empty<Guid>(), 1, 10m),
            Linea(PizzaChica, Array.Empty<Guid>(), 1, 80m),
        });

        Assert.Collection(r.Cambios,
            c => { Assert.Equal(1, c.Indice); Assert.Equal("quitada", c.Tipo); },
            c => { Assert.Equal(2, c.Indice); Assert.Equal("precio", c.Tipo); Assert.Equal(80m, c.PrecioAnterior); Assert.Equal(90m, c.PrecioNuevo); });
    }

    [Fact(DisplayName = "015/RNF-01: una variante que no está en el menú de la sucursal se quita")]
    public void Validar_VarianteDeOtroMenuSeQuita()
    {
        var ajena = Guid.NewGuid(); // p. ej. "Foco" 4, de otro restaurante
        var r = ValidadorPedido.Validar(Menu(), new[] { Linea(ajena, Array.Empty<Guid>(), 1, 4m) });

        Assert.Empty(r.Lineas);
        var cambio = Assert.Single(r.Cambios);
        Assert.Equal("quitada", cambio.Tipo);
        Assert.Equal(0m, r.Total);
    }
}
