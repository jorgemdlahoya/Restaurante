using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

public class BotCarritoWhatsAppTests
{
    private const string Telefono = "+525512345678";
    private static readonly Guid RestauranteId = Guid.NewGuid();
    private static readonly Guid SucursalId = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _contexto = new(RestauranteId);
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly CarritosWhatsAppEnMemoria _carritos = new();
    private readonly MensajeroWhatsAppEspia _mensajero = new();
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly BotCarritoWhatsApp _bot;
    private readonly ConversacionWhatsApp _conversacion = ConversacionWhatsApp.Iniciar(RestauranteId, SucursalId, Telefono, Ahora);
    private int _mensajes;

    public BotCarritoWhatsAppTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _bot = new BotCarritoWhatsApp(_carritos, new ResumenCarritoWhatsApp(_platillos, _variantes), _mensajero, _reloj);
    }

    private (Platillo Platillo, Variante[] Variantes) Crear(string nombre, params (string Variante, decimal Precio)[] variantes)
    {
        var platillo = Platillo.Crear(RestauranteId, Guid.NewGuid(), new DatosPlatillo(nombre, null, "desc", 1, ["sal"]), Ahora);
        _platillos.Platillos.Add(platillo);
        var creadas = variantes.Select(v => Variante.Crear(RestauranteId, platillo.Id, new DatosVariante(v.Variante, v.Precio, null), Ahora)).ToArray();
        _variantes.Variantes.AddRange(creadas);
        return (platillo, creadas);
    }

    private static VistaMenuWhatsApp Menu(params PlatilloWhatsApp[] platillos) =>
        new([new CategoriaWhatsApp(Guid.NewGuid(), "Cat", null, platillos)]);

    private static PlatilloWhatsApp EnMenu(
        Platillo p, IEnumerable<Variante> variantes, Func<Variante, bool>? pedible = null, bool exigeGrupo = false) =>
        new(p.Id, p.CategoriaId, p.Nombre, null, null, [],
            variantes.Select(v => new VarianteWhatsApp(v.Id, v.Nombre, v.Precio, pedible?.Invoke(v) ?? true)).ToList(), exigeGrupo);

    private MensajeEntranteWhatsApp Mensaje() =>
        MensajeEntranteWhatsApp.Crear(
            RestauranteId, SucursalId, $"wamid.{_mensajes++}", Telefono, Ahora, TipoMensajeEntrante.RespuestaBoton, null, "x", Ahora);

    private MensajeSalienteWhatsApp Ultimo => _mensajero.Mensajes[^1];

    private static MensajeSalienteWhatsApp.Botones Botones(MensajeSalienteWhatsApp m) => Assert.IsType<MensajeSalienteWhatsApp.Botones>(m);

    private Task Agregar(Variante v, int cantidad, VistaMenuWhatsApp menu, MensajeEntranteWhatsApp? m = null) =>
        _bot.AgregarAsync(m ?? Mensaje(), _conversacion, v.Id, cantidad, menu, CancellationToken.None);

    [Fact(DisplayName = "024/RF-03: Agregar en un platillo con Regular y Grande responde la lista de tamaños con precio; una variante que exige modificadores no aparece")]
    public async Task ListaDeTamanos()
    {
        var (pozole, v) = Crear("Pozole", ("Regular", 90m), ("Grande", 120m), ("Familiar", 200m));
        var menu = Menu(EnMenu(pozole, v, x => x.Nombre != "Familiar"));

        await _bot.ElegirAgregarAsync(Mensaje(), _conversacion, pozole.Id, menu, CancellationToken.None);

        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.Equal("¿Qué tamaño quieres?", lista.Cuerpo);
        Assert.Equal("Ver tamaños", lista.TextoBoton);
        Assert.Equal(2, lista.Filas.Count);
        Assert.Equal(PaginadorListasWhatsApp.IdVariante(v[0].Id), lista.Filas[0].Id);
        Assert.Equal("Regular", lista.Filas[0].Titulo);
        Assert.Equal("$90.00", lista.Filas[0].Descripcion);
        Assert.Equal("Grande", lista.Filas[1].Titulo);
        Assert.Null(_conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-04: Agregar en un platillo de una sola variante pedible pregunta la cantidad con botones 1, 2, 3 y deja la espera")]
    public async Task UnaVariantePreguntaCantidad()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, v));

        await _bot.ElegirAgregarAsync(Mensaje(), _conversacion, agua.Id, menu, CancellationToken.None);

        var botones = Botones(Ultimo);
        Assert.Equal("¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.", botones.Cuerpo);
        Assert.Equal(["1", "2", "3"], botones.Opciones.Select(o => o.Titulo));
        Assert.Equal(
            [PaginadorListasWhatsApp.IdCantidad(v[0].Id, 1), PaginadorListasWhatsApp.IdCantidad(v[0].Id, 2), PaginadorListasWhatsApp.IdCantidad(v[0].Id, 3)],
            botones.Opciones.Select(o => o.Id));
        Assert.Equal(v[0].Id, _conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-04: elegir una variante pregunta la cantidad")]
    public async Task ElegirVariantePreguntaCantidad()
    {
        var (pozole, v) = Crear("Pozole", ("Regular", 90m), ("Grande", 120m));
        var menu = Menu(EnMenu(pozole, v));

        await _bot.ElegirVarianteAsync(Mensaje(), _conversacion, v[1].Id, menu, CancellationToken.None);

        Assert.Equal("¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.", Botones(Ultimo).Cuerpo);
        Assert.Equal(v[1].Id, _conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-05: cant:{id}:2 agrega 2 y responde la confirmación con Agregar más, Ver carrito y Terminar pedido")]
    public async Task AgregaYConfirma()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, v));
        _conversacion.EsperarCantidad(v[0].Id);

        await Agregar(v[0], 2, menu);

        var carrito = Assert.Single(_carritos.Carritos);
        Assert.Equal(2, Assert.Single(carrito.Lineas).Cantidad);
        var botones = Botones(Ultimo);
        Assert.Equal("2x Agua agregado. Tu carrito: 2 artículos · $60.00", botones.Cuerpo);
        Assert.Equal(["Agregar más", "Ver carrito", "Terminar pedido"], botones.Opciones.Select(o => o.Titulo));
        Assert.Equal(["volver:cats", PaginadorListasWhatsApp.IdVerCarrito, PaginadorListasWhatsApp.IdTerminar], botones.Opciones.Select(o => o.Id));
        Assert.Null(_conversacion.VarianteEnEspera);
        Assert.Equal(0, _carritos.GuardadosLlamados);
    }

    [Theory(DisplayName = "024/RF-06: cantidad 0 o 100 responde «Escribe un número del 1 al 99.» con botones y conserva la espera")]
    [InlineData(0)]
    [InlineData(100)]
    public async Task CantidadInvalida(int cantidad)
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, v));
        _conversacion.EsperarCantidad(v[0].Id);

        await Agregar(v[0], cantidad, menu);

        var botones = Botones(Ultimo);
        Assert.Equal("Escribe un número del 1 al 99.", botones.Cuerpo);
        Assert.Equal(["1", "2", "3"], botones.Opciones.Select(o => o.Titulo));
        Assert.Equal(v[0].Id, _conversacion.VarianteEnEspera);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "024/RF-06: CantidadInvalidaAsync responde el texto de cantidad inválida sin botones de variante")]
    public async Task CantidadInvalidaSinVariante()
    {
        await _bot.CantidadInvalidaAsync(Mensaje(), CancellationToken.None);

        Assert.Equal("Escribe un número del 1 al 99.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "024/RF-07: agregar dos veces la misma variante deja una sola línea con la suma")]
    public async Task SumaLaMismaLinea()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, v));

        await Agregar(v[0], 2, menu);
        await Agregar(v[0], 3, menu);

        var linea = Assert.Single(Assert.Single(_carritos.Carritos).Lineas);
        Assert.Equal(5, linea.Cantidad);
        Assert.Equal("3x Agua agregado. Tu carrito: 5 artículos · $150.00", Botones(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "024/RF-08: con 98 en la línea, agregar 2 responde el tope con «Ya tienes 98» y no cambia el carrito")]
    public async Task TopePorLinea()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, v));
        await Agregar(v[0], 98, menu);

        await Agregar(v[0], 2, menu);

        Assert.Equal(98, Assert.Single(Assert.Single(_carritos.Carritos).Lineas).Cantidad);
        var botones = Botones(Ultimo);
        Assert.Equal("No puedes llevar más de 99 de un mismo platillo. Ya tienes 98 en tu carrito.", botones.Cuerpo);
        Assert.Equal(["Agregar más", "Ver carrito", "Terminar pedido"], botones.Opciones.Select(o => o.Titulo));
        Assert.Null(_conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-09: con 20 líneas (una agotada), una variante nueva responde el tope de líneas")]
    public async Task TopeDeLineas()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, v));
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, Telefono, Ahora);
        for (var i = 0; i < CarritoWhatsApp.MaximoLineas; i++)
        {
            carrito.Agregar(Guid.NewGuid(), 1, $"previo{i}", Ahora);
        }

        _carritos.Agregar(carrito);

        await Agregar(v[0], 1, menu);

        Assert.Equal(20, carrito.Lineas.Count);
        var botones = Botones(Ultimo);
        Assert.Equal(
            "Tu carrito ya tiene 20 platillos distintos, que es el máximo. Escribe CANCELAR si quieres vaciarlo.", botones.Cuerpo);
        Assert.Equal(["Agregar más", "Ver carrito", "Terminar pedido"], botones.Opciones.Select(o => o.Titulo));
    }

    [Fact(DisplayName = "024/RF-10: la confirmación dice «4x Pozole (Grande) agregado. Tu carrito: 5 artículos · $520.00»")]
    public async Task ConfirmacionConVariante()
    {
        var (pozole, p) = Crear("Pozole", ("Regular", 90m), ("Grande", 120m));
        var (agua, a) = Crear("Agua", ("Regular", 40m));
        var menu = Menu(EnMenu(pozole, p), EnMenu(agua, a));
        await Agregar(a[0], 1, menu);

        await Agregar(p[1], 4, menu);

        Assert.Equal("4x Pozole (Grande) agregado. Tu carrito: 5 artículos · $520.00", Botones(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "024/RF-11: una variante agotada entre la lista y la cantidad responde «Eso ya no está disponible.» y categorías, sin cambiar el carrito")]
    public async Task VarianteAgotada()
    {
        var (pozole, v) = Crear("Pozole", ("Regular", 90m), ("Grande", 120m));
        var (agua, a) = Crear("Agua", ("Regular", 30m));
        var menuAntes = Menu(EnMenu(pozole, v), EnMenu(agua, a));
        await Agregar(a[0], 1, menuAntes);
        var antes = _mensajero.Enviados.Count;
        var menu = Menu(EnMenu(pozole, v.Take(1)), EnMenu(agua, a));
        _conversacion.EsperarCantidad(v[1].Id);

        await Agregar(v[1], 2, menu);

        Assert.Equal(antes + 2, _mensajero.Enviados.Count);
        Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);
        Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.Equal(1, Assert.Single(Assert.Single(_carritos.Carritos).Lineas).Cantidad);
        Assert.Null(_conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-11: una variante que pasó a exigir modificadores o agr: de un platillo que dejó de venderse responde no disponible")]
    public async Task NoPedibleYPlatilloRetirado()
    {
        var (pozole, v) = Crear("Pozole", ("Regular", 90m));
        var (agua, a) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(pozole, v, _ => false), EnMenu(agua, a));

        await _bot.ElegirAgregarAsync(Mensaje(), _conversacion, pozole.Id, menu, CancellationToken.None);
        Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);

        await _bot.ElegirAgregarAsync(Mensaje(), _conversacion, Guid.NewGuid(), menu, CancellationToken.None);
        Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);

        await _bot.ElegirVarianteAsync(Mensaje(), _conversacion, v[0].Id, menu, CancellationToken.None);
        Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);

        await Agregar(v[0], 1, menu);
        Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);
        Assert.Empty(_carritos.Carritos);
        Assert.Null(_conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-17: agregar a un carrito caducado empieza vacío")]
    public async Task CarritoCaducadoEmpiezaVacio()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var (taco, t) = Crear("Taco", ("Regular", 20m));
        var menu = Menu(EnMenu(agua, v), EnMenu(taco, t));
        var viejo = CarritoWhatsApp.Crear(RestauranteId, SucursalId, Telefono, Ahora.AddHours(-3));
        viejo.Agregar(t[0].Id, 5, "viejo", Ahora.AddHours(-3));
        _carritos.Agregar(viejo);

        await Agregar(v[0], 1, menu);

        Assert.Same(viejo, Assert.Single(_carritos.Carritos));
        Assert.Equal(v[0].Id, Assert.Single(viejo.Lineas).VarianteId);
        Assert.Equal("1x Agua agregado. Tu carrito: 1 artículo · $30.00", Botones(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "024/RF-05: un reintento del mismo mensaje no suma dos veces y confirma con el carrito actual")]
    public async Task ReintentoNoSuma()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, v));
        var mensaje = Mensaje();

        await Agregar(v[0], 2, menu, mensaje);
        await Agregar(v[0], 2, menu, mensaje);

        Assert.Equal(2, Assert.Single(Assert.Single(_carritos.Carritos).Lineas).Cantidad);
        Assert.Equal("2x Agua agregado. Tu carrito: 2 artículos · $60.00", Botones(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "024/RF-03: la lista de tamaños muestra como máximo 10 filas")]
    public async Task MaximoDiezTamanos()
    {
        var (pozole, v) = Crear("Pozole", Enumerable.Range(1, 12).Select(i => ($"T{i}", 10m + i)).ToArray());
        var menu = Menu(EnMenu(pozole, v));

        await _bot.ElegirAgregarAsync(Mensaje(), _conversacion, pozole.Id, menu, CancellationToken.None);

        Assert.Equal(10, Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo).Filas.Count);
    }
}
