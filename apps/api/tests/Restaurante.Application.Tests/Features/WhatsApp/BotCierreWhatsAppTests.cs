using MediatR;
using Restaurante.Application.Features.Impresion.Tickets;
using Restaurante.Application.Features.WhatsApp.Cierre;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Privacidad;
using Restaurante.Domain.Restaurantes;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Application.Tests.Features.WhatsApp;

/// <summary>Pedir el nombre y mostrar el resumen final (025, diseño: BotCierreWhatsApp).</summary>
public class BotCierreWhatsAppTests
{
    private const string Telefono = "+525512345678";
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private readonly RestauranteEntidad _restaurante = RestauranteEntidad.Crear("La Esquina", "la-esquina", Paleta.Vacia, Ahora);
    private readonly Sucursal _sucursal;
    private readonly ContextoRestauranteFalso _contexto;
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly CarritosWhatsAppEnMemoria _carritos = new();
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly MensajeroWhatsAppEspia _mensajero = new();
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly Platillo _platilloTacos;
    private readonly Platillo _platilloAgua;
    private readonly Variante _tacos;
    private readonly Variante _agua;
    private ProveedorAvisoFalso _aviso = new(new AvisoPrivacidad("2026-11-10", null, null, null, null, null, null));
    private int _mensajes;

    public BotCierreWhatsAppTests()
    {
        _contexto = new(_restaurante.Id);
        _sucursal = SucursalesDePrueba.Crear(_restaurante.Id, "centro", "Centro", "C", "+525511111111");
        _categorias = new(_contexto);
        _platillos = new(_contexto);
        _variantes = new(_contexto);
        _opciones = new(_contexto);
        _grupos = new(_contexto, _platillos, _variantes, _opciones);
        _disponibilidad = new(_categorias, _platillos, _variantes, _contexto, new ContextoSucursalFalso(_sucursal.Id));
        _pedidos = new(_almacen);

        var categoria = Categoria.Crear(_restaurante.Id, new DatosCategoria("Antojitos", null, 1), Ahora);
        _categorias.Categorias.Add(categoria);
        _platilloTacos = Platillo.Crear(_restaurante.Id, categoria.Id, new DatosPlatillo("Tacos", null, null, 1, []), Ahora);
        _platilloAgua = Platillo.Crear(_restaurante.Id, categoria.Id, new DatosPlatillo("Agua", null, null, 2, []), Ahora);
        _platillos.Platillos.AddRange([_platilloTacos, _platilloAgua]);
        _tacos = Variante.Crear(_restaurante.Id, _platilloTacos.Id, new DatosVariante("Regular", 130m, null), Ahora);
        _agua = Variante.Crear(_restaurante.Id, _platilloAgua.Id, new DatosVariante("Regular", 30m, null), Ahora);
        _variantes.Variantes.AddRange([_tacos, _agua]);
    }

    private BotCierreWhatsApp Bot(ISender? sender = null)
    {
        var resumen = new ResumenCarritoWhatsApp(_platillos, _variantes, new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones));
        var constructorMenu = new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones);
        return new BotCierreWhatsApp(
            _carritos,
            new ResumenFinalWhatsApp(constructorMenu, resumen),
            resumen,
            _pedidos,
            _aviso,
            new BotCarritoWhatsApp(
                _carritos, resumen, _mensajero, _reloj, new BotOpcionesWhatsApp(constructorMenu, _mensajero), constructorMenu),
            _mensajero,
            _reloj,
            new OpcionesWhatsApp("https://x.test/"),
            sender ?? new EmisorMediatRFalso(new ResultadoCierreWhatsApp.NoVigente()));
    }

    private static VistaMenuWhatsApp Menu() => new([new CategoriaWhatsApp(Guid.NewGuid(), "Antojitos", null, [])]);

    private CarritoWhatsApp Carrito(params (Variante Variante, int Cantidad)[] lineas)
    {
        var carrito = CarritoWhatsApp.Crear(_restaurante.Id, _sucursal.Id, Telefono, Ahora);
        foreach (var (variante, cantidad) in lineas)
        {
            carrito.Agregar(variante.Id, cantidad, $"c{_mensajes++}", Ahora);
        }

        _carritos.Carritos.Add(carrito);
        return carrito;
    }

    private MensajeEntranteWhatsApp Mensaje() =>
        MensajeEntranteWhatsApp.Crear(
            _restaurante.Id, _sucursal.Id, $"wamid.{_mensajes++}", Telefono, Ahora, TipoMensajeEntrante.RespuestaBoton, null, "x", Ahora);

    private Task Iniciar() => Bot().IniciarAsync(Mensaje(), _restaurante, _sucursal, Menu(), CancellationToken.None);

    private Task Nombre(string texto) =>
        Bot().RecibirNombreAsync(Mensaje(), _restaurante, _sucursal, Menu(), texto, CancellationToken.None);

    private Task Usar() => Bot().UsarNombreAsync(Mensaje(), _restaurante, _sucursal, Menu(), CancellationToken.None);

    private void PedidoAnterior(string nombre)
    {
        var validadas = new[]
        {
            new LineaValidada(new VarianteOfrecida(_tacos.Id, _platilloTacos.Id, "Tacos", "Regular", true, 130m, []), [], 1, 130m),
        };
        var pedido = Pedido.Crear(
            _restaurante.Id, _sucursal.Id, 1, new DateOnly(2030, 1, 1), CanalPedido.WhatsAppBot, nombre, Telefono, validadas,
            Guid.NewGuid(), Ahora.AddDays(-1));
        pedido.Confirmar();
        _almacen.Pedidos.Add(pedido);
    }

    private MensajeSalienteWhatsApp Ultimo => _mensajero.Mensajes[^1];

    [Fact(DisplayName = "025/RF-01: Terminar con carrito pide el nombre en un texto y deja EsperandoNombre")]
    public async Task PideNombreEnTexto()
    {
        var carrito = Carrito((_tacos, 2));

        await Iniciar();

        var texto = Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal("Para identificar tu pedido al recogerlo, por favor escribe tu nombre.", texto.Cuerpo);
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-01: con una línea agotada la quita y antepone «Quitamos de tu carrito lo que ya no está disponible: Agua.»")]
    public async Task QuitaAgotadaYAntepone()
    {
        var carrito = Carrito((_tacos, 1), (_agua, 1));
        _platilloAgua.Desactivar();

        await Iniciar();

        var texto = Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal(
            "Quitamos de tu carrito lo que ya no está disponible: Agua.\n\nPara identificar tu pedido al recogerlo, por favor escribe tu nombre.",
            texto.Cuerpo);
        Assert.Equal([_tacos.Id], carrito.Lineas.Select(l => l.VarianteId));
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-01: con todas las líneas agotadas responde carrito vacío y categorías sin cambiar el carrito")]
    public async Task TodasAgotadas()
    {
        var carrito = Carrito((_agua, 1));
        _platilloAgua.Desactivar();

        await Iniciar();

        Assert.Equal("Tu carrito está vacío.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.Single(carrito.Lineas);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-02: con un pedido confirmado anterior del teléfono la petición lleva el botón «Usar Ana López»")]
    public async Task BotonUsarNombre()
    {
        Carrito((_tacos, 1));
        PedidoAnterior("Ana López");

        await Iniciar();

        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal(TextosBotWhatsApp.PeticionNombre, botones.Cuerpo);
        var boton = Assert.Single(botones.Opciones);
        Assert.Equal(PaginadorListasWhatsApp.IdUsarNombre, boton.Id);
        Assert.Equal("Usar Ana López", boton.Titulo);
    }

    [Fact(DisplayName = "025/RF-02: el nombre escrito en este carrito tiene prioridad sobre el del pedido anterior")]
    public async Task NombreDelCarritoPrioridad()
    {
        var carrito = Carrito((_tacos, 1));
        carrito.MostrarResumen("Beto Ruiz", new Dictionary<Guid, decimal> { [carrito.Lineas.Single().Id] = 130m });
        PedidoAnterior("Ana López");

        await Iniciar();

        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal("Usar Beto Ruiz", Assert.Single(botones.Opciones).Titulo);
    }

    [Fact(DisplayName = "025/RF-02: usar-nombre muestra el resumen final con el nombre completo aunque el botón lo recortó")]
    public async Task UsarNombreCompleto()
    {
        Carrito((_tacos, 1));
        const string largo = "María Fernanda de los Ángeles";
        PedidoAnterior(largo);
        await Iniciar();
        var boton = Assert.Single(Assert.IsType<MensajeSalienteWhatsApp.Botones>(Ultimo).Opciones);
        Assert.True(boton.Titulo.Length <= 20);
        _mensajero.Enviados.Clear();

        await Usar();

        var resumen = Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]);
        Assert.Contains($"A nombre de: {largo}\n", resumen.Cuerpo);
    }

    [Fact(DisplayName = "025/RF-03: «  Ana María O’Neil  » guarda «Ana María O’Neil» y muestra el resumen")]
    public async Task NombreNormalizado()
    {
        var carrito = Carrito((_tacos, 2));
        await Iniciar();
        _mensajero.Enviados.Clear();

        await Nombre("  Ana María O’Neil  ");

        Assert.Equal("Ana María O’Neil", carrito.NombreCliente);
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        var resumen = Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]);
        Assert.Equal(
            "🧾 Tu pedido en Centro:\n2x Tacos · $260.00\nTotal: $260.00\nIVA incluido: $35.86\nPago al recoger en caja.\n" +
            "A nombre de: Ana María O’Neil\nAl confirmar aceptas nuestro Aviso de Privacidad: https://x.test/r/la-esquina/aviso-de-privacidad",
            resumen.Cuerpo);
    }

    [Theory(DisplayName = "025/RF-03: «A1», «Jo» y un texto de 81 letras responden «Escribe tu nombre con letras, de 3 a 80 caracteres.» y siguen esperando")]
    [InlineData("A1")]
    [InlineData("Jo")]
    [InlineData("81")]
    public async Task NombreInvalido(string caso)
    {
        var carrito = Carrito((_tacos, 1));
        await Iniciar();
        _mensajero.Enviados.Clear();
        var texto = caso == "81" ? new string('a', 81) : caso;

        await Nombre(texto);

        var respuesta = Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal("Escribe tu nombre con letras, de 3 a 80 caracteres.", respuesta.Cuerpo);
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
        Assert.Null(carrito.NombreCliente);
    }

    [Fact(DisplayName = "025/RF-05: el resumen final lleva los botones Confirmar pedido (confirmar:{carritoId}:1) y Agregar más (volver:cats), y un segundo resumen usa la versión 2")]
    public async Task BotonesDelResumen()
    {
        var carrito = Carrito((_tacos, 1));
        await Iniciar();
        _mensajero.Enviados.Clear();

        await Nombre("Ana López");

        Assert.Equal(2, _mensajero.Mensajes.Count);
        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(_mensajero.Mensajes[1]);
        Assert.Equal("¿Qué quieres hacer?", botones.Cuerpo);
        Assert.Equal(["Confirmar pedido", "Agregar más", "Editar carrito"], botones.Opciones.Select(o => o.Titulo));
        Assert.Equal(
            [$"confirmar:{carrito.Id:N}:1", "volver:cats", "editar"], botones.Opciones.Select(o => o.Id));

        await Iniciar();
        await Nombre("Ana López");

        var segundos = Assert.IsType<MensajeSalienteWhatsApp.Botones>(Ultimo);
        Assert.Equal($"confirmar:{carrito.Id:N}:2", segundos.Opciones[0].Id);
    }

    [Fact(DisplayName = "027/RF-02: el resumen final lleva \"Confirmar pedido\", \"Agregar más\" y \"Editar carrito\", en ese orden")]
    public async Task ResumenFinalTresBotones()
    {
        var carrito = Carrito((_tacos, 1));
        await Iniciar();
        _mensajero.Enviados.Clear();

        await Nombre("Ana López");

        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(_mensajero.Mensajes[1]);
        Assert.Equal(["Confirmar pedido", "Agregar más", "Editar carrito"], botones.Opciones.Select(o => o.Titulo));
        Assert.Equal([$"confirmar:{carrito.Id:N}:1", "volver:cats", "editar"], botones.Opciones.Select(o => o.Id));
    }

    [Fact(DisplayName = "025/RF-05: si al mostrar el resumen una línea ya no está disponible la quita y avisa antes del resumen")]
    public async Task QuitaAlMostrarResumen()
    {
        var carrito = Carrito((_tacos, 1), (_agua, 1));
        await Iniciar();
        _mensajero.Enviados.Clear();
        _platilloAgua.Desactivar();

        await Nombre("Ana López");

        Assert.Equal(
            "Quitamos de tu carrito lo que ya no está disponible: Agua.",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.StartsWith("🧾", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[1]).Cuerpo);
        Assert.Equal(3, _mensajero.Mensajes.Count);
        Assert.Single(carrito.Lineas);
    }

    [Fact(DisplayName = "026/RF-17: el resumen final del bot lista las opciones y guarda por línea el precio con extras; si una opción se retira, sólo se quita esa línea")]
    public async Task ResumenFinalConOpciones()
    {
        var grupo = GrupoModificadores.Crear(_restaurante.Id, new DatosGrupoModificadores("Extras", 0, 2), Ahora);
        _grupos.Agregar(grupo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(_restaurante.Id, grupo.Id, _platilloTacos.Id, Ahora));
        var queso = OpcionModificador.Crear(_restaurante.Id, grupo.Id, new DatosOpcionModificador("Queso extra", 15m, 1), Ahora);
        _opciones.Agregar(queso);
        var carrito = CarritoWhatsApp.Crear(_restaurante.Id, _sucursal.Id, Telefono, Ahora);
        carrito.Agregar(_tacos.Id, [], 1, "c-a", Ahora);
        carrito.Agregar(_tacos.Id, [queso.Id], 1, "c-b", Ahora);
        _carritos.Carritos.Add(carrito);
        var sinOpciones = carrito.Lineas.Single(l => l.OpcionIds.Count == 0);
        var conQueso = carrito.Lineas.Single(l => l.OpcionIds.Count == 1);
        await Iniciar();
        _mensajero.Enviados.Clear();

        await Nombre("Ana López");

        var resumen = Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo;
        Assert.Contains("1x Tacos · $130.00\n1x Tacos · $145.00\n   + Queso extra\nTotal: $275.00", resumen);
        Assert.Equal(130m, sinOpciones.PrecioMostrado);
        Assert.Equal(145m, conQueso.PrecioMostrado);

        // La opción se retira y el cliente vuelve a pedir el resumen: sólo se quita la línea con queso.
        queso.Desactivar();
        carrito.ReiniciarCierre();
        _mensajero.Enviados.Clear();
        await Nombre("Ana López");

        Assert.Equal(
            "Quitamos de tu carrito lo que ya no está disponible: Tacos.",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal([sinOpciones.Id], carrito.Lineas.Select(l => l.Id).ToList());
        Assert.Equal(130m, sinOpciones.PrecioMostrado);
    }

    [Fact(DisplayName = "025/RF-05: si al mostrar el resumen no queda ninguna línea responde carrito vacío y categorías y reinicia el cierre")]
    public async Task NadaQueMostrar()
    {
        var carrito = Carrito((_agua, 1));
        await Iniciar();
        _mensajero.Enviados.Clear();
        _platilloAgua.Desactivar();

        await Nombre("Ana López");

        Assert.Equal("Tu carrito está vacío.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-15: sin aviso de privacidad, Terminar responde «Por ahora no podemos recibir pedidos por WhatsApp. Escríbenos más tarde.» y no cambia el carrito")]
    public async Task SinAviso()
    {
        _aviso = new ProveedorAvisoFalso(null);
        var carrito = Carrito((_tacos, 1));

        await Iniciar();

        var texto = Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal("Por ahora no podemos recibir pedidos por WhatsApp. Escríbenos más tarde.", texto.Cuerpo);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Single(carrito.Lineas);
        Assert.Equal(["la-esquina"], _aviso.SlugsPedidos);
    }

    private Task Confirmar(object resultado, Guid carritoId, int version = 1) =>
        Bot(new EmisorMediatRFalso(resultado))
            .ConfirmarAsync(Mensaje(), _restaurante, _sucursal, Menu(), carritoId, version, CancellationToken.None);

    private Pedido PedidoRegistrado()
    {
        var validadas = new[]
        {
            new LineaValidada(new VarianteOfrecida(_tacos.Id, _platilloTacos.Id, "Tacos", "Regular", true, 130m, []), [], 2, 130m),
        };
        var pedido = Pedido.Crear(
            _restaurante.Id, _sucursal.Id, 7, new DateOnly(2030, 1, 1), CanalPedido.WhatsAppBot, "Ana López", Telefono, validadas,
            Guid.NewGuid(), Ahora);
        pedido.Confirmar();
        return pedido;
    }

    private const string TicketEsperado =
        "✅ Pedido #7 confirmado\nA nombre de: Ana López\n2x Tacos · $260.00\nTotal: $260.00\nIVA incluido: $35.86\n" +
        "Pago al recoger en caja.\nTe avisaremos por aquí cuando esté listo para recoger.";

    [Fact(DisplayName = "025/RF-08: Registrado responde el ticket exacto con el número del pedido")]
    public async Task RegistradoResponderTicket()
    {
        var carrito = Carrito((_tacos, 2));

        await Confirmar(new ResultadoCierreWhatsApp.Registrado(PedidoRegistrado()), carrito.Id);

        Assert.Equal(TicketEsperado, Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes)).Cuerpo);
    }

    [Fact(DisplayName = "025/RF-10: YaRegistrado responde el mismo ticket")]
    public async Task YaRegistradoMismoTicket()
    {
        var carrito = Carrito((_tacos, 2));

        await Confirmar(new ResultadoCierreWhatsApp.YaRegistrado(PedidoRegistrado()), carrito.Id);

        Assert.Equal(TicketEsperado, Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes)).Cuerpo);
    }

    [Fact(DisplayName = "025/RF-11: NoVigente responde «Ese resumen ya no está vigente.» y el resumen del carrito de la 024")]
    public async Task NoVigenteConCarrito()
    {
        var carrito = Carrito((_tacos, 1));

        await Confirmar(new ResultadoCierreWhatsApp.NoVigente(), carrito.Id);

        Assert.Equal("Ese resumen ya no está vigente.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Contains("1x Tacos", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[1]).Cuerpo);
        Assert.Equal(3, _mensajero.Mensajes.Count);
    }

    [Fact(DisplayName = "025/RF-11: NoVigente con carrito vacío responde «Tu carrito está vacío.» y categorías")]
    public async Task NoVigenteSinCarrito()
    {
        await Confirmar(new ResultadoCierreWhatsApp.NoVigente(), Guid.NewGuid());

        Assert.Equal("Ese resumen ya no está vigente.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal("Tu carrito está vacío.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[1]).Cuerpo);
        Assert.Equal(3, _mensajero.Mensajes.Count);
    }

    [Fact(DisplayName = "025/RF-13: Cambios con un precio responde «Tu pedido cambió:» y un nuevo resumen con versión siguiente")]
    public async Task CambiosConPrecio()
    {
        var carrito = Carrito((_tacos, 1));
        carrito.MostrarResumen("Ana López", new Dictionary<Guid, decimal> { [carrito.Lineas.Single().Id] = 120m });
        Assert.Equal(1, carrito.VersionResumen);

        await Confirmar(
            new ResultadoCierreWhatsApp.Cambios([new CambioCierre(_tacos.Id, false, 120m, 130m)], carrito), carrito.Id);

        Assert.Equal(
            "Tu pedido cambió:\nTacos: ahora $130.00 (antes $120.00).",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.StartsWith("🧾", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[1]).Cuerpo);
        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(Ultimo);
        Assert.Equal($"confirmar:{carrito.Id:N}:2", botones.Opciones[0].Id);
        Assert.Equal(2, carrito.VersionResumen);
    }

    [Fact(DisplayName = "025/RF-13: Cambios que vacían el carrito responden «Tu carrito quedó vacío.» y categorías")]
    public async Task CambiosVacian()
    {
        var carrito = Carrito((_tacos, 1));
        carrito.MostrarResumen("Ana López", new Dictionary<Guid, decimal> { [carrito.Lineas.Single().Id] = 130m });
        carrito.Quitar(carrito.Lineas.Single().Id);
        carrito.ReiniciarCierre();

        await Confirmar(
            new ResultadoCierreWhatsApp.Cambios([new CambioCierre(_tacos.Id, true, null, null)], carrito), carrito.Id);

        Assert.Equal(
            "Tu pedido cambió:\nTacos: ya no está disponible, lo quitamos.\n\nTu carrito quedó vacío.",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal(2, _mensajero.Mensajes.Count);
    }

    [Fact(DisplayName = "025/RF-13: Cambios usa el carrito del resultado, sin releerlo: si quedó vacío responde «Tu carrito quedó vacío.» aunque una relectura lo mostrara con líneas")]
    public async Task CambiosUsanElCarritoDelResultado()
    {
        // Lo que devolvería una relectura: la línea quitada (aún sin guardar) seguiría ahí.
        var releido = Carrito((_tacos, 1));
        releido.MostrarResumen("Ana López", new Dictionary<Guid, decimal> { [releido.Lineas.Single().Id] = 130m });
        var delResultado = CarritoWhatsApp.Crear(_restaurante.Id, _sucursal.Id, Telefono, Ahora);

        await Confirmar(
            new ResultadoCierreWhatsApp.Cambios([new CambioCierre(_tacos.Id, true, null, null)], delResultado), releido.Id);

        Assert.Equal(
            "Tu pedido cambió:\nTacos: ya no está disponible, lo quitamos.\n\nTu carrito quedó vacío.",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.DoesNotContain(_mensajero.Mensajes, m => m is MensajeSalienteWhatsApp.Texto t && t.Cuerpo.StartsWith("Quitamos"));
    }

    [Fact(DisplayName = "025/RF-14: Cerrado responde el mensaje de cerrado")]
    public async Task CerradoResponde()
    {
        await Confirmar(new ResultadoCierreWhatsApp.Cerrado("Cerrado por hoy."), Guid.NewGuid());

        Assert.Equal("Cerrado por hoy.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes)).Cuerpo);
    }

    [Fact(DisplayName = "025/RF-16: Limite responde «Ya hiciste varios pedidos en la última hora. Si necesitas algo más, llama a la sucursal.»")]
    public async Task LimiteResponde()
    {
        await Confirmar(new ResultadoCierreWhatsApp.Limite(), Guid.NewGuid());

        Assert.Equal(
            "Ya hiciste varios pedidos en la última hora. Si necesitas algo más, llama a la sucursal.",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes)).Cuerpo);
    }
}
