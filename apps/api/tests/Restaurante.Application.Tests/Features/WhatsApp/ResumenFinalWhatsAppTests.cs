using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class ResumenFinalWhatsAppTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid SucursalId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const string UrlAviso = "https://x/r/resto-a/aviso-de-privacidad";

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly Categoria _categoria;
    private readonly Variante _regular;
    private readonly Variante _grande;
    private readonly Variante _agua;
    private readonly Platillo _platilloAgua;
    private int _mensaje;

    public ResumenFinalWhatsAppTests()
    {
        _categorias = new(_restaurante);
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
        _opciones = new(_restaurante);
        _grupos = new(_restaurante, _platillos, _variantes, _opciones);
        _disponibilidad = new(_categorias, _platillos, _variantes, _restaurante, new ContextoSucursalFalso(SucursalId));

        _categoria = Categoria.Crear(RestauranteId, new DatosCategoria("Platos", null, 1), Ahora);
        _categorias.Categorias.Add(_categoria);
        var pozole = NuevoPlatillo("Pozole", 1);
        _regular = NuevaVariante(pozole, "Regular", 95m);
        _grande = NuevaVariante(pozole, "Grande", 120m);
        _platilloAgua = NuevoPlatillo("Agua", 2);
        _agua = NuevaVariante(_platilloAgua, "Regular", 30m);
    }

    private Platillo NuevoPlatillo(string nombre, int orden)
    {
        var platillo = Platillo.Crear(RestauranteId, _categoria.Id, new DatosPlatillo(nombre, null, null, orden, []), Ahora);
        _platillos.Platillos.Add(platillo);
        return platillo;
    }

    private Variante NuevaVariante(Platillo platillo, string nombre, decimal precio)
    {
        var variante = Variante.Crear(RestauranteId, platillo.Id, new DatosVariante(nombre, precio, null), Ahora);
        _variantes.Variantes.Add(variante);
        return variante;
    }

    private ResumenFinalWhatsApp Resumen() =>
        new(new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones), new ResumenCarritoWhatsApp(_platillos, _variantes, new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones)));

    private CarritoWhatsApp Carrito(params (Variante Variante, int Cantidad)[] lineas)
    {
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, "+525511111111", Ahora);
        foreach (var (variante, cantidad) in lineas)
        {
            carrito.Agregar(variante.Id, cantidad, $"m{_mensaje++}", Ahora);
        }

        return carrito;
    }

    private static Pedido PedidoCon(int numero, params (string Platillo, string Variante, decimal Precio, int Cantidad)[] lineas)
    {
        var validadas = lineas.Select(l => new LineaValidada(
            new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), l.Platillo, l.Variante, true, l.Precio, []),
            [], l.Cantidad, l.Precio)).ToList();
        return Pedido.Crear(RestauranteId, SucursalId, numero, new DateOnly(2030, 1, 1), CanalPedido.WhatsAppBot,
            "Ana", "+525511111111", validadas, Guid.NewGuid(), Ahora);
    }

    [Fact(DisplayName = "025/RF-05: el resumen final es exactamente «🧾 Tu pedido en Centro:\\n2x Pozole (Grande) · $240.00\\n1x Agua · $30.00\\nTotal: $270.00\\nIVA incluido: $37.24\\nPago al recoger en caja.\\nA nombre de: Ana\\nAl confirmar aceptas nuestro Aviso de Privacidad: …»")]
    public async Task ResumenFinalExacto()
    {
        var calculado = await Resumen().CalcularAsync(Carrito((_grande, 2), (_agua, 1)), CancellationToken.None);

        var texto = TextosBotWhatsApp.ResumenFinal("Centro", calculado.Vista, "Ana", UrlAviso);

        Assert.Equal(
            "🧾 Tu pedido en Centro:\n2x Pozole (Grande) · $240.00\n1x Agua · $30.00\nTotal: $270.00\nIVA incluido: $37.24\n" +
            "Pago al recoger en caja.\nA nombre de: Ana\nAl confirmar aceptas nuestro Aviso de Privacidad: https://x/r/resto-a/aviso-de-privacidad",
            texto);
    }

    [Fact(DisplayName = "025/RF-05: un resumen de 20 líneas de 60 caracteres se arma completo (más de 1024 caracteres)")]
    public void ResumenLargoCompleto()
    {
        var nombre = new string('p', 60);
        var lineas = Enumerable.Range(0, 20).Select(_ => new LineaVista(Guid.NewGuid(), nombre, 1, 10m, [])).ToList();
        var vista = new VistaCarrito(lineas, 20, 200m);

        var texto = TextosBotWhatsApp.ResumenFinal("Centro", vista, "Ana", UrlAviso);

        Assert.True(texto.Length > 1024);
        Assert.Equal(20, texto.Split('\n').Count(l => l.StartsWith("1x " + nombre, StringComparison.Ordinal)));
        Assert.EndsWith(UrlAviso, texto);
    }

    [Fact(DisplayName = "025/RF-06: CalcularAsync usa el precio actual del menú ofrecido y deja fuera del total la línea agotada, que sale en NoDisponibles")]
    public async Task CalcularUsaPrecioActualYSeparaAgotada()
    {
        var carrito = Carrito((_grande, 2), (_agua, 1));
        // Se mostró Grande a $100.00 y el agua a $30.00; ahora Grande cuesta $120.00 y el agua se desactivó.
        var lineaGrande = carrito.Lineas.Single(l => l.VarianteId == _grande.Id);
        var lineaAgua = carrito.Lineas.Single(l => l.VarianteId == _agua.Id);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [lineaGrande.Id] = 100m, [lineaAgua.Id] = 30m });
        _platilloAgua.Desactivar();

        var calculado = await Resumen().CalcularAsync(carrito, CancellationToken.None);

        Assert.Equal([lineaAgua.Id], calculado.NoDisponibles);
        var linea = Assert.Single(calculado.Vista.Lineas);
        Assert.Equal(("Pozole (Grande)", 2, 240m), (linea.Descripcion, linea.Cantidad, linea.Subtotal));
        Assert.Empty(linea.Opciones);
        Assert.Equal(240m, calculado.Vista.Total);
        Assert.Equal(2, calculado.Vista.Articulos);
        Assert.Equal(120m, calculado.Precios[lineaGrande.Id]);
        Assert.False(calculado.Precios.ContainsKey(lineaAgua.Id));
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

    private CarritoWhatsApp CarritoConLinea(Variante variante, int cantidad, params Guid[] opcionIds)
    {
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, "+525511111111", Ahora);
        carrito.Agregar(variante.Id, opcionIds, cantidad, $"m{_mensaje++}", Ahora);
        return carrito;
    }

    [Fact(DisplayName = "026/RF-16: el resumen final cobra los extras y PrecioMostrado de la línea los incluye")]
    public async Task ResumenFinalCobraExtras()
    {
        var platillo = NuevoPlatillo("Tacos", 3);
        var orden = NuevaVariante(platillo, "Regular", 100m);
        var relleno = Grupo(platillo, "Relleno", 1, 1, ("Tinga", 0m));
        var extras = Grupo(platillo, "Extras", 0, 2, ("Queso extra", 15m), ("Guacamole", 10m));
        var carrito = CarritoConLinea(
            orden, 2, IdOpcion(relleno, "Tinga"), IdOpcion(extras, "Queso extra"), IdOpcion(extras, "Guacamole"));

        var calculado = await Resumen().CalcularAsync(carrito, CancellationToken.None);

        var linea = Assert.Single(calculado.Vista.Lineas);
        Assert.Equal(250m, linea.Subtotal);
        Assert.Equal(250m, calculado.Vista.Total);
        Assert.Equal(2, calculado.Vista.Articulos);
        var idLinea = carrito.Lineas.Single().Id;
        Assert.Equal(125m, calculado.Precios[idLinea]);

        carrito.MostrarResumen("Ana", calculado.Precios);

        Assert.Equal(125m, carrito.Lineas.Single().PrecioMostrado);
    }

    [Fact(DisplayName = "026/RF-17: resumen final y ticket muestran las opciones en renglones \"   + \"")]
    public async Task ResumenFinalYTicketMuestranOpciones()
    {
        var platillo = NuevoPlatillo("Tacos", 3);
        var orden = NuevaVariante(platillo, "Regular", 100m);
        var relleno = Grupo(platillo, "Relleno", 1, 1, ("Tinga", 0m));
        var extras = Grupo(platillo, "Extras", 0, 2, ("Queso extra", 15m));
        var carrito = CarritoConLinea(orden, 1, IdOpcion(relleno, "Tinga"), IdOpcion(extras, "Queso extra"));

        var calculado = await Resumen().CalcularAsync(carrito, CancellationToken.None);

        Assert.Equal(["Tinga", "Queso extra"], calculado.Vista.Lineas.Single().Opciones);
        Assert.Equal(
            "🧾 Tu pedido en Centro:\n1x Tacos · $115.00\n   + Tinga\n   + Queso extra\nTotal: $115.00\nIVA incluido: $15.86\n" +
            "Pago al recoger en caja.\nA nombre de: Ana\nAl confirmar aceptas nuestro Aviso de Privacidad: https://x/r/resto-a/aviso-de-privacidad",
            TextosBotWhatsApp.ResumenFinal("Centro", calculado.Vista, "Ana", UrlAviso));

        var variante = new VarianteOfrecida(orden.Id, platillo.Id, "Tacos", "Regular", false, 100m, []);
        var elegidas = new[]
        {
            new OpcionOfrecida(Guid.NewGuid(), "Relleno", "Tinga", 0m),
            new OpcionOfrecida(Guid.NewGuid(), "Extras", "Queso extra", 15m),
        };
        var pedido = Pedido.Crear(RestauranteId, SucursalId, 3, new DateOnly(2030, 1, 1), CanalPedido.WhatsAppBot,
            "Ana", "+525511111111", [new LineaValidada(variante, elegidas, 1, 115m)], Guid.NewGuid(), Ahora);

        Assert.Equal("1x Tacos · $115.00\n   + Tinga\n   + Queso extra", TextosBotWhatsApp.LineaTicket(pedido.Lineas.Single()));
        Assert.Contains(
            "\n1x Tacos · $115.00\n   + Tinga\n   + Queso extra\nTotal: $115.00\n", TextosBotWhatsApp.Ticket(pedido));
    }

    [Fact(DisplayName = "026/RF-18: una línea cuya opción ya no se ofrece sale en NoDisponibles y la otra línea de la misma variante se queda")]
    public async Task OpcionRetiradaQuitaSoloEsaLinea()
    {
        var platillo = NuevoPlatillo("Tacos", 3);
        var orden = NuevaVariante(platillo, "Regular", 100m);
        var extras = Grupo(platillo, "Extras", 0, 2, ("Queso extra", 15m));
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, "+525511111111", Ahora);
        carrito.Agregar(orden.Id, [], 1, "a", Ahora);
        carrito.Agregar(orden.Id, [IdOpcion(extras, "Queso extra")], 1, "b", Ahora);
        var conQueso = carrito.Lineas.Single(l => l.OpcionIds.Count == 1);
        var activas = await _opciones.ListarActivasDeGruposAsync([extras.Id], CancellationToken.None);
        activas.Single().Desactivar();

        var calculado = await Resumen().CalcularAsync(carrito, CancellationToken.None);

        Assert.Equal([conQueso.Id], calculado.NoDisponibles);
        var linea = Assert.Single(calculado.Vista.Lineas);
        Assert.Equal(100m, linea.Subtotal);
        Assert.Equal(100m, Assert.Single(calculado.Precios).Value);
    }

    [Fact(DisplayName = "025/RF-06: el IVA de $100.00 es $13.79")]
    public void IvaDeCien()
    {
        var texto = TextosBotWhatsApp.ResumenFinal("Centro", new VistaCarrito([new LineaVista(Guid.NewGuid(), "Agua", 1, 100m, [])], 1, 100m), "Ana", UrlAviso);

        Assert.Contains("\nIVA incluido: $13.79\n", texto);
    }

    [Fact(DisplayName = "025/RF-08: el ticket de un pedido con número 7 es exactamente «✅ Pedido #7 confirmado\\nA nombre de: Ana\\n…\\nTe avisaremos por aquí cuando esté listo para recoger.»")]
    public void TicketExacto()
    {
        var pedido = PedidoCon(7, ("Pozole", "Grande", 120m, 2), ("Agua", "Regular", 30m, 1));

        Assert.Equal(
            "✅ Pedido #7 confirmado\nA nombre de: Ana\n2x Pozole (Grande) · $240.00\n1x Agua · $30.00\nTotal: $270.00\n" +
            "IVA incluido: $37.24\nPago al recoger en caja.\nTe avisaremos por aquí cuando esté listo para recoger.",
            TextosBotWhatsApp.Ticket(pedido));
    }

    [Fact(DisplayName = "025/RF-08: una línea del ticket con variante Regular o vacía sale sin paréntesis")]
    public void LineaTicketSinVarianteRegular()
    {
        var pedido = PedidoCon(7, ("Agua", "Regular", 30m, 1), ("Jugo", "", 20m, 2), ("Taco", "Chico", 10m, 1));

        Assert.Equal("1x Agua · $30.00", TextosBotWhatsApp.LineaTicket(pedido.Lineas[0]));
        Assert.Equal("2x Jugo · $40.00", TextosBotWhatsApp.LineaTicket(pedido.Lineas[1]));
        Assert.Equal("1x Taco (Chico) · $10.00", TextosBotWhatsApp.LineaTicket(pedido.Lineas[2]));
    }

    [Fact(DisplayName = "025/RF-13: los textos de cambio dicen «Pozole (Grande): ya no está disponible, lo quitamos.» y «Agua: ahora $35.00 (antes $30.00).»")]
    public void TextosDeCambio()
    {
        Assert.Equal("Pozole (Grande): ya no está disponible, lo quitamos.", TextosBotWhatsApp.CambioQuitado("Pozole (Grande)"));
        Assert.Equal("Agua: ahora $35.00 (antes $30.00).", TextosBotWhatsApp.CambioPrecio("Agua", 35m, 30m));
    }

    [Fact(DisplayName = "025/RF-13: TuPedidoCambio lista los cambios y, con vacio, termina en «\\n\\nTu carrito quedó vacío.»")]
    public void TuPedidoCambioTextos()
    {
        string[] cambios = ["A: ya no está disponible, lo quitamos.", "B: ahora $35.00 (antes $30.00)."];

        Assert.Equal(
            "Tu pedido cambió:\nA: ya no está disponible, lo quitamos.\nB: ahora $35.00 (antes $30.00).",
            TextosBotWhatsApp.TuPedidoCambio(cambios, vacio: false));
        Assert.Equal(
            "Tu pedido cambió:\nA: ya no está disponible, lo quitamos.\nB: ahora $35.00 (antes $30.00).\n\nTu carrito quedó vacío.",
            TextosBotWhatsApp.TuPedidoCambio(cambios, vacio: true));
    }

    [Fact(DisplayName = "025/RF-02: BotonUsarNombre con un nombre de 30 caracteres no pasa de 20")]
    public void BotonUsarNombreRecortado()
    {
        Assert.True(TextosBotWhatsApp.BotonUsarNombre(new string('a', 30)).Length <= TextoWhatsApp.LimiteTituloBoton);
        Assert.Equal("Usar Ana", TextosBotWhatsApp.BotonUsarNombre("Ana"));
    }

    [Fact(DisplayName = "025/RF-02: los textos de petición del nombre, invalidez y quitados son los de la spec")]
    public void TextosDeNombre()
    {
        Assert.Equal("Para identificar tu pedido al recogerlo, por favor escribe tu nombre.", TextosBotWhatsApp.PeticionNombre);
        Assert.Equal("Escribe tu nombre con letras, de 3 a 80 caracteres.", TextosBotWhatsApp.NombreInvalido);
        Assert.Equal(
            "Quitamos de tu carrito lo que ya no está disponible: Agua, Pozole.\n\nPara identificar tu pedido al recogerlo, por favor escribe tu nombre.",
            TextosBotWhatsApp.Quitamos(["Agua", "Pozole"]));
        Assert.Equal("Confirmar pedido", TextosBotWhatsApp.BotonConfirmar);
        Assert.Equal("Ese resumen ya no está vigente.", TextosBotWhatsApp.NoVigente);
        Assert.Equal("Por ahora no podemos recibir pedidos por WhatsApp. Escríbenos más tarde.", TextosBotWhatsApp.SinAviso);
        Assert.Equal("Ya hiciste varios pedidos en la última hora. Si necesitas algo más, llama a la sucursal.", TextosBotWhatsApp.Limite);
        Assert.Equal("Tu carrito quedó vacío.", TextosBotWhatsApp.CarritoQuedoVacio);
    }
}
