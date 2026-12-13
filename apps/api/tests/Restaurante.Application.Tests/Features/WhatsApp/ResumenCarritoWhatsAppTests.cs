using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class ResumenCarritoWhatsAppTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid SucursalId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private int _mensaje;

    public ResumenCarritoWhatsAppTests()
    {
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
    }

    private Platillo Platillo(string nombre)
    {
        var platillo = Domain.Menu.Platillo.Crear(
            RestauranteId, Guid.NewGuid(), new DatosPlatillo(nombre, null, "desc", 1, ["sal"]), Ahora);
        _platillos.Platillos.Add(platillo);
        return platillo;
    }

    private Variante Variante(Platillo platillo, string nombre, decimal precio, bool activa = true)
    {
        var variante = Domain.Menu.Variante.Crear(RestauranteId, platillo.Id, new DatosVariante(nombre, precio, null), Ahora);
        if (!activa)
        {
            variante.Desactivar();
        }

        _variantes.Variantes.Add(variante);
        return variante;
    }

    private static VarianteWhatsApp EnMenu(Variante v, decimal? precio = null) =>
        new(v.Id, v.Nombre, precio ?? v.Precio, true);

    private static VistaMenuWhatsApp Menu(params (Platillo Platillo, VarianteWhatsApp[] Variantes)[] platillos) =>
        new([new CategoriaWhatsApp(Guid.NewGuid(), "Cat", null, platillos.Select(p => new PlatilloWhatsApp(
            p.Platillo.Id, p.Platillo.CategoriaId, p.Platillo.Nombre, null, null, [], p.Variantes)).ToList())]);

    private CarritoWhatsApp Carrito(params (Variante Variante, int Cantidad)[] lineas)
    {
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, "+525511111111", Ahora);
        foreach (var (variante, cantidad) in lineas)
        {
            carrito.Agregar(variante.Id, cantidad, $"m{_mensaje++}", Ahora);
        }

        return carrito;
    }

    private ResumenCarritoWhatsApp Resumen() => new(_platillos, _variantes);

    private Task<VistaCarrito> CalcularAsync(CarritoWhatsApp carrito, VistaMenuWhatsApp menu) =>
        Resumen().CalcularAsync(carrito, menu, CancellationToken.None);

    [Fact(DisplayName = "024/RF-13: el resumen lista «2x Pozole (Grande) · $240.00» y «Total: $270.00» con el formato exacto")]
    public async Task ResumenFormatoExacto()
    {
        var pozole = Platillo("Pozole");
        var grande = Variante(pozole, "Grande", 120m);
        Variante(pozole, "Chico", 90m);
        var agua = Platillo("Agua");
        var unica = Variante(agua, "Regular", 30m);
        var menu = Menu((pozole, [EnMenu(grande)]), (agua, [EnMenu(unica)]));

        var vista = await CalcularAsync(Carrito((grande, 2), (unica, 1)), menu);

        Assert.Equal(3, vista.Articulos);
        Assert.Equal(270m, vista.Total);
        Assert.Equal(
            "🛒 Tu carrito:\n2x Pozole (Grande) · $240.00\n1x Agua · $30.00\nTotal: $270.00",
            TextosBotWhatsApp.Resumen(vista));
    }

    [Fact(DisplayName = "024/RF-14: un precio cambiado se refleja en el subtotal; una variante agotada sale «· ya no disponible» y no suma al total ni a los artículos")]
    public async Task PreciosActualesYNoDisponible()
    {
        var pozole = Platillo("Pozole");
        var grande = Variante(pozole, "Grande", 120m);
        var chico = Variante(pozole, "Chico", 90m);
        var carrito = Carrito((grande, 2), (chico, 3));
        var menu = Menu((pozole, [EnMenu(grande, 150m)]));

        var vista = await CalcularAsync(carrito, menu);

        Assert.Equal(300m, vista.Total);
        Assert.Equal(2, vista.Articulos);
        Assert.Equal(300m, vista.Lineas[0].Subtotal);
        Assert.Null(vista.Lineas[1].Subtotal);
        Assert.Equal(
            "🛒 Tu carrito:\n2x Pozole (Grande) · $300.00\n3x Pozole (Chico) · ya no disponible\nTotal: $300.00",
            TextosBotWhatsApp.Resumen(vista));
    }

    [Fact(DisplayName = "024/RF-10: sin paréntesis si el platillo tiene una sola variante activa; con paréntesis si tiene dos aunque una esté agotada")]
    public async Task ParentesisSegunVariantesActivas()
    {
        var sola = Platillo("Flan");
        var normal = Variante(sola, "Normal", 40m);
        Variante(sola, "Vieja", 30m, activa: false);
        var dos = Platillo("Taco");
        var pastor = Variante(dos, "Pastor", 20m);
        Variante(dos, "Bistec", 25m); // agotada: no está en el menú

        var menu = Menu((sola, [EnMenu(normal)]), (dos, [EnMenu(pastor)]));

        Assert.Equal("Flan", await Resumen().NombreLineaAsync(normal.Id, CancellationToken.None));
        Assert.Equal("Taco (Pastor)", await Resumen().NombreLineaAsync(pastor.Id, CancellationToken.None));
        var vista = await CalcularAsync(Carrito((normal, 1), (pastor, 1)), menu);
        Assert.Equal(["Flan", "Taco (Pastor)"], vista.Lineas.Select(l => l.Descripcion));
    }

    [Fact(DisplayName = "024/RF-10: una variante inexistente en el catálogo se omite del resumen")]
    public async Task VarianteInexistenteSeOmite()
    {
        var flan = Platillo("Flan");
        var normal = Variante(flan, "Normal", 40m);
        var carrito = Carrito((normal, 1));
        normal.Eliminar(Ahora);

        var vista = await CalcularAsync(carrito, Menu((flan, [])));

        Assert.Empty(vista.Lineas);
        Assert.Equal(0, vista.Articulos);
        Assert.Equal(0m, vista.Total);
    }

    [Fact(DisplayName = "024/RF-10: «1 artículo» y «3 artículos»")]
    public void Articulos()
    {
        Assert.Equal("1 artículo", TextosBotWhatsApp.Articulos(1));
        Assert.Equal("3 artículos", TextosBotWhatsApp.Articulos(3));
    }

    [Fact(DisplayName = "024/RF-10: la confirmación dice «2x Pozole (Grande) agregado. Tu carrito: 3 artículos · $270.00»")]
    public void Confirmacion()
    {
        var vista = new VistaCarrito([], 3, 270m);

        Assert.Equal(
            "2x Pozole (Grande) agregado. Tu carrito: 3 artículos · $270.00",
            TextosBotWhatsApp.Confirmacion(2, "Pozole (Grande)", vista));
    }

    [Fact(DisplayName = "024/RF-18: el recordatorio dice «Tienes 3 artículos en tu carrito ($270.00).»")]
    public void Recordatorio()
    {
        Assert.Equal(
            "Tienes 3 artículos en tu carrito ($270.00).",
            TextosBotWhatsApp.Recordatorio(new VistaCarrito([], 3, 270m)));
    }
}
