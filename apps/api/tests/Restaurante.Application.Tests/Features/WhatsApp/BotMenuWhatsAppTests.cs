using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Mensajes;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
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

        var bot = new BotMenuWhatsApp(
            _sucursales, _cierres, _restaurantes, new MenuWhatsApp(_disponibilidad, _grupos), _conversaciones, _bajas, _mensajero,
            _reloj, new OpcionesWhatsApp("https://web.test/"));
        _handler = new AtenderMensajeWhatsAppHandler(_bandeja, bot, _conversaciones, _reloj);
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
        TipoMensajeEntrante tipo, string? texto = null, string? idRespuesta = null)
    {
        var mensaje = MensajeEntranteWhatsApp.Crear(
            RestauranteId, _sucursal.Id, $"wamid.{Guid.NewGuid():N}", Telefono, Ahora, tipo, texto, idRespuesta, Ahora);
        _bandeja.Mensajes.Add(mensaje);
        await _handler.Handle(new AtenderMensajeWhatsAppCommand(mensaje.Id), CancellationToken.None);
    }

    private Task Texto(string texto) => AtenderAsync(TipoMensajeEntrante.Texto, texto);

    private Task Lista(string id) => AtenderAsync(TipoMensajeEntrante.RespuestaLista, idRespuesta: id);

    private void ConversacionPrevia(TimeSpan haceCuanto)
    {
        var conversacion = ConversacionWhatsApp.Iniciar(RestauranteId, _sucursal.Id, Telefono, Ahora - haceCuanto);
        _conversaciones.Agregar(conversacion);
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

    [Fact(DisplayName = "024/RF-02: el detalle de un platillo no pedible lleva el texto de no se puede pedir y sin Agregar")]
    public async Task Detalle_no_pedible_sin_agregar()
    {
        var tacos = Categoria("Tacos", 1);
        var pastor = Platillo(tacos, "Pastor", 1);
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Salsa", 1, 1), Ahora);
        _grupos.Agregar(grupo);
        _opciones.Agregar(OpcionModificador.Crear(RestauranteId, grupo.Id, new DatosOpcionModificador("Roja", 0m, 1), Ahora));
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, pastor.Id, Ahora));

        await Lista($"pla:{pastor.Id:N}");

        var botones = Assert.IsType<MensajeSalienteWhatsApp.Botones>(_mensajero.Mensajes[1]);
        Assert.Equal("Este platillo aún no se puede pedir por WhatsApp.", botones.Cuerpo);
        Assert.Equal(["Ver platillos", "Ver categorías"], botones.Opciones.Select(b => b.Titulo));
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
}
