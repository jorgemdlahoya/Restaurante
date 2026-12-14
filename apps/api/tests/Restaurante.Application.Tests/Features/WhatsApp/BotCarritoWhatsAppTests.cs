using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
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
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly Categoria _categoria;
    private readonly ConversacionWhatsApp _conversacion = ConversacionWhatsApp.Iniciar(RestauranteId, SucursalId, Telefono, Ahora);
    private int _mensajes;

    public BotCarritoWhatsAppTests()
    {
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _categorias = new(_contexto);
        _opciones = new(_contexto);
        _grupos = new(_contexto, _platillos, _variantes, _opciones);
        var disponibilidad = new DisponibilidadRepositoryEnMemoria(
            _categorias, _platillos, _variantes, _contexto, new ContextoSucursalFalso(SucursalId));
        var constructor = new ConstructorMenuOfrecido(disponibilidad, _grupos, _opciones);
        _categoria = Categoria.Crear(RestauranteId, new DatosCategoria("Antojitos", null, 1), Ahora);
        _categorias.Categorias.Add(_categoria);
        _bot = new BotCarritoWhatsApp(
            _carritos, new ResumenCarritoWhatsApp(_platillos, _variantes, constructor), _mensajero, _reloj,
            new BotOpcionesWhatsApp(constructor, _mensajero), constructor);
    }

    private (Platillo Platillo, Variante[] Variantes) Crear(string nombre, params (string Variante, decimal Precio)[] variantes)
    {
        var platillo = Platillo.Crear(RestauranteId, _categoria.Id, new DatosPlatillo(nombre, null, "desc", 1, ["sal"]), Ahora);
        _platillos.Platillos.Add(platillo);
        var creadas = variantes.Select(v => Variante.Crear(RestauranteId, platillo.Id, new DatosVariante(v.Variante, v.Precio, null), Ahora)).ToArray();
        _variantes.Variantes.AddRange(creadas);
        return (platillo, creadas);
    }

    private GrupoModificadores Grupo(Platillo platillo, string nombre, int min, int max, params (string Nombre, decimal Extra)[] opciones)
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

    private static VistaMenuWhatsApp Menu(params PlatilloWhatsApp[] platillos) =>
        new([new CategoriaWhatsApp(Guid.NewGuid(), "Cat", null, platillos)]);

    private static PlatilloWhatsApp EnMenu(Platillo p, IEnumerable<Variante> variantes) =>
        new(p.Id, p.CategoriaId, p.Nombre, null, null, [],
            variantes.Select(v => new VarianteWhatsApp(v.Id, v.Nombre, v.Precio)).ToList());

    private MensajeEntranteWhatsApp Mensaje() =>
        MensajeEntranteWhatsApp.Crear(
            RestauranteId, SucursalId, $"wamid.{_mensajes++}", Telefono, Ahora, TipoMensajeEntrante.RespuestaBoton, null, "x", Ahora);

    private MensajeSalienteWhatsApp Ultimo => _mensajero.Mensajes[^1];

    private static MensajeSalienteWhatsApp.Botones Botones(MensajeSalienteWhatsApp m) => Assert.IsType<MensajeSalienteWhatsApp.Botones>(m);

    private Task Agregar(Variante v, int cantidad, VistaMenuWhatsApp menu, MensajeEntranteWhatsApp? m = null) =>
        _bot.AgregarCantidadAsync(m ?? Mensaje(), _conversacion, v.Id, cantidad, menu, EleccionWhatsApp.Desde(_conversacion), CancellationToken.None);

    [Fact(DisplayName = "026/RF-02: la lista de tamaños incluye la variante con grupo obligatorio, en el orden del menú y con su precio")]
    public async Task ListaDeTamanos()
    {
        var (pozole, v) = Crear("Pozole", ("Regular", 90m), ("Grande", 120m), ("Familiar", 200m));
        var menu = Menu(EnMenu(pozole, v));

        await _bot.ElegirAgregarAsync(Mensaje(), _conversacion, pozole.Id, menu, CancellationToken.None);

        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.Equal("¿Qué tamaño quieres?", lista.Cuerpo);
        Assert.Equal("Ver tamaños", lista.TextoBoton);
        Assert.Equal(3, lista.Filas.Count);
        Assert.Equal(PaginadorListasWhatsApp.IdVariante(v[0].Id), lista.Filas[0].Id);
        Assert.Equal("Regular", lista.Filas[0].Titulo);
        Assert.Equal("$90.00", lista.Filas[0].Descripcion);
        Assert.Equal("Grande", lista.Filas[1].Titulo);
        Assert.Equal(PaginadorListasWhatsApp.IdVariante(v[2].Id), lista.Filas[2].Id);
        Assert.Equal("Familiar", lista.Filas[2].Titulo);
        Assert.Equal("$200.00", lista.Filas[2].Descripcion);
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

    [Fact(DisplayName = "024/RF-11: agr: de un platillo que dejó de venderse o una variante fuera del menú responde no disponible")]
    public async Task PlatilloRetirado()
    {
        var (pozole, v) = Crear("Pozole", ("Regular", 90m));
        var (agua, a) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, a));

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

    private void EsperarConOpciones(Guid varianteId, params Guid[] opciones)
    {
        _conversacion.EmpezarEleccion(varianteId, Guid.Empty);
        foreach (var opcion in opciones)
        {
            _conversacion.ElegirOpcion(opcion);
        }

        _conversacion.EsperarCantidad(varianteId);
    }

    [Fact(DisplayName = "026/RF-07: con la elección esperando la cantidad, 2 agrega la variante con sus opciones y responde como 024/RF-10 con el total que incluye los extras")]
    public async Task AgregaConOpcionesYTotalConExtras()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        var guisos = Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 10m));
        var menu = Menu(EnMenu(combinado, v));
        var mole = IdOpcion(guisos, "Mole");
        EsperarConOpciones(v[0].Id, mole);

        await Agregar(v[0], 2, menu);

        var linea = Assert.Single(Assert.Single(_carritos.Carritos).Lineas);
        Assert.Equal(2, linea.Cantidad);
        Assert.Equal([mole], linea.OpcionIds);
        Assert.Equal("2x Combinado agregado. Tu carrito: 2 artículos · $220.00", Botones(Ultimo).Cuerpo);
        Assert.Null(_conversacion.VarianteEnEspera);
        Assert.Empty(_conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "026/RF-07: las opciones se guardan en orden canónico (grupos del menú y opciones por orden), no en orden de elección")]
    public async Task GuardaEnOrdenCanonico()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        var guisos = Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 10m));
        var salsa = Grupo(combinado, "Salsa", 1, 1, ("Verde", 0m), ("Roja", 5m));
        var menu = Menu(EnMenu(combinado, v));
        var tinga = IdOpcion(guisos, "Tinga");
        var roja = IdOpcion(salsa, "Roja");
        EsperarConOpciones(v[0].Id, roja, tinga);

        await Agregar(v[0], 1, menu);

        Assert.Equal([tinga, roja], Assert.Single(Assert.Single(_carritos.Carritos).Lineas).OpcionIds);
        Assert.Equal("1x Combinado agregado. Tu carrito: 1 artículo · $105.00", Botones(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "026/RF-12: un cant: de una variante con grupos sin elección en curso responde \"Esa elección ya terminó…\" + categorías y no cambia el carrito")]
    public async Task CantidadSinEleccionEnCurso()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        var (agua, a) = Crear("Agua", ("Regular", 30m));
        Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 10m));
        var menu = Menu(EnMenu(combinado, v), EnMenu(agua, a));
        await Agregar(a[0], 1, menu);
        var antes = _mensajero.Enviados.Count;

        await Agregar(v[0], 2, menu);

        Assert.Equal(antes + 2, _mensajero.Enviados.Count);
        Assert.Equal(
            "Esa elección ya terminó. Vuelve a tocar «Agregar» en el platillo.",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);
        Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.Equal(a[0].Id, Assert.Single(Assert.Single(_carritos.Carritos).Lineas).VarianteId);
        Assert.Null(_conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "026/RF-12: una elección de otra variante tampoco permite agregar")]
    public async Task EleccionAjena()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        var (otro, o) = Crear("Otro", ("Regular", 50m));
        Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 10m));
        var menu = Menu(EnMenu(combinado, v), EnMenu(otro, o));

        EsperarConOpciones(o[0].Id);
        await Agregar(v[0], 1, menu);

        Assert.Equal("Esa elección ya terminó. Vuelve a tocar «Agregar» en el platillo.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "026/RF-10: un cant: viejo de la misma variante a mitad de un grupo reenvía el grupo y conserva la elección")]
    public async Task CantViejoAMitadDeUnGrupoReenviaElGrupo()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        var guisos = Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 10m));
        var salsas = Grupo(combinado, "Salsas", 1, 2, ("Roja", 0m), ("Verde", 0m));
        var menu = Menu(EnMenu(combinado, v));
        var tinga = IdOpcion(guisos, "Tinga");
        _conversacion.EmpezarEleccion(v[0].Id, salsas.Id);
        _conversacion.ElegirOpcion(tinga);
        var antes = _mensajero.Enviados.Count;

        await Agregar(v[0], 2, menu);

        Assert.Equal(antes + 1, _mensajero.Enviados.Count);
        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.StartsWith("Salsas", lista.Cuerpo);
        Assert.Equal(salsas.Id, _conversacion.GrupoEnCurso);
        Assert.Equal([tinga], _conversacion.OpcionesElegidas);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "026/RNF-03: un cant: de una variante sin grupos sin conversación vigente sigue agregando")]
    public async Task VarianteSinGruposSinConversacionSigueAgregando()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var menu = Menu(EnMenu(agua, v));

        await _bot.AgregarCantidadAsync(Mensaje(), _conversacion, v[0].Id, 2, menu, null, CancellationToken.None);

        var linea = Assert.Single(Assert.Single(_carritos.Carritos).Lineas);
        Assert.Equal(2, linea.Cantidad);
        Assert.Empty(linea.OpcionIds);
        Assert.Equal("2x Agua agregado. Tu carrito: 2 artículos · $60.00", Botones(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "026/RF-13: si al dar la cantidad una opción ya no se ofrece, responde \"Eso ya no está disponible.\" y reinicia los grupos")]
    public async Task OpcionYaNoSeOfrece()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        var guisos = Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 10m));
        var menu = Menu(EnMenu(combinado, v));
        EsperarConOpciones(v[0].Id, Guid.NewGuid());

        await Agregar(v[0], 2, menu);

        Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);
        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
        Assert.Equal("Guisos: Elige 1", lista.Cuerpo);
        Assert.Equal(guisos.Id, _conversacion.GrupoEnCurso);
        Assert.Empty(_conversacion.OpcionesElegidas);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "026/RF-13: si tras elegir opciones el grupo se desactiva antes de dar la cantidad, no agrega sin opciones: avisa y vuelve a preguntar la cantidad")]
    public async Task GrupoDesactivadoAntesDeLaCantidad()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        var guisos = Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 10m));
        var menu = Menu(EnMenu(combinado, v));
        EsperarConOpciones(v[0].Id, IdOpcion(guisos, "Mole"));
        guisos.Desactivar();

        await Agregar(v[0], 2, menu);

        Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);
        Assert.Equal("¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.", Botones(Ultimo).Cuerpo);
        Assert.Equal(v[0].Id, _conversacion.VarianteEnEspera);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "026/RF-16: el total de la confirmación es (precio de la variante + extras de dos opciones de grupos distintos, una gratis) × cantidad")]
    public async Task PrecioDeLaLineaIncluyeLosExtras()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        var guisos = Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 12.50m));
        var salsa = Grupo(combinado, "Salsa", 1, 1, ("Verde", 0m), ("Roja", 7.50m));
        var menu = Menu(EnMenu(combinado, v));
        EsperarConOpciones(v[0].Id, IdOpcion(guisos, "Mole"), IdOpcion(salsa, "Roja"));

        await Agregar(v[0], 3, menu);

        // (100 + 12.50 + 7.50) × 3 = 360
        Assert.Equal("3x Combinado agregado. Tu carrito: 3 artículos · $360.00", Botones(Ultimo).Cuerpo);

        EsperarConOpciones(v[0].Id, IdOpcion(guisos, "Tinga"), IdOpcion(salsa, "Verde"));
        await Agregar(v[0], 2, menu);

        // La opción gratis suma 0: 360 + (100 + 0 + 0) × 2 = 560
        Assert.Equal(2, _carritos.Carritos.Single().Lineas.Count);
        Assert.Equal("2x Combinado agregado. Tu carrito: 5 artículos · $560.00", Botones(Ultimo).Cuerpo);
    }

    [Fact(DisplayName = "026/RF-03: elegir el tamaño de una variante con grupos manda la lista del primer grupo en lugar de preguntar la cantidad")]
    public async Task ElegirVarianteEmpiezaLosGrupos()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m), ("Grande", 150m));
        Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m), ("Mole", 10m));
        var menu = Menu(EnMenu(combinado, v));

        await _bot.ElegirVarianteAsync(Mensaje(), _conversacion, v[1].Id, menu, CancellationToken.None);

        Assert.Equal("Guisos: Elige 1", Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo).Cuerpo);
        Assert.Equal(v[1].Id, _conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "026/RF-03: una variante agotada no empieza los grupos: responde no disponible")]
    public async Task VarianteAgotadaNoEmpiezaGrupos()
    {
        var (combinado, v) = Crear("Combinado", ("Regular", 100m));
        Grupo(combinado, "Guisos", 1, 1, ("Tinga", 0m));
        var menu = Menu();

        await _bot.ElegirVarianteAsync(Mensaje(), _conversacion, v[0].Id, menu, CancellationToken.None);

        Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]).Cuerpo);
        Assert.Null(_conversacion.VarianteEnEspera);
    }

    private (VistaMenuWhatsApp Menu, Variante Variante) ConCarrito()
    {
        var (agua, v) = Crear("Agua", ("Regular", 30m));
        var carrito = CarritoWhatsApp.Crear(RestauranteId, SucursalId, Telefono, Ahora);
        carrito.Agregar(v[0].Id, 2, "previo", Ahora);
        _carritos.Agregar(carrito);
        return (Menu(EnMenu(agua, v)), v[0]);
    }

    [Fact(DisplayName = "027/RF-01: CARRITO con artículos responde el resumen y los botones \"Agregar más\" (volver:cats), \"Editar carrito\" (editar) y \"Terminar pedido\" (terminar), en ese orden")]
    public async Task VerCarritoTresBotones()
    {
        var (menu, _) = ConCarrito();

        await _bot.VerCarritoAsync(Mensaje(), menu, CancellationToken.None);

        Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[^2]);
        var botones = Botones(Ultimo);
        Assert.Equal(["Agregar más", "Editar carrito", "Terminar pedido"], botones.Opciones.Select(o => o.Titulo));
        Assert.Equal(["volver:cats", "editar", "terminar"], botones.Opciones.Select(o => o.Id));
    }

    [Fact(DisplayName = "027/RF-01: EnviarResumenAsync con aviso envía primero el aviso y luego el resumen; con el carrito vacío, el aviso, \"Tu carrito está vacío.\" y categorías")]
    public async Task EnviarResumenConAviso()
    {
        var (menu, _) = ConCarrito();

        await _bot.EnviarResumenAsync(Mensaje(), menu, "Listo: 2x Agua.", CancellationToken.None);

        Assert.Equal(3, _mensajero.Mensajes.Count);
        Assert.Equal("Listo: 2x Agua.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[1]);
        Assert.Equal(["volver:cats", "editar", "terminar"], Botones(Ultimo).Opciones.Select(o => o.Id));

        _mensajero.Enviados.Clear();
        _carritos.Carritos.Clear();

        await _bot.EnviarResumenAsync(Mensaje(), menu, "Quitamos Agua de tu carrito.", CancellationToken.None);

        Assert.Equal(3, _mensajero.Mensajes.Count);
        Assert.Equal("Quitamos Agua de tu carrito.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal("Tu carrito está vacío.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[1]).Cuerpo);
        Assert.IsType<MensajeSalienteWhatsApp.Lista>(Ultimo);
    }
}
