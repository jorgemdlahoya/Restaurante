using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Cierre;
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

public class BotMenuWhatsAppTests
{
    private const string Telefono = "+525512345678";
    // 12:00 hora de la Ciudad de México.
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private readonly RestauranteEntidad _restaurante = RestauranteEntidad.Crear("La Esquina", "la-esquina", Paleta.Vacia, Ahora);
    private readonly ContextoRestauranteFalso _contextoRestaurante;
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly RestauranteRepositoryEnMemoria _restaurantes = new();
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly CierreTemporalRepositoryEnMemoria _cierres;
    private readonly ConversacionesWhatsAppEnMemoria _conversaciones = new();
    private readonly BajasAvisosEnMemoria _bajas = new();
    private readonly CarritosWhatsAppEnMemoria _carritos = new();
    private readonly BandejaWhatsAppEnMemoria _bandeja = new();
    private readonly MensajeroWhatsAppEspia _mensajero = new();
    private readonly Sucursal _sucursal;
    private readonly AtenderMensajeWhatsAppHandler _handler;

    public BotMenuWhatsAppTests()
    {
        _contextoRestaurante = new(_restaurante.Id);
        _restaurantes.Agregar(_restaurante);
        _sucursales = new(_contextoRestaurante);
        _sucursal = SucursalesDePrueba.Crear(RestauranteId, "centro", "Centro", "C", "+525511111111");
        _sucursales.Sucursales.Add(_sucursal);
        _sucursales.Horarios.AddRange(Semana(TimeOnly.Parse("08:00"), TimeOnly.Parse("22:00")));

        var contextoSucursal = new ContextoSucursalFalso(_sucursal.Id);
        _categorias = new(_contextoRestaurante);
        _platillos = new(_contextoRestaurante);
        _variantes = new(_contextoRestaurante);
        _opciones = new(_contextoRestaurante);
        _grupos = new(_contextoRestaurante, _platillos, _variantes, _opciones);
        _disponibilidad = new(_categorias, _platillos, _variantes, _contextoRestaurante, contextoSucursal);
        _cierres = new(contextoSucursal);

        var resumen = new ResumenCarritoWhatsApp(_platillos, _variantes, new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones));
        var constructorMenu = new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones);
        var carrito = new BotCarritoWhatsApp(
            _carritos, resumen, _mensajero, _reloj, new BotOpcionesWhatsApp(constructorMenu, _mensajero), constructorMenu);
        var opciones = new OpcionesWhatsApp("https://web.test/");
        _pedidoRegistrado = PedidoDePrueba();
        _emisor = new EmisorMediatRFalso(new ResultadoCierreWhatsApp.Registrado(_pedidoRegistrado));
        var cierre = new BotCierreWhatsApp(
            _carritos,
            new ResumenFinalWhatsApp(new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones), resumen),
            resumen,
            new PedidoRepositoryEnMemoria(_almacenPedidos),
            new ProveedorAvisoFalso(new AvisoPrivacidad("2026-11-10", null, null, null, null, null, null)),
            carrito,
            _mensajero,
            _reloj,
            opciones,
            _emisor);
        var bot = new BotMenuWhatsApp(
            _sucursales, _restaurantes, new MenuWhatsApp(_disponibilidad), _conversaciones, _bajas, _carritos,
            carrito, cierre, new AtencionWhatsApp(_sucursales, _cierres), _mensajero, _reloj, opciones,
            new BotOpcionesWhatsApp(constructorMenu, _mensajero),
            new BotEdicionCarritoWhatsApp(_carritos, resumen, carrito, _mensajero, _reloj));
        _handler = new AtenderMensajeWhatsAppHandler(_bandeja, bot, _conversaciones, _carritos, _reloj);
    }

    private readonly AlmacenPedidos _almacenPedidos = new();
    private readonly EmisorMediatRFalso _emisor;
    private readonly Pedido _pedidoRegistrado;

    /// <summary>Pedido que devuelve el emisor falso al confirmar (el registro real se prueba en CerrarPedidoWhatsAppTests).</summary>
    private Pedido PedidoDePrueba()
    {
        var validadas = new[]
        {
            new LineaValidada(new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Pastor", "Normal", true, 85m, []), [], 2, 85m),
        };
        var pedido = Pedido.Crear(
            RestauranteId, _sucursal.Id, 7, new DateOnly(2030, 1, 1), CanalPedido.WhatsAppBot, "Ana", Telefono, validadas,
            Guid.NewGuid(), Ahora);
        pedido.Confirmar();
        return pedido;
    }

    private Guid RestauranteId => _restaurante.Id;

    private IEnumerable<HorarioDia> Semana(TimeOnly apertura, TimeOnly cierre) =>
        Enum.GetValues<DiaSemana>().Select(d => HorarioDia.Crear(RestauranteId, _sucursal.Id, d, apertura, cierre));

    private void SemanaCerrada()
    {
        _sucursales.Horarios.Clear();
        _sucursales.Horarios.AddRange(HorarioDia.SemanaCerrada(RestauranteId, _sucursal.Id));
    }

    private Categoria Categoria(string nombre, int orden)
    {
        var categoria = Domain.Menu.Categoria.Crear(RestauranteId, new DatosCategoria(nombre, null, orden), Ahora);
        _categorias.Categorias.Add(categoria);
        return categoria;
    }

    private Platillo Platillo(Categoria categoria, string nombre, int orden, decimal precio = 85m)
    {
        var platillo = Domain.Menu.Platillo.Crear(
            RestauranteId, categoria.Id, new DatosPlatillo(nombre, null, "Rico", orden, ["sal", "limón"]), Ahora);
        _platillos.Platillos.Add(platillo);
        _variantes.Variantes.Add(
            Domain.Menu.Variante.Crear(RestauranteId, platillo.Id, new DatosVariante("Normal", precio, null), Ahora));
        return platillo;
    }

    private async Task AtenderAsync(
        TipoMensajeEntrante tipo, string? texto = null, string? idRespuesta = null, string? idWhatsApp = null)
    {
        var mensaje = MensajeEntranteWhatsApp.Crear(
            RestauranteId, _sucursal.Id, idWhatsApp ?? $"wamid.{Guid.NewGuid():N}", Telefono, Ahora, tipo, texto, idRespuesta, Ahora);
        _bandeja.Mensajes.Add(mensaje);
        await _handler.Handle(new AtenderMensajeWhatsAppCommand(mensaje.Id), CancellationToken.None);
    }

    private Task Texto(string texto) => AtenderAsync(TipoMensajeEntrante.Texto, texto);

    private Task Lista(string id) => AtenderAsync(TipoMensajeEntrante.RespuestaLista, idRespuesta: id);

    private Task Boton(string id, string? idWhatsApp = null) =>
        AtenderAsync(TipoMensajeEntrante.RespuestaBoton, idRespuesta: id, idWhatsApp: idWhatsApp);

    private ConversacionWhatsApp ConversacionPrevia(TimeSpan haceCuanto)
    {
        var conversacion = ConversacionWhatsApp.Iniciar(RestauranteId, _sucursal.Id, Telefono, Ahora - haceCuanto);
        _conversaciones.Agregar(conversacion);
        return conversacion;
    }

    private Variante VarianteDe(Platillo platillo) => _variantes.Variantes.First(v => v.PlatilloId == platillo.Id);

    /// <summary>Carrito con <paramref name="cantidad"/> de la variante, cambiado por última vez hace <paramref name="haceCuanto"/>.</summary>
    private CarritoWhatsApp CarritoPrevio(Variante variante, int cantidad, TimeSpan haceCuanto)
    {
        var carrito = CarritoWhatsApp.Crear(RestauranteId, _sucursal.Id, Telefono, Ahora - haceCuanto);
        carrito.Agregar(variante.Id, cantidad, "wamid.previo", Ahora - haceCuanto);
        _carritos.Agregar(carrito);
        return carrito;
    }

    private static MensajeSalienteWhatsApp.Botones Botones(MensajeSalienteWhatsApp m) => Assert.IsType<MensajeSalienteWhatsApp.Botones>(m);

    private static string Cuerpo(MensajeSalienteWhatsApp m) => m switch
    {
        MensajeSalienteWhatsApp.Texto t => t.Cuerpo,
        MensajeSalienteWhatsApp.Botones b => b.Cuerpo,
        MensajeSalienteWhatsApp.Lista l => l.Cuerpo,
        _ => throw new InvalidOperationException(),
    };

    private const string ResumenPastor = "🛒 Tu carrito:\n2x Pastor · $170.00\nTotal: $170.00";

    private static void AssertCategorias(MensajeSalienteWhatsApp m, Categoria categoria)
    {
        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(m);
        Assert.Equal("Elige una categoría para ver sus platillos.", lista.Cuerpo);
        Assert.Equal([$"cat:{categoria.Id:N}"], lista.Filas.Select(f => f.Id));
    }

    private MensajeSalienteWhatsApp.Texto UnicoTexto() => Assert.IsType<MensajeSalienteWhatsApp.Texto>(Assert.Single(_mensajero.Mensajes));

    [Fact(DisplayName = "023/RF-07: un mensaje que no se encuentra en el ámbito del contexto falla en lugar de quedar pendiente en silencio")]
    public async Task Mensaje_fuera_del_ambito_lanza_y_no_menciona_datos()
    {
        var ajeno = MensajeEntranteWhatsApp.Crear(
            Guid.NewGuid(), Guid.NewGuid(), "wamid.ajeno", Telefono, Ahora, TipoMensajeEntrante.Texto, "secreto", null, Ahora);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _handler.Handle(new AtenderMensajeWhatsAppCommand(ajeno.Id), CancellationToken.None));

        Assert.Contains(ajeno.Id.ToString(), ex.Message);
        Assert.DoesNotContain(Telefono, ex.Message);
        Assert.DoesNotContain("secreto", ex.Message);
        Assert.Equal(EstadoMensajeEntrante.Pendiente, ajeno.Estado);
    }

    [Fact(DisplayName = "023/RF-09: un primer mensaje cualquiera recibe la bienvenida con restaurante, sucursal y URL del aviso y la lista de categorías")]
    public async Task PrimerMensaje_recibe_bienvenida()
    {
        var tacos = Categoria("Tacos", 1);
        Platillo(tacos, "Pastor", 1);
        Categoria("Vacía", 2);

        await Texto("quiero tacos");

        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal(
            "¡Hola! Bienvenido a La Esquina · Centro.\n" +
            "Consulta nuestro Aviso de Privacidad: https://web.test/r/la-esquina/aviso-de-privacidad\n" +
            "Elige una categoría para ver sus platillos.",
            lista.Cuerpo);
        Assert.Equal("Ver categorías", lista.TextoBoton);
        var fila = Assert.Single(lista.Filas);
        Assert.Equal($"cat:{tacos.Id:N}", fila.Id);
        Assert.Equal("Tacos", fila.Titulo);
        var enviado = Assert.Single(_mensajero.Enviados);
        Assert.Equal((RestauranteId, _sucursal.Id, Telefono), (enviado.RestauranteId, enviado.SucursalId, enviado.Telefono));
    }

    [Fact(DisplayName = "023/RF-09: \"hola\" en una conversación vigente también")]
    public async Task Hola_en_conversacion_vigente_recibe_bienvenida()
    {
        Platillo(Categoria("Tacos", 1), "Pastor", 1);
        ConversacionPrevia(TimeSpan.FromMinutes(5));

        await Texto("¡Hola!");

        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Assert.Single(_mensajero.Mensajes));
        Assert.StartsWith("¡Hola! Bienvenido a La Esquina · Centro.", lista.Cuerpo);
    }

    [Fact(DisplayName = "023/RF-09: sin categorías a la venta responde un texto y no una lista vacía")]
    public async Task Sin_categorias_responde_texto()
    {
        Categoria("Vacía", 1);

        await Texto("menú");

        Assert.Equal(
            "¡Hola! Bienvenido a La Esquina · Centro.\n" +
            "Consulta nuestro Aviso de Privacidad: https://web.test/r/la-esquina/aviso-de-privacidad\n" +
            "Por ahora no tenemos platillos disponibles.",
            UnicoTexto().Cuerpo);
    }

    [Fact(DisplayName = "023/RF-11: fuera de horario responde \"Estamos cerrados, abrimos … a las ….\" y no envía lista")]
    public async Task Fuera_de_horario_responde_cerrado()
    {
        Platillo(Categoria("Tacos", 1), "Pastor", 1);
        _sucursales.Horarios.Clear();
        _sucursales.Horarios.AddRange(Semana(TimeOnly.Parse("08:00"), TimeOnly.Parse("10:00")));

        await Texto("hola");

        Assert.Equal("Estamos cerrados, abrimos mañana a las 08:00.", UnicoTexto().Cuerpo);
    }

    [Fact(DisplayName = "023/RF-11: sin próxima apertura \"Estamos cerrados por el momento.\"")]
    public async Task Sin_proxima_apertura_responde_por_el_momento()
    {
        Platillo(Categoria("Tacos", 1), "Pastor", 1);
        SemanaCerrada();

        await Texto("menu");

        Assert.Equal("Estamos cerrados por el momento.", UnicoTexto().Cuerpo);
    }

    [Fact(DisplayName = "023/RF-11: elegir una categoría fuera de horario también")]
    public async Task Seleccion_fuera_de_horario_responde_cerrado()
    {
        var tacos = Categoria("Tacos", 1);
        Platillo(tacos, "Pastor", 1);
        SemanaCerrada();

        await Lista($"cat:{tacos.Id:N}");

        Assert.Equal("Estamos cerrados por el momento.", UnicoTexto().Cuerpo);
    }

    [Fact(DisplayName = "023/RF-12: con la sucursal inactiva responde el texto de inactiva; \"BAJA\" sí se atiende")]
    public async Task Sucursal_inactiva_responde_inactiva_y_baja_si_se_atiende()
    {
        Platillo(Categoria("Tacos", 1), "Pastor", 1);
        _sucursal.Desactivar();

        await Texto("hola");
        await Lista($"cat:{Guid.NewGuid():N}");
        await Texto("BAJA");

        Assert.Equal(
            [TextosBotWhatsApp.Inactiva, TextosBotWhatsApp.Inactiva, TextosBotWhatsApp.Baja],
            _mensajero.Mensajes.Select(m => Assert.IsType<MensajeSalienteWhatsApp.Texto>(m).Cuerpo));
        Assert.Single(_bajas.Bajas);
    }

    [Fact(DisplayName = "023/RF-12: con el restaurante desactivado el bot responde como con la sucursal inactiva; \"BAJA\" sí se atiende")]
    public async Task Restaurante_desactivado_responde_inactiva_y_baja_si_se_atiende()
    {
        Platillo(Categoria("Tacos", 1), "Pastor", 1);
        _restaurante.Desactivar();

        await Texto("hola");
        await Lista($"cat:{Guid.NewGuid():N}");
        await Texto("BAJA");

        Assert.Equal(
            [TextosBotWhatsApp.Inactiva, TextosBotWhatsApp.Inactiva, TextosBotWhatsApp.Baja],
            _mensajero.Mensajes.Select(m => Assert.IsType<MensajeSalienteWhatsApp.Texto>(m).Cuerpo));
        Assert.Single(_bajas.Bajas);
    }

    [Fact(DisplayName = "023/RF-11: el horario es estricto, sin el margen de cierre: cerró hace 5 minutos → cerrado")]
    public async Task Cerro_hace_cinco_minutos_responde_cerrado()
    {
        Platillo(Categoria("Tacos", 1), "Pastor", 1);
        // Ahora es 12:00 en la Ciudad de México; cerró a las 11:55.
        _sucursales.Horarios.Clear();
        _sucursales.Horarios.AddRange(Semana(TimeOnly.Parse("08:00"), TimeOnly.Parse("11:55")));

        await Texto("hola");

        var cuerpo = UnicoTexto().Cuerpo;
        Assert.StartsWith("Estamos cerrados", cuerpo);
    }

    [Fact(DisplayName = "023/RF-13: texto no reconocido en conversación vigente → ayuda")]
    public async Task Texto_no_reconocido_en_conversacion_vigente_responde_ayuda()
    {
        ConversacionPrevia(TimeSpan.FromMinutes(1));

        await Texto("quiero una pizza");

        Assert.Equal(TextosBotWhatsApp.Ayuda, UnicoTexto().Cuerpo);
    }

    [Fact(DisplayName = "023/RF-13: una imagen → ayuda")]
    public async Task Imagen_en_conversacion_vigente_responde_ayuda()
    {
        ConversacionPrevia(TimeSpan.FromMinutes(1));

        await AtenderAsync(TipoMensajeEntrante.Otro);

        Assert.Equal(TextosBotWhatsApp.Ayuda, UnicoTexto().Cuerpo);
    }

    [Fact(DisplayName = "023/RF-14: a los 30 min un texto recibe la bienvenida; una selección vieja se atiende")]
    public async Task Conversacion_vencida_texto_bienvenida_y_seleccion_se_atiende()
    {
        var tacos = Categoria("Tacos", 1);
        Platillo(tacos, "Pastor", 1);
        ConversacionPrevia(TimeSpan.FromMinutes(30));

        await Texto("quiero una pizza");
        await Lista($"cat:{tacos.Id:N}");

        var (bienvenida, platillos) = (
            Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[0]),
            Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[1]));
        Assert.StartsWith("¡Hola! Bienvenido", bienvenida.Cuerpo);
        Assert.Equal("Tacos: elige un platillo.", platillos.Cuerpo);
        Assert.True(Assert.Single(_conversaciones.Conversaciones).EstaVigente(Ahora));
    }

    [Fact(DisplayName = "023/RF-15: elegir una categoría responde la lista de sus platillos con cuerpo \"{categoría}: elige un platillo.\"")]
    public async Task Categoria_responde_lista_de_platillos()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        var bistec = Platillo(tacos, "Bistec", 2);
        _variantes.Variantes.Add(Domain.Menu.Variante.Crear(RestauranteId, bistec.Id, new DatosVariante("Grande", 120m, null), Ahora));

        await Lista($"cat:{tacos.Id:N}");

        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal("Tacos: elige un platillo.", lista.Cuerpo);
        Assert.Equal("Ver platillos", lista.TextoBoton);
        Assert.Equal(
            [$"pla:{pastor.Id:N}", $"pla:{bistec.Id:N}", "volver:cats"], lista.Filas.Select(f => f.Id));
        Assert.Equal("$85.00 · Rico", lista.Filas[0].Descripcion);
        Assert.Equal("Desde $85.00 · Rico", lista.Filas[1].Descripcion);
        Assert.Equal("⬅ Volver a categorías", lista.Filas[2].Titulo);
        Assert.Equal(tacos.Id, Assert.Single(_conversaciones.Conversaciones).CategoriaId);
    }

    [Fact(DisplayName = "023/RF-10: \"cats:2\" y \"plas:{id}:2\" responden la página pedida")]
    public async Task Paginas_de_categorias_y_platillos()
    {
        var categorias = Enumerable.Range(1, 12).Select(i => Categoria($"Cat {i:00}", i)).ToList();
        foreach (var categoria in categorias)
        {
            Platillo(categoria, "P", 1);
        }

        foreach (var i in Enumerable.Range(1, 12))
        {
            Platillo(categorias[0], $"Plato {i:00}", i + 1);
        }

        await Lista("cats:2");
        await Lista($"plas:{categorias[0].Id:N}:2");

        var paginaCategorias = Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[0]);
        Assert.Equal(
            ["Cat 10", "Cat 11", "Cat 12", "⬅ Volver al inicio"], paginaCategorias.Filas.Select(f => f.Titulo));
        Assert.Equal("cats:1", paginaCategorias.Filas[^1].Id);
        var paginaPlatillos = Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[1]);
        Assert.Equal("Plato 08", paginaPlatillos.Filas[0].Titulo);
        Assert.Equal("volver:cats", paginaPlatillos.Filas[^1].Id);
        Assert.Equal(categorias[0].Id, Assert.Single(_conversaciones.Conversaciones).CategoriaId);
    }

    [Fact(DisplayName = "023/RF-17: elegir un platillo responde el texto del detalle y los botones Ver platillos / Ver categorías")]
    public async Task Platillo_responde_detalle_y_botones()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);

        await Lista($"pla:{pastor.Id:N}");

        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.Equal("*Pastor*\nRico\nIncluye: sal, limón\n$85.00", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(_mensajero.Mensajes[1]);
        Assert.Equal("¿Qué quieres hacer?", botones.Cuerpo);
        Assert.Equal(
            [
                new BotonRespuesta($"agr:{pastor.Id:N}", "Agregar"),
                new BotonRespuesta($"plas:{tacos.Id:N}:1", "Ver platillos"),
                new BotonRespuesta("volver:cats", "Ver categorías"),
            ],
            botones.Opciones);
        Assert.Equal(tacos.Id, Assert.Single(_conversaciones.Conversaciones).CategoriaId);
    }

    [Fact(DisplayName = "024/RF-01: el detalle de un platillo pedible lleva Agregar, Ver platillos y Ver categorías en ese orden")]
    public async Task Detalle_pedible_lleva_agregar_primero()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);

        await Lista($"pla:{pastor.Id:N}");

        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(_mensajero.Mensajes[1]);
        Assert.Equal("¿Qué quieres hacer?", botones.Cuerpo);
        Assert.Equal(["Agregar", "Ver platillos", "Ver categorías"], botones.Opciones.Select(b => b.Titulo));
        Assert.Equal($"agr:{pastor.Id:N}", botones.Opciones[0].Id);
    }

    [Fact(DisplayName = "026/RF-01: el detalle de un platillo con grupo obligatorio muestra Agregar y \"¿Qué quieres hacer?\"")]
    public async Task Detalle_con_grupo_obligatorio_lleva_agregar()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Salsa", 1, 1), Ahora);
        _grupos.Agregar(grupo);
        _opciones.Agregar(OpcionModificador.Crear(RestauranteId, grupo.Id, new DatosOpcionModificador("Roja", 0m, 1), Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, pastor.Id, Ahora));

        await Lista($"pla:{pastor.Id:N}");

        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(_mensajero.Mensajes[1]);
        Assert.Equal("¿Qué quieres hacer?", botones.Cuerpo);
        Assert.Equal(["Agregar", "Ver platillos", "Ver categorías"], botones.Opciones.Select(b => b.Titulo));
        Assert.Equal($"agr:{pastor.Id:N}", botones.Opciones[0].Id);
    }

    [Fact(DisplayName = "023/RF-18: elegir un platillo o categoría ya no disponible → \"Eso ya no está disponible.\" y la lista de categorías")]
    public async Task Seleccion_no_disponible_responde_aviso_y_categorias()
    {
        var tacos = Categoria("Tacos", 1);
        Platillo(tacos, "Pastor", 1);
        var agotado = Platillo(tacos, "Agotado", 2);
        _disponibilidad.PlatillosAgotados.Add(
            PlatilloAgotado.Crear(RestauranteId, _sucursal.Id, agotado.Id, Guid.NewGuid(), Ahora));

        await Lista($"pla:{agotado.Id:N}");
        await Lista($"cat:{Guid.NewGuid():N}");
        await Lista($"plas:{Guid.NewGuid():N}:1");

        Assert.Equal(6, _mensajero.Mensajes.Count);
        for (var i = 0; i < 6; i += 2)
        {
            Assert.Equal("Eso ya no está disponible.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[i]).Cuerpo);
            var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[i + 1]);
            Assert.Equal([$"cat:{tacos.Id:N}"], lista.Filas.Select(f => f.Id));
        }
    }

    [Fact(DisplayName = "023/RF-20: \"BAJA\" registra la baja, termina la conversación y responde el texto exacto; repetirla no falla")]
    public async Task Baja_registra_termina_y_responde()
    {
        ConversacionPrevia(TimeSpan.FromMinutes(1));

        await Texto("¡Baja!");
        await Texto("baja");

        Assert.Equal(
            "Listo, ya no te enviaremos avisos de esta sucursal. Si vuelves a escribirnos para hacer un pedido, los reactivaremos.",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal(2, _mensajero.Mensajes.Count);
        var baja = Assert.Single(_bajas.Bajas);
        Assert.Equal((_sucursal.Id, Telefono), (baja.SucursalId, baja.Telefono));
        Assert.True(Assert.Single(_conversaciones.Conversaciones).Terminada);
    }

    [Fact(DisplayName = "023/RF-07: el mensaje queda Procesado tras atenderlo")]
    public async Task Mensaje_queda_procesado()
    {
        await Texto("hola");

        var mensaje = Assert.Single(_bandeja.Mensajes);
        Assert.Equal(EstadoMensajeEntrante.Procesado, mensaje.Estado);
        Assert.Equal(Ahora, mensaje.ProcesadoEn);
        Assert.Equal(1, _conversaciones.GuardadosLlamados);
        Assert.Equal(Ahora, Assert.Single(_conversaciones.Conversaciones).UltimaActividad);
    }

    [Fact(DisplayName = "024/RF-07: atender un mensaje guarda también el carrito nuevo, agregado al repositorio")]
    public async Task Atender_guarda_el_carrito_nuevo()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);

        await Boton(PaginadorListasWhatsApp.IdCantidad(VarianteDe(pastor).Id, 2));

        var carrito = Assert.Single(_carritos.Carritos);
        Assert.Equal(2, Assert.Single(carrito.Lineas).Cantidad);
        Assert.Equal(1, _carritos.GuardadosLlamados);
        Assert.Equal("2x Pastor agregado. Tu carrito: 2 artículos · $170.00", Botones(Assert.Single(_mensajero.Mensajes)).Cuerpo);
    }

    [Fact(DisplayName = "024/RF-04: «Agregar» en el detalle pregunta la cantidad y la conversación queda esperándola")]
    public async Task Agregar_pregunta_cantidad()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);

        await Boton(PaginadorListasWhatsApp.IdAgregar(pastor.Id));

        Assert.Equal(
            "¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.", Botones(Assert.Single(_mensajero.Mensajes)).Cuerpo);
        Assert.Equal(VarianteDe(pastor).Id, Assert.Single(_conversaciones.Conversaciones).VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-05: con la espera vigente, «3» y «tres» escritos agregan esa cantidad")]
    public async Task Cantidad_escrita_con_espera_agrega()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var conversacion = ConversacionPrevia(TimeSpan.FromMinutes(1));
        conversacion.EsperarCantidad(VarianteDe(pastor).Id);

        await Texto("3");
        conversacion.EsperarCantidad(VarianteDe(pastor).Id);
        await Texto("Tres");

        Assert.Equal(6, Assert.Single(Assert.Single(_carritos.Carritos).Lineas).Cantidad);
        Assert.Equal("3x Pastor agregado. Tu carrito: 3 artículos · $255.00", Cuerpo(_mensajero.Mensajes[0]));
        Assert.Null(conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-06: mientras espera la cantidad, un texto que no es cantidad o un 0 re-preguntan con botones y siguen esperando")]
    public async Task Texto_no_cantidad_con_espera_repregunta()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var variante = VarianteDe(pastor);
        var conversacion = ConversacionPrevia(TimeSpan.FromMinutes(1));
        conversacion.EsperarCantidad(variante.Id);

        await Texto("quiero muchos");
        await Texto("0");
        await AtenderAsync(TipoMensajeEntrante.Otro);

        Assert.Equal(3, _mensajero.Mensajes.Count);
        Assert.All(_mensajero.Mensajes, m =>
        {
            var botones = Botones(m);
            Assert.Equal("Escribe un número del 1 al 99.", botones.Cuerpo);
            Assert.Equal(["1", "2", "3"], botones.Opciones.Select(o => o.Titulo));
            Assert.Equal(PaginadorListasWhatsApp.IdCantidad(variante.Id, 1), botones.Opciones[0].Id);
        });
        Assert.Equal(variante.Id, conversacion.VarianteEnEspera);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "024/RF-13: «Ver carrito» y «CARRITO» responden el resumen y los tres botones («Agregar más», «Editar carrito» y «Terminar pedido»)")]
    public async Task Ver_carrito_responde_resumen()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(10));
        var conversacion = ConversacionPrevia(TimeSpan.FromMinutes(1));
        conversacion.EsperarCantidad(VarianteDe(pastor).Id);

        await Boton(PaginadorListasWhatsApp.IdVerCarrito);
        await Texto("¡Carrito!");

        Assert.Equal(4, _mensajero.Mensajes.Count);
        for (var i = 0; i < 4; i += 2)
        {
            Assert.Equal(ResumenPastor, Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[i]).Cuerpo);
            var botones = Botones(_mensajero.Mensajes[i + 1]);
            Assert.Equal("¿Qué quieres hacer?", botones.Cuerpo);
            Assert.Equal(
                [
                    new BotonRespuesta("volver:cats", "Agregar más"),
                    new BotonRespuesta("editar", "Editar carrito"),
                    new BotonRespuesta("terminar", "Terminar pedido"),
                ],
                botones.Opciones);
        }

        Assert.Null(conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RF-13: «CARRITO» con la conversación caducada y el carrito vigente responde el resumen")]
    public async Task Carrito_con_conversacion_caducada_responde_resumen()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(90));
        ConversacionPrevia(TimeSpan.FromMinutes(45));

        await Texto("CARRITO");

        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.Equal(ResumenPastor, Cuerpo(_mensajero.Mensajes[0]));
        Assert.Equal("¿Qué quieres hacer?", Botones(_mensajero.Mensajes[1]).Cuerpo);
    }

    private const string Peticion = "Para identificar tu pedido al recogerlo, por favor escribe tu nombre.";

    /// <summary>Carrito vigente con 2 Pastor, en <see cref="PasoCierreWhatsApp.EsperandoNombre"/>, y conversación vigente.</summary>
    private CarritoWhatsApp CarritoEsperandoNombre(Variante variante)
    {
        var carrito = CarritoPrevio(variante, 2, TimeSpan.FromMinutes(10));
        carrito.EsperarNombre();
        ConversacionPrevia(TimeSpan.FromMinutes(1));
        return carrito;
    }

    /// <summary>Carrito vigente con 2 Pastor y el resumen final (versión 1) mostrado a nombre de Ana; conversación vigente.</summary>
    private CarritoWhatsApp CarritoConResumen(Variante variante)
    {
        var carrito = CarritoPrevio(variante, 2, TimeSpan.FromMinutes(10));
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [carrito.Lineas.Single().Id] = 85m });
        ConversacionPrevia(TimeSpan.FromMinutes(1));
        return carrito;
    }

    /// <summary>Ahora son las 12:00 en la Ciudad de México: la sucursal cerró hace <paramref name="minutos"/> minutos.</summary>
    private void CerradaHace(int minutos)
    {
        _sucursales.Horarios.Clear();
        _sucursales.Horarios.AddRange(Semana(TimeOnly.Parse("08:00"), new TimeOnly(12, 0).AddMinutes(-minutos)));
    }

    [Fact(DisplayName = "025/RF-01: «Terminar pedido» y TERMINAR piden el nombre (ya no el aviso de cierre próximo de la 024/RF-15) y conservan el carrito")]
    public async Task Terminar_pide_el_nombre()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(10));

        await Boton(PaginadorListasWhatsApp.IdTerminar);
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
        carrito.ReiniciarCierre();
        await Texto("TERMINAR");

        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.All(_mensajero.Mensajes, m => Assert.Equal(Peticion, Assert.IsType<MensajeSalienteWhatsApp.Texto>(m).Cuerpo));
        Assert.DoesNotContain(_mensajero.Mensajes, m => Cuerpo(m).Contains("muy pronto"));
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
        Assert.Same(carrito, Assert.Single(_carritos.Carritos));
        Assert.Equal(2, Assert.Single(carrito.Lineas).Cantidad);
    }

    [Fact(DisplayName = "025/RF-03: con la conversación vigente y esperando nombre, «Ana» muestra el resumen final")]
    public async Task Nombre_con_conversacion_vigente_muestra_el_resumen_final()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoEsperandoNombre(VarianteDe(pastor));

        await Texto("Ana");

        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.Equal(
            "🧾 Tu pedido en Centro:\n2x Pastor · $170.00\nTotal: $170.00\nIVA incluido: $23.45\nPago al recoger en caja.\n" +
            "A nombre de: Ana\nAl confirmar aceptas nuestro Aviso de Privacidad: https://web.test/r/la-esquina/aviso-de-privacidad",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal(
            [PaginadorListasWhatsApp.IdConfirmar(carrito.Id, 1), "volver:cats", "editar"],
            Botones(_mensajero.Mensajes[1]).Opciones.Select(o => o.Id));
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Assert.Equal("Ana", carrito.NombreCliente);
    }

    [Fact(DisplayName = "025/RF-03: esperando nombre, «Ana María O’Neil» se toma como nombre; un número escrito es un nombre inválido y sigue esperando")]
    public async Task Nombre_con_apostrofo_y_numero_invalido()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoEsperandoNombre(VarianteDe(pastor));

        await Texto("3");
        Assert.Equal("Escribe tu nombre con letras, de 3 a 80 caracteres.", UnicoTexto().Cuerpo);
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);

        await Texto("  Ana María O’Neil ");

        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Assert.Equal("Ana María O’Neil", carrito.NombreCliente);
        Assert.StartsWith("🧾 Tu pedido en Centro:", Cuerpo(_mensajero.Mensajes[1]));
    }

    [Fact(DisplayName = "025/RF-03: con la conversación caducada, «Ana» recibe la bienvenida y el carrito deja de esperar")]
    public async Task Nombre_con_conversacion_caducada_recibe_la_bienvenida()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(10));
        carrito.EsperarNombre();
        ConversacionPrevia(TimeSpan.FromMinutes(31));

        await Texto("Ana");

        Assert.StartsWith("¡Hola! Bienvenido", Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Null(carrito.NombreCliente);
    }

    [Fact(DisplayName = "025/RF-04: esperando nombre, «hola» repite la petición; «Menú», «Carrito», una categoría y «Ver carrito» se atienden como en la 024 y dejan Ninguno")]
    public async Task Esperando_nombre_comandos_y_saludo()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        var carrito = CarritoEsperandoNombre(VarianteDe(pastor));

        await Texto("¡Hola!");
        Assert.Equal(Peticion, UnicoTexto().Cuerpo);
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
        Assert.Null(carrito.NombreCliente);

        _mensajero.Enviados.Clear();
        await Texto("Menú");
        Assert.StartsWith("¡Hola! Bienvenido", Cuerpo(_mensajero.Mensajes[0]));
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);

        _mensajero.Enviados.Clear();
        carrito.EsperarNombre();
        await Texto("Carrito");
        Assert.Equal(ResumenPastor, Cuerpo(_mensajero.Mensajes[0]));
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);

        _mensajero.Enviados.Clear();
        carrito.EsperarNombre();
        await Lista($"cat:{tacos.Id:N}");
        Assert.Equal("Tacos: elige un platillo.", Cuerpo(Assert.Single(_mensajero.Mensajes)));
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);

        _mensajero.Enviados.Clear();
        carrito.EsperarNombre();
        await Boton(PaginadorListasWhatsApp.IdVerCarrito);
        Assert.Equal(ResumenPastor, Cuerpo(_mensajero.Mensajes[0]));
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Null(carrito.NombreCliente);
    }

    [Fact(DisplayName = "025/RF-04: un botón con id malformado recibe la ayuda y no se toma como nombre")]
    public async Task Boton_malformado_recibe_la_ayuda()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoEsperandoNombre(VarianteDe(pastor));

        await AtenderAsync(TipoMensajeEntrante.RespuestaBoton, texto: "Ana López", idRespuesta: "no-existe:123");

        Assert.Equal(TextosBotWhatsApp.Ayuda, UnicoTexto().Cuerpo);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Null(carrito.NombreCliente);
    }

    [Fact(DisplayName = "025/RF-12: «Agregar más» del resumen final muestra las categorías y deja el cierre en Ninguno; después «Terminar pedido» pide el nombre otra vez")]
    public async Task Agregar_mas_reinicia_el_cierre()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        var carrito = CarritoConResumen(VarianteDe(pastor));

        await Boton("volver:cats");

        AssertCategorias(Assert.Single(_mensajero.Mensajes), tacos);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, carrito.PasoCierre);
        Assert.Null(Assert.Single(carrito.Lineas).PrecioMostrado);

        await Boton(PaginadorListasWhatsApp.IdTerminar);

        var peticion = Botones(_mensajero.Mensajes[1]);
        Assert.Equal(Peticion, peticion.Cuerpo);
        Assert.Equal([new BotonRespuesta("usar-nombre", "Usar Ana")], peticion.Opciones);
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-12: ver una categoría desde ResumenMostrado conserva el resumen vigente")]
    public async Task Categoria_desde_el_resumen_lo_conserva()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        var carrito = CarritoConResumen(VarianteDe(pastor));

        await Lista($"cat:{tacos.Id:N}");
        await Boton(PaginadorListasWhatsApp.IdConfirmar(carrito.Id, 1));

        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Assert.Equal(1, carrito.VersionResumen);
        Assert.Equal(new CerrarPedidoWhatsAppCommand(Telefono, carrito.Id, 1, "la-esquina"), Assert.Single(_emisor.Peticiones));
    }

    [Fact(DisplayName = "025/RF-14: cerrada hace 20 min, Terminar, el nombre y Confirmar funcionan; cerrada hace 40 min responden el cerrado y el carrito conserva su paso")]
    public async Task Margen_de_cierre_para_las_acciones_de_cierre()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(10));
        ConversacionPrevia(TimeSpan.FromMinutes(1));
        CerradaHace(20);

        await Texto("terminar");
        Assert.Equal(Peticion, Cuerpo(_mensajero.Mensajes[^1]));
        await Texto("Ana");
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        await Boton(PaginadorListasWhatsApp.IdConfirmar(carrito.Id, 1));
        Assert.StartsWith("✅ Pedido #7 confirmado", Cuerpo(_mensajero.Mensajes[^1]));
        Assert.Equal(new CerrarPedidoWhatsAppCommand(Telefono, carrito.Id, 1, "la-esquina"), Assert.Single(_emisor.Peticiones));

        _mensajero.Enviados.Clear();
        CerradaHace(40);
        carrito.ReiniciarCierre();
        carrito.EsperarNombre();
        await Texto("terminar");
        await Texto("Beto");
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
        await Boton("usar-nombre");
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
        carrito.MostrarResumen("Ana", new Dictionary<Guid, decimal> { [carrito.Lineas.Single().Id] = 85m });
        await Boton(PaginadorListasWhatsApp.IdConfirmar(carrito.Id, 2));

        Assert.Equal(4, _mensajero.Mensajes.Count);
        Assert.All(_mensajero.Mensajes, m => Assert.StartsWith("Estamos cerrados", Assert.IsType<MensajeSalienteWhatsApp.Texto>(m).Cuerpo));
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
        Assert.Equal("Ana", carrito.NombreCliente);
        Assert.Single(_emisor.Peticiones);
    }

    [Fact(DisplayName = "025/RF-14: fuera de horario, CARRITO sigue respondiendo el cerrado")]
    public async Task Fuera_de_horario_carrito_responde_cerrado()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoEsperandoNombre(VarianteDe(pastor));
        CerradaHace(20);

        await Texto("CARRITO");
        await Texto("hola");

        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.All(_mensajero.Mensajes, m => Assert.StartsWith("Estamos cerrados", Assert.IsType<MensajeSalienteWhatsApp.Texto>(m).Cuerpo));
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-17: con la sucursal inactiva, Confirmar responde el texto de inactiva y no registra")]
    public async Task Sucursal_inactiva_confirmar_no_registra()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoConResumen(VarianteDe(pastor));
        _sucursal.Desactivar();

        await Boton(PaginadorListasWhatsApp.IdConfirmar(carrito.Id, 1));

        Assert.Equal(TextosBotWhatsApp.Inactiva, UnicoTexto().Cuerpo);
        Assert.Empty(_emisor.Peticiones);
        Assert.Empty(_almacenPedidos.Pedidos);
        Assert.Same(carrito, Assert.Single(_carritos.Carritos));
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
    }

    [Fact(DisplayName = "024/RF-16: ver o terminar con carrito vacío o caducado responde «Tu carrito está vacío.» y las categorías")]
    public async Task Carrito_vacio_o_caducado()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);

        await Boton(PaginadorListasWhatsApp.IdVerCarrito);
        await Texto("terminar");
        CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromHours(2));
        await Texto("carrito");
        await Boton(PaginadorListasWhatsApp.IdTerminar);

        Assert.Equal(8, _mensajero.Mensajes.Count);
        for (var i = 0; i < 8; i += 2)
        {
            Assert.Equal("Tu carrito está vacío.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[i]).Cuerpo);
            AssertCategorias(_mensajero.Mensajes[i + 1], tacos);
        }
    }

    [Fact(DisplayName = "024/RF-12: fuera de horario un texto no reconocido responde el cerrado")]
    public async Task Fuera_de_horario_texto_no_reconocido_responde_cerrado()
    {
        Platillo(Categoria("Tacos", 1), "Pastor", 1);
        ConversacionPrevia(TimeSpan.FromMinutes(1));
        SemanaCerrada();

        await Texto("quiero una pizza");

        Assert.Equal("Estamos cerrados por el momento.", UnicoTexto().Cuerpo);
    }

    [Fact(DisplayName = "024/RF-12: fuera de horario, Agregar, una cantidad escrita, CARRITO y Terminar responden el cerrado, sin cambiar el carrito y borrando la espera; CANCELAR sí vacía")]
    public async Task Fuera_de_horario_comandos_del_carrito()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        var variante = VarianteDe(pastor);
        var carrito = CarritoPrevio(variante, 2, TimeSpan.FromMinutes(10));
        var conversacion = ConversacionPrevia(TimeSpan.FromMinutes(1));
        SemanaCerrada();

        conversacion.EsperarCantidad(variante.Id);
        await Boton(PaginadorListasWhatsApp.IdAgregar(pastor.Id));
        Assert.Null(conversacion.VarianteEnEspera);
        conversacion.EsperarCantidad(variante.Id);
        await Texto("3");
        Assert.Null(conversacion.VarianteEnEspera);
        await Boton(PaginadorListasWhatsApp.IdCantidad(variante.Id, 1));
        await Lista(PaginadorListasWhatsApp.IdVariante(variante.Id));
        await Texto("CARRITO");
        await Boton(PaginadorListasWhatsApp.IdVerCarrito);
        await Boton(PaginadorListasWhatsApp.IdTerminar);
        await Texto("terminar");

        Assert.Equal(8, _mensajero.Mensajes.Count);
        Assert.All(_mensajero.Mensajes, m =>
            Assert.Equal("Estamos cerrados por el momento.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(m).Cuerpo));
        Assert.Equal(2, Assert.Single(carrito.Lineas).Cantidad);
        Assert.Null(conversacion.VarianteEnEspera);

        await Texto("cancelar");

        Assert.Equal("Listo, vacié tu carrito.", Cuerpo(_mensajero.Mensajes[8]));
        AssertCategorias(_mensajero.Mensajes[9], tacos);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "024/RF-18: la bienvenida con carrito vigente envía la lista y después el recordatorio con Ver carrito y Terminar pedido; sin carrito, sólo la lista")]
    public async Task Bienvenida_con_recordatorio()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);

        await Texto("hola");
        Assert.IsType<MensajeSalienteWhatsApp.Lista>(Assert.Single(_mensajero.Mensajes));

        var caducado = CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromHours(3));
        await Texto("menú");
        Assert.Equal(2, _mensajero.Mensajes.Count);
        _carritos.Quitar(caducado);

        CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(10));
        await Texto("hola");

        Assert.Equal(4, _mensajero.Mensajes.Count);
        Assert.StartsWith("¡Hola! Bienvenido", Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[2]).Cuerpo);
        var recordatorio = Botones(_mensajero.Mensajes[3]);
        Assert.Equal("Tienes 2 artículos en tu carrito ($170.00).", recordatorio.Cuerpo);
        Assert.Equal(
            [new BotonRespuesta("carrito", "Ver carrito"), new BotonRespuesta("terminar", "Terminar pedido")],
            recordatorio.Opciones);
    }

    [Fact(DisplayName = "024/RF-19: CANCELAR vacía el carrito, borra la espera y responde «Listo, vacié tu carrito.» y las categorías, también con carrito vacío")]
    public async Task Cancelar_vacia_el_carrito()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(10));
        var conversacion = ConversacionPrevia(TimeSpan.FromMinutes(1));
        conversacion.EsperarCantidad(VarianteDe(pastor).Id);

        await Texto("¡Cancelar!");
        await Texto("CANCELAR");

        Assert.Empty(_carritos.Carritos);
        Assert.Null(conversacion.VarianteEnEspera);
        Assert.Equal(4, _mensajero.Mensajes.Count);
        for (var i = 0; i < 4; i += 2)
        {
            Assert.Equal("Listo, vacié tu carrito.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[i]).Cuerpo);
            AssertCategorias(_mensajero.Mensajes[i + 1], tacos);
        }
    }

    [Fact(DisplayName = "024/RF-20: BAJA vacía el carrito y responde el texto de la 023")]
    public async Task Baja_vacia_el_carrito()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(10));

        await Texto("baja");

        Assert.Empty(_carritos.Carritos);
        Assert.Equal(TextosBotWhatsApp.Baja, UnicoTexto().Cuerpo);
        Assert.Single(_bajas.Bajas);
    }

    [Fact(DisplayName = "024/RF-21: la ayuda lista MENÚ, CARRITO, CANCELAR y BAJA")]
    public async Task Ayuda_lista_los_comandos()
    {
        ConversacionPrevia(TimeSpan.FromMinutes(1));

        await Texto("quiero una pizza");
        await Texto("4");

        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.All(_mensajero.Mensajes, m => Assert.Equal(
            "No entendí tu mensaje. Escribe MENÚ para ver el menú, CARRITO para ver tu carrito, CANCELAR para vaciarlo o BAJA para dejar de recibir avisos.",
            Assert.IsType<MensajeSalienteWhatsApp.Texto>(m).Cuerpo));
    }

    [Fact(DisplayName = "024/RF-05: un «4» con la conversación caducada recibe la bienvenida y no agrega")]
    public async Task Cuatro_con_conversacion_caducada_recibe_bienvenida()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var carrito = CarritoPrevio(VarianteDe(pastor), 2, TimeSpan.FromMinutes(90));
        var conversacion = ConversacionPrevia(TimeSpan.FromMinutes(31));
        conversacion.EsperarCantidad(VarianteDe(pastor).Id);

        await Texto("4");

        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.StartsWith("¡Hola! Bienvenido", Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[0]).Cuerpo);
        Assert.Equal("Tienes 2 artículos en tu carrito ($170.00).", Botones(_mensajero.Mensajes[1]).Cuerpo);
        Assert.Equal(2, Assert.Single(carrito.Lineas).Cantidad);
        Assert.Null(conversacion.VarianteEnEspera);
    }

    [Fact(DisplayName = "024/RNF-03: atender dos veces el mismo mensaje (cant: y «3» escrito) suma una sola vez y reenvía la confirmación")]
    public async Task Reintento_del_mismo_mensaje_no_suma_dos_veces()
    {
        var pastor = Platillo(Categoria("Tacos", 1), "Pastor", 1);
        var variante = VarianteDe(pastor);
        var cant = PaginadorListasWhatsApp.IdCantidad(variante.Id, 2);

        await Boton(cant, "wamid.boton");
        await Boton(cant, "wamid.boton");

        var carrito = Assert.Single(_carritos.Carritos);
        Assert.Equal(2, Assert.Single(carrito.Lineas).Cantidad);
        Assert.Equal(2, _mensajero.Mensajes.Count);
        Assert.All(_mensajero.Mensajes, m =>
            Assert.Equal("2x Pastor agregado. Tu carrito: 2 artículos · $170.00", Botones(m).Cuerpo));

        var conversacion = Assert.Single(_conversaciones.Conversaciones);
        conversacion.EsperarCantidad(variante.Id);
        await AtenderAsync(TipoMensajeEntrante.Texto, "3", idWhatsApp: "wamid.texto");
        // El reintento llega con la espera ya borrada por el primer intento.
        Assert.Null(conversacion.VarianteEnEspera);
        await AtenderAsync(TipoMensajeEntrante.Texto, "3", idWhatsApp: "wamid.texto");

        Assert.Equal(5, Assert.Single(carrito.Lineas).Cantidad);
        Assert.Equal(5, _mensajero.Mensajes.Count);
        Assert.Equal("3x Pastor agregado. Tu carrito: 5 artículos · $425.00", Cuerpo(_mensajero.Mensajes[2]));
        Assert.Equal("🛒 Tu carrito:\n5x Pastor · $425.00\nTotal: $425.00", Cuerpo(_mensajero.Mensajes[3]));
        Assert.Equal(["Agregar más", "Editar carrito", "Terminar pedido"], Botones(_mensajero.Mensajes[4]).Opciones.Select(o => o.Titulo));
    }

    private const string TextoEleccionTerminada = "Esa elección ya terminó. Vuelve a tocar «Agregar» en el platillo.";

    private sealed record PlatilloConSalsas(
        Platillo Pastor, Platillo Otro, Categoria Tacos, GrupoModificadores Grupo,
        OpcionModificador Roja, OpcionModificador Verde, OpcionModificador Habanero);

    /// <summary>Platillo con el grupo «Salsa» (Elige 1 a 2) de tres opciones y otro platillo sin grupos.</summary>
    private PlatilloConSalsas ConSalsas()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        var otro = Platillo(tacos, "Suadero", 2);
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Salsa", 1, 2), Ahora);
        _grupos.Agregar(grupo);
        OpcionModificador Opcion(string nombre, int orden)
        {
            var opcion = OpcionModificador.Crear(RestauranteId, grupo.Id, new DatosOpcionModificador(nombre, 0m, orden), Ahora);
            _opciones.Agregar(opcion);
            return opcion;
        }

        var roja = Opcion("Roja", 1);
        var verde = Opcion("Verde", 2);
        var habanero = Opcion("Habanero", 3);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, pastor.Id, Ahora));
        return new PlatilloConSalsas(pastor, otro, tacos, grupo, roja, verde, habanero);
    }

    /// <summary>«Agregar» + tocar «Roja»: la elección queda a medias en el grupo «Salsa»; limpia lo enviado.</summary>
    private async Task EleccionConRojaAsync(PlatilloConSalsas m)
    {
        await Lista($"agr:{m.Pastor.Id:N}");
        await Lista(PaginadorListasWhatsApp.IdOpcion(m.Roja.Id));
        _mensajero.Enviados.Clear();
    }

    [Fact(DisplayName = "026/RF-10: texto libre (también un número) mientras se eligen opciones reenvía el grupo en curso y conserva la elección")]
    public async Task Texto_libre_con_eleccion_en_grupo_reenvia_el_grupo()
    {
        var m = ConSalsas();
        await EleccionConRojaAsync(m);

        foreach (var texto in new[] { "quiero algo más", "2" })
        {
            _mensajero.Enviados.Clear();
            await Texto(texto);

            var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Assert.Single(_mensajero.Mensajes));
            Assert.Equal("Salsa: Elige 1 a 2\nLlevas 1: Roja", lista.Cuerpo);
            var conversacion = Assert.Single(_conversaciones.Conversaciones);
            Assert.Equal(m.Grupo.Id, conversacion.GrupoEnCurso);
            Assert.Equal([m.Roja.Id], conversacion.OpcionesElegidas);
        }

        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "026/RF-10: si la variante salió del menú a mitad de la elección, un texto responde \"Eso ya no está disponible.\" y las categorías")]
    public async Task Texto_con_variante_fuera_del_menu_responde_no_disponible()
    {
        var m = ConSalsas();
        await EleccionConRojaAsync(m);
        _variantes.Variantes.RemoveAll(v => v.PlatilloId == m.Pastor.Id);

        await Texto("quiero algo más");

        Assert.Equal("Eso ya no está disponible.", UnicoTexto0().Cuerpo);
        Assert.IsType<MensajeSalienteWhatsApp.Lista>(_mensajero.Mensajes[1]);
        Assert.Null(Assert.Single(_conversaciones.Conversaciones).VarianteEnEspera);
    }

    private MensajeSalienteWhatsApp.Texto UnicoTexto0() => Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[0]);

    [Fact(DisplayName = "026/RF-07: al llegar al máximo del último grupo el bot pregunta la cantidad y conserva las opciones")]
    public async Task Completar_los_grupos_pregunta_la_cantidad()
    {
        var m = ConSalsas();
        await EleccionConRojaAsync(m);

        await Lista(PaginadorListasWhatsApp.IdOpcion(m.Verde.Id));

        var botones = Botones(Assert.Single(_mensajero.Mensajes));
        Assert.Equal("¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.", botones.Cuerpo);
        Assert.Equal(PaginadorListasWhatsApp.IdCantidad(VarianteDe(m.Pastor).Id, 1), botones.Opciones[0].Id);
        var conversacion = Assert.Single(_conversaciones.Conversaciones);
        Assert.True(conversacion.GrupoEnCurso is null && conversacion.VarianteEnEspera == VarianteDe(m.Pastor).Id);
        Assert.Equal([m.Roja.Id, m.Verde.Id], conversacion.OpcionesElegidas);
    }

    [Fact(DisplayName = "026/RF-10: un doble toque (opción que llena el grupo, Listo, Volver a elegir o página) con la elección esperando la cantidad vuelve a preguntarla y conserva las opciones")]
    public async Task Doble_toque_con_eleccion_esperando_cantidad_repregunta_y_conserva()
    {
        var m = ConSalsas();
        await EleccionConRojaAsync(m);
        await Lista(PaginadorListasWhatsApp.IdOpcion(m.Verde.Id));
        var conversacion = Assert.Single(_conversaciones.Conversaciones);

        foreach (var id in new[]
                 {
                     PaginadorListasWhatsApp.IdOpcion(m.Verde.Id), PaginadorListasWhatsApp.IdOpcion(m.Habanero.Id),
                     PaginadorListasWhatsApp.IdListo(m.Grupo.Id), PaginadorListasWhatsApp.IdRehacer(m.Grupo.Id),
                     PaginadorListasWhatsApp.IdPaginaOpciones(m.Grupo.Id, 2),
                 })
        {
            _mensajero.Enviados.Clear();

            await Lista(id);

            var botones = Botones(Assert.Single(_mensajero.Mensajes));
            Assert.Equal("¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.", botones.Cuerpo);
            Assert.Null(conversacion.GrupoEnCurso);
            Assert.Equal(VarianteDe(m.Pastor).Id, conversacion.VarianteEnEspera);
            Assert.Equal([m.Roja.Id, m.Verde.Id], conversacion.OpcionesElegidas);
            Assert.Empty(_carritos.Carritos);
        }

        await Boton(PaginadorListasWhatsApp.IdCantidad(VarianteDe(m.Pastor).Id, 1));
        Assert.Equal([m.Roja.Id, m.Verde.Id], Assert.Single(Assert.Single(_carritos.Carritos).Lineas).OpcionIds);
        Assert.Null(conversacion.VarianteEnEspera);
    }

    [Theory(DisplayName = "026/RF-11: CARRITO, otra categoría, otro platillo, CANCELAR o el saludo a mitad de la elección descartan la elección; luego un toque de opción responde \"Esa elección ya terminó…\"")]
    [InlineData("CARRITO")]
    [InlineData("cat")]
    [InlineData("pla")]
    [InlineData("CANCELAR")]
    [InlineData("hola")]
    public async Task Descartar_la_eleccion_a_mitad(string accion)
    {
        var m = ConSalsas();
        await EleccionConRojaAsync(m);

        switch (accion)
        {
            case "cat": await Lista($"cat:{m.Tacos.Id:N}"); break;
            case "pla": await Lista($"pla:{m.Otro.Id:N}"); break;
            default: await Texto(accion); break;
        }

        Assert.Null(Assert.Single(_conversaciones.Conversaciones).VarianteEnEspera);
        _mensajero.Enviados.Clear();

        await Lista(PaginadorListasWhatsApp.IdOpcion(m.Verde.Id));

        Assert.Equal(TextoEleccionTerminada, UnicoTexto0().Cuerpo);
        AssertCategorias(_mensajero.Mensajes[1], m.Tacos);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "026/RF-12: un toque de opción con la conversación caducada responde \"Esa elección ya terminó…\" + categorías")]
    public async Task Toque_con_conversacion_caducada_responde_terminada()
    {
        var m = ConSalsas();
        foreach (var id in new[]
                 {
                     PaginadorListasWhatsApp.IdOpcion(m.Verde.Id), PaginadorListasWhatsApp.IdListo(m.Grupo.Id),
                     PaginadorListasWhatsApp.IdRehacer(m.Grupo.Id), PaginadorListasWhatsApp.IdPaginaOpciones(m.Grupo.Id, 2),
                 })
        {
            await EleccionConRojaAsync(m);
            Assert.Single(_conversaciones.Conversaciones).Registrar(Ahora - TimeSpan.FromMinutes(31), null);

            await Lista(id);

            Assert.Equal(TextoEleccionTerminada, UnicoTexto0().Cuerpo);
            AssertCategorias(_mensajero.Mensajes[1], m.Tacos);
            Assert.Null(Assert.Single(_conversaciones.Conversaciones).VarianteEnEspera);
            _mensajero.Enviados.Clear();
        }
    }

    [Theory(DisplayName = "026/RF-14: fuera de horario un toque de opción, Listo o página responde el cerrado de la 023 y descarta la elección")]
    [InlineData("opc")]
    [InlineData("opc-listo")]
    [InlineData("opc-rehacer")]
    [InlineData("opcs:2")]
    public async Task Fuera_de_horario_toque_de_opcion_responde_cerrado(string id)
    {
        var m = ConSalsas();
        await EleccionConRojaAsync(m);
        SemanaCerrada();

        await Lista(id switch
        {
            "opc" => PaginadorListasWhatsApp.IdOpcion(m.Verde.Id),
            "opc-listo" => PaginadorListasWhatsApp.IdListo(m.Grupo.Id),
            "opc-rehacer" => PaginadorListasWhatsApp.IdRehacer(m.Grupo.Id),
            _ => PaginadorListasWhatsApp.IdPaginaOpciones(m.Grupo.Id, 2),
        });

        Assert.Equal("Estamos cerrados por el momento.", UnicoTexto().Cuerpo);
        Assert.Null(Assert.Single(_conversaciones.Conversaciones).VarianteEnEspera);
        Assert.Empty(Assert.Single(_conversaciones.Conversaciones).OpcionesElegidas);
    }

    [Fact(DisplayName = "026/RF-05: tocar una opción, Listo y Volver a elegir con la elección en curso sigue el recorrido de grupos")]
    public async Task Toques_con_eleccion_en_curso_siguen_el_recorrido()
    {
        var m = ConSalsas();
        await EleccionConRojaAsync(m);

        await Lista(PaginadorListasWhatsApp.IdRehacer(m.Grupo.Id));
        Assert.Equal("Salsa: Elige 1 a 2",Cuerpo(Assert.Single(_mensajero.Mensajes)));
        _mensajero.Enviados.Clear();

        await Lista(PaginadorListasWhatsApp.IdOpcion(m.Verde.Id));
        Assert.Equal("Salsa: Elige 1 a 2\nLlevas 1: Verde", Cuerpo(Assert.Single(_mensajero.Mensajes)));
        _mensajero.Enviados.Clear();

        await Lista(PaginadorListasWhatsApp.IdListo(m.Grupo.Id));
        Assert.Equal("¿Cuántos quieres? Toca un botón o escribe un número del 1 al 99.", Cuerpo(Assert.Single(_mensajero.Mensajes)));
        _mensajero.Enviados.Clear();

        await Boton(PaginadorListasWhatsApp.IdCantidad(VarianteDe(m.Pastor).Id, 2));
        var linea = Assert.Single(Assert.Single(_carritos.Carritos).Lineas);
        Assert.Equal([m.Verde.Id], linea.OpcionIds);
        Assert.Equal(2, linea.Cantidad);
    }

    // ---- 027: edición del carrito ----

    private const string ResumenTres = "🛒 Tu carrito:\n2x Pastor · $170.00\n1x Suadero · $85.00\n3x Bistec · $255.00\nTotal: $510.00";

    private sealed record CarritoEditable(Categoria Tacos, CarritoWhatsApp Carrito, Guid Pastor, Guid Suadero, Guid Bistec);

    /// <summary>Carrito vigente con 2 Pastor, 1 Suadero y 3 Bistec ($85 c/u) y conversación vigente; devuelve los ids de línea.</summary>
    private CarritoEditable CarritoConTresLineas()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = VarianteDe(Platillo(tacos, "Pastor", 1));
        var suadero = VarianteDe(Platillo(tacos, "Suadero", 2));
        var bistec = VarianteDe(Platillo(tacos, "Bistec", 3));
        var carrito = CarritoPrevio(pastor, 2, TimeSpan.FromMinutes(10));
        carrito.Agregar(suadero.Id, 1, "wamid.previo2", Ahora - TimeSpan.FromMinutes(10));
        carrito.Agregar(bistec.Id, 3, "wamid.previo3", Ahora - TimeSpan.FromMinutes(10));
        ConversacionPrevia(TimeSpan.FromMinutes(1));
        Guid Linea(Variante v) => carrito.Lineas.Single(l => l.VarianteId == v.Id).Id;
        return new CarritoEditable(tacos, carrito, Linea(pastor), Linea(suadero), Linea(bistec));
    }

    private int CantidadDe(CarritoWhatsApp carrito, Guid lineaId) => carrito.Lineas.Single(l => l.Id == lineaId).Cantidad;

    /// <summary>Aviso (si lo hay) + resumen del carrito + sus tres botones, a partir de <paramref name="desde"/>.</summary>
    private void AssertResumen(int desde, string resumen, string? aviso = null)
    {
        var i = desde;
        if (aviso is not null)
        {
            Assert.Equal(aviso, Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[i++]).Cuerpo);
        }

        Assert.Equal(resumen, Assert.IsType<MensajeSalienteWhatsApp.Texto>(_mensajero.Mensajes[i++]).Cuerpo);
        Assert.Equal(["volver:cats", "editar", "terminar"], Botones(_mensajero.Mensajes[i++]).Opciones.Select(o => o.Id));
        Assert.Equal(i, _mensajero.Mensajes.Count);
    }

    [Theory(DisplayName = "027/RF-11: CARRITO, MENÚ, un saludo, CANCELAR o tocar una categoría mientras se espera la cantidad de una línea se atienden como siempre y luego \"3\" no cambia la línea")]
    [InlineData("carrito")]
    [InlineData("menu")]
    [InlineData("saludo")]
    [InlineData("cancelar")]
    [InlineData("categoria")]
    [InlineData("agregar")]
    public async Task Comandos_mientras_se_espera_la_linea_se_atienden(string comando)
    {
        var c = CarritoConTresLineas();
        var conversacion = Assert.Single(_conversaciones.Conversaciones);
        await Boton(PaginadorListasWhatsApp.IdCambiarCantidadLinea(c.Suadero));
        Assert.Equal(
            "Llevas 1. ¿Cuántos quieres? Escribe un número del 0 al 99; con 0 lo quitas.", UnicoTexto().Cuerpo);
        Assert.Equal(c.Suadero, conversacion.LineaEnEspera);
        _mensajero.Enviados.Clear();

        switch (comando)
        {
            case "carrito":
                await Texto("CARRITO");
                AssertResumen(0, ResumenTres);
                break;
            case "menu":
                await Texto("Menú");
                Assert.StartsWith("¡Hola! Bienvenido", Cuerpo(_mensajero.Mensajes[0]));
                break;
            case "saludo":
                await Texto("hola");
                Assert.StartsWith("¡Hola! Bienvenido", Cuerpo(_mensajero.Mensajes[0]));
                break;
            case "cancelar":
                await Texto("CANCELAR");
                Assert.Equal("Listo, vacié tu carrito.", Cuerpo(_mensajero.Mensajes[0]));
                break;
            case "categoria":
                await Lista($"cat:{c.Tacos.Id:N}");
                Assert.Equal("Tacos: elige un platillo.", Cuerpo(Assert.Single(_mensajero.Mensajes)));
                break;
            case "agregar":
                var pastor = _platillos.Platillos.Single(p => p.Nombre == "Pastor");
                await Boton(PaginadorListasWhatsApp.IdAgregar(pastor.Id));
                Assert.StartsWith("¿Cuántos quieres?", Cuerpo(Assert.Single(_mensajero.Mensajes)));
                Assert.Equal(VarianteDe(pastor).Id, conversacion.VarianteEnEspera);
                break;
        }

        Assert.Null(conversacion.LineaEnEspera);
        _mensajero.Enviados.Clear();
        await Texto("3");

        Assert.Null(conversacion.LineaEnEspera);
        Assert.DoesNotContain(_mensajero.Mensajes, m => Cuerpo(m).StartsWith("Listo: ") || Cuerpo(m) == TextosBotWhatsApp.CantidadLineaInvalida);
        if (comando == "cancelar")
        {
            Assert.Empty(_carritos.Carritos);
        }
        else
        {
            Assert.Equal(1, CantidadDe(c.Carrito, c.Suadero));
        }
    }

    [Fact(DisplayName = "027/RF-11: la espera de una línea no sobrevive al fin de la conversación de 30 minutos")]
    public async Task Espera_de_linea_no_sobrevive_a_la_conversacion()
    {
        var c = CarritoConTresLineas();
        var conversacion = Assert.Single(_conversaciones.Conversaciones);
        await Boton(PaginadorListasWhatsApp.IdCambiarCantidadLinea(c.Suadero));
        Assert.Equal(c.Suadero, conversacion.LineaEnEspera);
        _mensajero.Enviados.Clear();

        _reloj.Ahora = Ahora + TimeSpan.FromMinutes(31);
        await Texto("3");

        Assert.StartsWith("¡Hola! Bienvenido", Cuerpo(_mensajero.Mensajes[0]));
        Assert.Null(conversacion.LineaEnEspera);
        Assert.Equal(1, CantidadDe(c.Carrito, c.Suadero));
    }

    [Fact(DisplayName = "027/RF-10: tras TERMINAR (pide nombre) → Editar carrito → Cambiar cantidad, escribir \"Juan\" responde \"Escribe un número del 0 al 99.\" y no lo toma como nombre")]
    public async Task Juan_mientras_se_espera_la_linea_no_es_nombre()
    {
        var c = CarritoConTresLineas();
        var conversacion = Assert.Single(_conversaciones.Conversaciones);

        await Boton(PaginadorListasWhatsApp.IdTerminar);
        Assert.Equal(Peticion, UnicoTexto().Cuerpo);
        _mensajero.Enviados.Clear();

        await Boton(PaginadorListasWhatsApp.IdEditarCarrito);
        var lista = Assert.IsType<MensajeSalienteWhatsApp.Lista>(Assert.Single(_mensajero.Mensajes));
        Assert.Equal("¿Qué platillo quieres cambiar?", lista.Cuerpo);
        Assert.Equal(
            [PaginadorListasWhatsApp.IdLinea(c.Pastor), PaginadorListasWhatsApp.IdLinea(c.Suadero), PaginadorListasWhatsApp.IdLinea(c.Bistec)],
            lista.Filas.Select(f => f.Id));
        _mensajero.Enviados.Clear();

        await Lista(PaginadorListasWhatsApp.IdLinea(c.Suadero));
        Assert.Equal(
            [PaginadorListasWhatsApp.IdQuitarLinea(c.Suadero), PaginadorListasWhatsApp.IdCambiarCantidadLinea(c.Suadero), "carrito"],
            Botones(Assert.Single(_mensajero.Mensajes)).Opciones.Select(o => o.Id));
        _mensajero.Enviados.Clear();

        await Boton(PaginadorListasWhatsApp.IdCambiarCantidadLinea(c.Suadero));
        _mensajero.Enviados.Clear();
        // Aunque el carrito volviera a esperar el nombre, el texto es para la línea en espera (paso 11).
        c.Carrito.EsperarNombre();

        await Texto("Juan");

        Assert.Equal("Escribe un número del 0 al 99.", UnicoTexto().Cuerpo);
        Assert.Null(c.Carrito.NombreCliente);
        // No es una acción de cierre: deja de esperar el nombre (si se tomara como nombre, lo seguiría esperando).
        Assert.Equal(PasoCierreWhatsApp.Ninguno, c.Carrito.PasoCierre);
        Assert.Equal(c.Suadero, conversacion.LineaEnEspera);
        _mensajero.Enviados.Clear();

        await Texto("4");

        AssertResumen(0, "🛒 Tu carrito:\n2x Pastor · $170.00\n4x Suadero · $340.00\n3x Bistec · $255.00\nTotal: $765.00", "Listo: 4x Suadero.");
        Assert.Equal(4, CantidadDe(c.Carrito, c.Suadero));
        Assert.Null(conversacion.LineaEnEspera);
    }

    [Fact(DisplayName = "027/RF-14: tras el resumen final, Editar → Quitar una línea → el \"Confirmar pedido\" anterior responde \"Ese resumen ya no está vigente.\" y el resumen del carrito; TERMINAR vuelve a pedir el nombre con \"Usar {nombre}\"")]
    public async Task Confirmar_anterior_a_una_edicion_ya_no_es_vigente()
    {
        var c = CarritoConTresLineas();
        c.Carrito.MostrarResumen("Ana", c.Carrito.Lineas.ToDictionary(l => l.Id, _ => 85m));
        var version = c.Carrito.VersionResumen;
        // Misma regla de vigencia que CerrarPedidoWhatsAppHandler (025/RF-11).
        _emisor.Responder = p => p is CerrarPedidoWhatsAppCommand cmd
            && c.Carrito.PasoCierre == PasoCierreWhatsApp.ResumenMostrado && c.Carrito.VersionResumen == cmd.Version
                ? new ResultadoCierreWhatsApp.Registrado(_pedidoRegistrado)
                : new ResultadoCierreWhatsApp.NoVigente();

        await Boton(PaginadorListasWhatsApp.IdEditarCarrito);
        await Lista(PaginadorListasWhatsApp.IdLinea(c.Suadero));
        _mensajero.Enviados.Clear();
        await Boton(PaginadorListasWhatsApp.IdQuitarLinea(c.Suadero));

        const string resumenSinSuadero = "🛒 Tu carrito:\n2x Pastor · $170.00\n3x Bistec · $255.00\nTotal: $425.00";
        AssertResumen(0, resumenSinSuadero, "Quitamos Suadero de tu carrito.");
        Assert.Equal(PasoCierreWhatsApp.Ninguno, c.Carrito.PasoCierre);
        Assert.All(c.Carrito.Lineas, l => Assert.Null(l.PrecioMostrado));
        _mensajero.Enviados.Clear();

        await Boton(PaginadorListasWhatsApp.IdConfirmar(c.Carrito.Id, version));

        AssertResumen(0, resumenSinSuadero, "Ese resumen ya no está vigente.");
        Assert.Empty(_almacenPedidos.Pedidos);
        Assert.Equal(2, c.Carrito.Lineas.Count);
        _mensajero.Enviados.Clear();

        await Texto("TERMINAR");

        var peticion = Botones(Assert.Single(_mensajero.Mensajes));
        Assert.Equal(Peticion, peticion.Cuerpo);
        Assert.Equal([new BotonRespuesta("usar-nombre", "Usar Ana")], peticion.Opciones);
        Assert.Equal(PasoCierreWhatsApp.EsperandoNombre, c.Carrito.PasoCierre);
    }

    [Fact(DisplayName = "027/RF-15: fuera de horario, Editar carrito, una fila edl:, Quitar, Cambiar cantidad, Sí, quitar y la cantidad escrita responden el cerrado de la 023 sin cambiar el carrito y sin espera")]
    public async Task Fuera_de_horario_la_edicion_responde_cerrado()
    {
        var c = CarritoConTresLineas();
        var conversacion = Assert.Single(_conversaciones.Conversaciones);
        var ultimoCambio = c.Carrito.UltimoCambio;
        SemanaCerrada();

        await Boton(PaginadorListasWhatsApp.IdEditarCarrito);
        await Lista(PaginadorListasWhatsApp.IdLinea(c.Suadero));
        await Boton(PaginadorListasWhatsApp.IdQuitarLinea(c.Suadero));
        await Boton(PaginadorListasWhatsApp.IdCambiarCantidadLinea(c.Suadero));
        Assert.Null(conversacion.LineaEnEspera);
        await Boton(PaginadorListasWhatsApp.IdConfirmarQuitarLinea(c.Bistec));
        conversacion.EsperarCantidadDeLinea(c.Suadero);
        await Texto("5");

        Assert.Equal(6, _mensajero.Mensajes.Count);
        Assert.All(_mensajero.Mensajes, m =>
            Assert.Equal("Estamos cerrados por el momento.", Assert.IsType<MensajeSalienteWhatsApp.Texto>(m).Cuerpo));
        Assert.Equal([2, 1, 3], c.Carrito.Lineas.Select(l => l.Cantidad));
        Assert.Equal(ultimoCambio, c.Carrito.UltimoCambio);
        Assert.Null(conversacion.LineaEnEspera);
    }

    [Fact(DisplayName = "027/RF-17: el mismo mensaje de \"Quitar\", \"Sí, quitar\" o de la cantidad escrita procesado dos veces aplica el cambio una vez y la segunda responde el resumen")]
    public async Task Reintento_de_una_edicion_aplica_una_vez()
    {
        var c = CarritoConTresLineas();

        await Boton(PaginadorListasWhatsApp.IdQuitarLinea(c.Suadero), "wamid.quitar");
        _mensajero.Enviados.Clear();
        await Boton(PaginadorListasWhatsApp.IdQuitarLinea(c.Suadero), "wamid.quitar");
        const string sinSuadero = "🛒 Tu carrito:\n2x Pastor · $170.00\n3x Bistec · $255.00\nTotal: $425.00";
        AssertResumen(0, sinSuadero);
        _mensajero.Enviados.Clear();

        await Boton(PaginadorListasWhatsApp.IdConfirmarQuitarLinea(c.Bistec), "wamid.si");
        _mensajero.Enviados.Clear();
        await Boton(PaginadorListasWhatsApp.IdConfirmarQuitarLinea(c.Bistec), "wamid.si");
        AssertResumen(0, "🛒 Tu carrito:\n2x Pastor · $170.00\nTotal: $170.00");
        _mensajero.Enviados.Clear();

        await Boton(PaginadorListasWhatsApp.IdCambiarCantidadLinea(c.Pastor));
        await AtenderAsync(TipoMensajeEntrante.Texto, "5", idWhatsApp: "wamid.cinco");
        Assert.Equal(5, CantidadDe(c.Carrito, c.Pastor));
        _mensajero.Enviados.Clear();
        await AtenderAsync(TipoMensajeEntrante.Texto, "5", idWhatsApp: "wamid.cinco");

        AssertResumen(0, "🛒 Tu carrito:\n5x Pastor · $425.00\nTotal: $425.00");
        Assert.Equal(5, CantidadDe(c.Carrito, c.Pastor));
        Assert.Equal([c.Pastor], c.Carrito.Lineas.Select(l => l.Id));
    }
}
