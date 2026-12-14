using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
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
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly ConstructorMenuOfrecido _constructor;
    private readonly Categoria _categoria;
    private int _mensaje;

    public ResumenCarritoWhatsAppTests()
    {
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
        var categorias = new CategoriaRepositoryEnMemoria(_restaurante);
        _opciones = new(_restaurante);
        _grupos = new(_restaurante, _platillos, _variantes, _opciones);
        var disponibilidad = new DisponibilidadRepositoryEnMemoria(
            categorias, _platillos, _variantes, _restaurante, new ContextoSucursalFalso(SucursalId));
        _constructor = new ConstructorMenuOfrecido(disponibilidad, _grupos, _opciones);
        _categoria = Categoria.Crear(RestauranteId, new DatosCategoria("Antojitos", null, 1), Ahora);
        categorias.Categorias.Add(_categoria);
    }

    private GrupoModificadores Grupo(
        Platillo platillo, string nombre, int min, int max, params (string Nombre, decimal Extra)[] opciones)
    {
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores(nombre, min, max), Ahora);
        _grupos.Agregar(grupo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, platillo.Id, Ahora));
        var orden = 1;
        foreach (var (n, extra) in opciones)
        {
            _opciones.Agregar(OpcionModificador.Crear(RestauranteId, grupo.Id, new DatosOpcionModificador(n, extra, orden++), Ahora));
        }

        return grupo;
    }

    private Guid IdOpcion(GrupoModificadores g, string nombre) =>
        _opciones.ListarActivasDeGruposAsync([g.Id], CancellationToken.None).Result.Single(o => o.Nombre == nombre).Id;

    private CarritoWhatsApp CarritoConOpciones(Variante variante, int cantidad, params Guid[] opcionIds)
    {
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, "+525511111111", Ahora);
        carrito.Agregar(variante.Id, opcionIds, cantidad, $"m{_mensaje++}", Ahora);
        return carrito;
    }

    private Platillo Platillo(string nombre)
    {
        var platillo = Domain.Menu.Platillo.Crear(
            RestauranteId, _categoria.Id, new DatosPlatillo(nombre, null, "desc", 1, ["sal"]), Ahora);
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
        new(v.Id, v.Nombre, precio ?? v.Precio);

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

    private ResumenCarritoWhatsApp Resumen() => new(_platillos, _variantes, _constructor);

    [Fact(DisplayName = "026/RF-16: el subtotal es (precio de la variante + extras) × cantidad con los precios actuales")]
    public async Task SubtotalConExtras()
    {
        var tacos = Platillo("Tacos");
        var orden = Variante(tacos, "Orden", 100m);
        var relleno = Grupo(tacos, "Relleno", 1, 1, ("Tinga", 0m), ("Queso extra", 15m));
        var carrito = CarritoConOpciones(orden, 2, IdOpcion(relleno, "Tinga"), IdOpcion(relleno, "Queso extra"));
        var menu = Menu((tacos, [EnMenu(orden, 110m)]));

        // el grupo es Elige 1: con dos opciones la línea ya no vale; con una sí
        var uno = CarritoConOpciones(orden, 2, IdOpcion(relleno, "Queso extra"));
        var vista = await CalcularAsync(uno, menu);

        Assert.Equal(250m, vista.Lineas.Single().Subtotal);
        Assert.Equal(250m, vista.Total);
        Assert.Equal(2, vista.Articulos);
        Assert.Null((await CalcularAsync(carrito, menu)).Lineas.Single().Subtotal);
    }

    [Fact(DisplayName = "026/RF-17: el resumen escribe \"\\n   + Tinga\\n   + Queso extra\" bajo la línea, en orden de grupos y opciones")]
    public async Task RenglonesDeOpciones()
    {
        var tacos = Platillo("Tacos");
        var orden = Variante(tacos, "Orden", 100m);
        var relleno = Grupo(tacos, "Relleno", 1, 1, ("Tinga", 0m));
        var extras = Grupo(tacos, "Extras", 0, 2, ("Queso extra", 15m));
        var carrito = CarritoConOpciones(orden, 1, IdOpcion(relleno, "Tinga"), IdOpcion(extras, "Queso extra"));

        var vista = await CalcularAsync(carrito, Menu((tacos, [EnMenu(orden)])));

        Assert.Equal(["Tinga", "Queso extra"], vista.Lineas.Single().Opciones);
        Assert.Equal(
            "🛒 Tu carrito:\n1x Tacos · $115.00\n   + Tinga\n   + Queso extra\nTotal: $115.00",
            TextosBotWhatsApp.Resumen(vista));
    }

    [Fact(DisplayName = "026/RF-18: una línea con una opción que ya no se ofrece o que ya no cumple el mínimo es \"ya no disponible\" y no suma")]
    public async Task LineaConOpcionesInvalidasNoDisponible()
    {
        var tacos = Platillo("Tacos");
        var orden = Variante(tacos, "Orden", 100m);
        var relleno = Grupo(tacos, "Relleno", 1, 1, ("Tinga", 0m), ("Pastor", 0m));
        var agua = Platillo("Agua");
        var regular = Variante(agua, "Regular", 30m);
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, "+525511111111", Ahora);
        carrito.Agregar(orden.Id, [IdOpcion(relleno, "Tinga")], 1, "a", Ahora);
        carrito.Agregar(regular.Id, 1, "b", Ahora);
        var activas = await _opciones.ListarActivasDeGruposAsync([relleno.Id], CancellationToken.None);
        activas.Single(o => o.Nombre == "Tinga").Desactivar();
        var menu = Menu((tacos, [EnMenu(orden)]), (agua, [EnMenu(regular)]));

        var vista = await CalcularAsync(carrito, menu);

        Assert.Null(vista.Lineas[0].Subtotal);
        Assert.Equal(30m, vista.Total);
        Assert.Equal(1, vista.Articulos);
        Assert.Equal(
            "🛒 Tu carrito:\n1x Tacos · ya no disponible\n1x Agua · $30.00\nTotal: $30.00",
            TextosBotWhatsApp.Resumen(vista));
    }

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
