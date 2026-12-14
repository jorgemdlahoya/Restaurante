using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Impresion;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.WhatsApp.Bot;
using Restaurante.Application.Features.WhatsApp.Cierre;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Privacidad;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.WhatsApp;

namespace Restaurante.Application.Tests.Features.WhatsApp;

/// <summary>Registro del pedido confirmado por WhatsApp (025, diseño: CerrarPedidoWhatsAppCommand, pasos 1–8).</summary>
public class CerrarPedidoWhatsAppTests
{
    private static readonly Guid RestauranteId = Guid.NewGuid();

    // 2026-11-24 (martes) 18:00Z = 12:00 en Ciudad de México; abre martes 09:00-18:00 locales.
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);

    // Cierra a las 18:00 locales = 00:00Z del miércoles.
    private static readonly DateTimeOffset HoraDeCierre = new(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);

    private const string Telefono = "+525512345678";
    private const string Nombre = "Ana López";

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly CierreTemporalRepositoryEnMemoria _cierres;
    private readonly Sucursal _sucursal;
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly ConsentimientoRepositoryEnMemoria _consentimientos;
    private readonly BajasAvisosEnMemoria _bajas = new();
    private readonly CarritosWhatsAppEnMemoria _carritos = new();
    private readonly DispositivosImpresionEnMemoria _dispositivos;
    private readonly TrabajosImpresionEnMemoria _trabajos = new();
    private readonly NotificadorTableroEspia _tablero = new();
    private readonly NotificadorImpresionEspia _impresion = new();
    private readonly LoggerGrabador<CerrarPedidoWhatsAppHandler> _log = new();
    private ProveedorAvisoFalso _aviso = new(new AvisoPrivacidad("2026-11-10", null, null, null, null, null, null));

    private readonly Platillo _platilloTacos;
    private readonly Platillo _platilloAgua;
    private readonly Variante _tacos;
    private readonly Variante _agua;
    private int _mensaje;

    public CerrarPedidoWhatsAppTests()
    {
        _categorias = new(_restaurante);
        _platillos = new(_restaurante);
        _variantes = new(_restaurante);
        _opciones = new(_restaurante);
        _grupos = new(_restaurante, _platillos, _variantes, _opciones);
        _sucursales = new(_restaurante);
        _sucursal = SucursalesDePrueba.Crear(RestauranteId, "centro", "Centro", "C", "+525511111111");
        _sucursales.Agregar(_sucursal, Enum.GetValues<DiaSemana>().Select(d => d == DiaSemana.Martes
            ? HorarioDia.Crear(RestauranteId, _sucursal.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))
            : HorarioDia.Crear(RestauranteId, _sucursal.Id, d, null, null)).ToList());
        var contexto = new ContextoSucursalFalso(_sucursal.Id);
        _cierres = new(contexto);
        _disponibilidad = new(_categorias, _platillos, _variantes, _restaurante, contexto);
        _dispositivos = new(contexto);
        _pedidos = new(_almacen) { SucursalContexto = _sucursal.Id };
        _consentimientos = new(_almacen);

        var categoria = Categoria.Crear(RestauranteId, new DatosCategoria("Antojitos", null, 1), Ahora);
        _categorias.Categorias.Add(categoria);
        _platilloTacos = Platillo.Crear(RestauranteId, categoria.Id, new DatosPlatillo("Tacos", null, null, 1, []), Ahora);
        _platilloAgua = Platillo.Crear(RestauranteId, categoria.Id, new DatosPlatillo("Agua", null, null, 2, []), Ahora);
        _platillos.Platillos.AddRange([_platilloTacos, _platilloAgua]);
        _tacos = Variante.Crear(RestauranteId, _platilloTacos.Id, new DatosVariante("Regular", 130m, null), Ahora);
        _agua = Variante.Crear(RestauranteId, _platilloAgua.Id, new DatosVariante("Regular", 30m, null), Ahora);
        _variantes.Variantes.AddRange([_tacos, _agua]);
    }

    private CerrarPedidoWhatsAppHandler Handler() =>
        new(
            new ContextoSucursalFalso(_sucursal.Id),
            _sucursales,
            new AtencionWhatsApp(_sucursales, _cierres),
            _aviso,
            new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones),
            _pedidos,
            _consentimientos,
            new CreadorTrabajosImpresion(_dispositivos, _trabajos, _reloj),
            _bajas,
            _carritos,
            new AvisosPedidoConfirmado(_tablero, _impresion, new LoggerGrabador<AvisosPedidoConfirmado>()),
            _reloj,
            _log);

    /// <summary>Carrito con resumen mostrado (versión 1) con los precios actuales salvo los indicados.</summary>
    private CarritoWhatsApp CarritoConResumen(
        IReadOnlyList<(Variante Variante, int Cantidad)>? lineas = null, IReadOnlyDictionary<Guid, decimal>? precios = null)
    {
        var carrito = CarritoWhatsApp.Crear(RestauranteId, _sucursal.Id, Telefono, _reloj.Ahora);
        foreach (var (variante, cantidad) in lineas ?? [(_tacos, 2), (_agua, 1)])
        {
            carrito.Agregar(variante.Id, cantidad, $"m{_mensaje++}", _reloj.Ahora);
        }

        // Los precios se indican por variante (más legible) y se guardan por línea.
        var porVariante = precios ?? new Dictionary<Guid, decimal> { [_tacos.Id] = 130m, [_agua.Id] = 30m };
        carrito.MostrarResumen(
            Nombre,
            carrito.Lineas.Where(l => porVariante.ContainsKey(l.VarianteId)).ToDictionary(l => l.Id, l => porVariante[l.VarianteId]));
        _carritos.Agregar(carrito);
        return carrito;
    }

    private static CerrarPedidoWhatsAppCommand Comando(CarritoWhatsApp carrito, int? version = null) =>
        new(Telefono, carrito.Id, version ?? carrito.VersionResumen, "Resto-A");

    private Task<ResultadoCierreWhatsApp> Cerrar(CerrarPedidoWhatsAppCommand comando) =>
        Handler().Handle(comando, CancellationToken.None);

    /// <summary>Pedido WhatsAppBot ya guardado del teléfono, creado en <paramref name="creadoEn"/>.</summary>
    private Pedido Sembrar(DateTimeOffset creadoEn, Guid? sucursalId = null, CanalPedido canal = CanalPedido.WhatsAppBot)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, []);
        var pedido = Pedido.Crear(RestauranteId, sucursalId ?? _sucursal.Id, 99, new DateOnly(2026, 11, 24), canal,
            "Otro Nombre", Telefono, [new LineaValidada(variante, [], 1, 30m)], Guid.NewGuid(), creadoEn);
        _almacen.Pedidos.Add(pedido);
        return pedido;
    }

    [Fact(DisplayName = "025/RF-07: Confirmar registra un pedido Confirmada, canal WhatsAppBot, con el nombre, el teléfono, las líneas y la clave carritoId; crea el consentimiento WhatsAppBot con la versión del aviso, los trabajos de impresión, quita la baja y borra el carrito")]
    public async Task Registra_el_pedido_confirmado()
    {
        _dispositivos.Agregar(DispositivoImpresion.Crear(RestauranteId, _sucursal.Id, "Caja", AnchoPapel.Mm80,
            EstacionImpresion.Mostrador | EstacionImpresion.Cocina, new string('a', 64), Ahora));
        await _bajas.DarDeBajaAsync(RestauranteId, _sucursal.Id, Telefono, Ahora, CancellationToken.None);
        var carrito = CarritoConResumen();

        var resultado = await Cerrar(Comando(carrito));

        var registrado = Assert.IsType<ResultadoCierreWhatsApp.Registrado>(resultado);
        var pedido = Assert.Single(_almacen.Pedidos);
        Assert.Same(pedido, registrado.Pedido);
        Assert.Equal(EstadoPedido.Confirmada, pedido.Estado);
        Assert.Equal(CanalPedido.WhatsAppBot, pedido.Canal);
        Assert.Equal(Nombre, pedido.NombreCliente);
        Assert.Equal(Telefono, pedido.TelefonoCliente);
        Assert.Equal(carrito.Id, pedido.ClaveIdempotencia);
        Assert.Equal(_sucursal.Id, pedido.SucursalId);
        Assert.Equal(RestauranteId, pedido.RestauranteId);
        Assert.Equal(new DateOnly(2026, 11, 24), pedido.FechaLocal);
        Assert.Equal(
            [(_tacos.Id, 2, "Tacos"), (_agua.Id, 1, "Agua")],
            pedido.Lineas.Select(l => (l.VarianteId, l.Cantidad, l.NombrePlatillo)).ToList());

        var consentimiento = Assert.Single(_almacen.Consentimientos);
        Assert.Equal(pedido.Id, consentimiento.PedidoId);
        Assert.Equal(CanalPedido.WhatsAppBot, consentimiento.Canal);
        Assert.Equal("2026-11-10", consentimiento.VersionAviso);
        Assert.Equal(Telefono, consentimiento.Telefono);
        Assert.Equal(["resto-a"], _aviso.SlugsPedidos);

        Assert.Equal(2, _trabajos.Trabajos.Count);
        Assert.All(_trabajos.Trabajos, t => Assert.Equal(pedido.Id, t.PedidoId));
        Assert.Empty(_bajas.Bajas);
        Assert.Empty(_carritos.Carritos);
        Assert.Equal(pedido.Id, Assert.Single(_impresion.Avisos).PedidoId);
    }

    [Fact(DisplayName = "025/RF-07: reejecutar la transacción no repite número, pedido ni consentimiento")]
    public async Task Reejecutar_la_transaccion()
    {
        _pedidos.ReejecutarTransaccion = true;

        var resultado = await Cerrar(Comando(CarritoConResumen()));

        Assert.IsType<ResultadoCierreWhatsApp.Registrado>(resultado);
        Assert.Equal(1, Assert.Single(_almacen.Pedidos).Numero);
        Assert.Single(_almacen.Consentimientos);
        Assert.Empty(_carritos.Carritos);
    }

    [Fact(DisplayName = "025/RF-06: el total del pedido es el del servidor")]
    public async Task Total_del_servidor()
    {
        var resultado = await Cerrar(Comando(CarritoConResumen()));

        var pedido = Assert.IsType<ResultadoCierreWhatsApp.Registrado>(resultado).Pedido;
        Assert.Equal(290m, pedido.Total);
        Assert.Equal([130m, 30m], pedido.Lineas.Select(l => l.PrecioUnitario).ToList());
    }

    [Fact(DisplayName = "025/RF-19: dos pedidos seguidos toman números consecutivos de la secuencia de la sucursal")]
    public async Task Numeros_consecutivos()
    {
        var primero = await Cerrar(Comando(CarritoConResumen()));
        var segundo = await Cerrar(Comando(CarritoConResumen([(_agua, 3)])));

        Assert.Equal(1, Assert.IsType<ResultadoCierreWhatsApp.Registrado>(primero).Pedido.Numero);
        Assert.Equal(2, Assert.IsType<ResultadoCierreWhatsApp.Registrado>(segundo).Pedido.Numero);
    }

    [Fact(DisplayName = "025/RF-10: con un pedido ya registrado con esa clave devuelve YaRegistrado sin crear otro")]
    public async Task Ya_registrado()
    {
        var comando = Comando(CarritoConResumen());
        var primero = Assert.IsType<ResultadoCierreWhatsApp.Registrado>(await Cerrar(comando));

        var segundo = await Cerrar(comando);

        Assert.Same(primero.Pedido, Assert.IsType<ResultadoCierreWhatsApp.YaRegistrado>(segundo).Pedido);
        Assert.Single(_almacen.Pedidos);
        Assert.Single(_almacen.Consentimientos);
        Assert.Single(_tablero.Avisos);
    }

    [Fact(DisplayName = "025/RF-10: PedidoDuplicadoException en el guardado se trata como YaRegistrado")]
    public async Task Duplicado_en_el_guardado()
    {
        var carrito = CarritoConResumen();
        // Otra atención con la misma clave ganó la carrera: su pedido ya está guardado, pero la primera búsqueda no lo ve.
        var ganador = Pedido.Crear(RestauranteId, _sucursal.Id, 1, new DateOnly(2026, 11, 24), CanalPedido.WhatsAppBot,
            Nombre, Telefono, [new LineaValidada(new VarianteOfrecida(_agua.Id, _platilloAgua.Id, "Agua", "Regular", true, 30m, []), [], 1, 30m)],
            carrito.Id, Ahora);
        _almacen.Pedidos.Add(ganador);
        _pedidos.OcultarPrimeraBusqueda = true;

        var resultado = await Cerrar(Comando(carrito));

        Assert.Same(ganador, Assert.IsType<ResultadoCierreWhatsApp.YaRegistrado>(resultado).Pedido);
        Assert.Single(_almacen.Pedidos);
        Assert.Empty(_almacen.Consentimientos);
        Assert.Empty(_tablero.Avisos);
    }

    public static TheoryData<string> CasosNoVigentes() =>
        ["sin carrito", "caducado", "de otro id", "en EsperandoNombre", "versión 1 con el carrito en la 2"];

    [Theory(DisplayName = "025/RF-11: sin carrito, caducado, de otro id, en EsperandoNombre o con versión 1 cuando el carrito va en la 2 devuelve NoVigente y no registra nada")]
    [MemberData(nameof(CasosNoVigentes))]
    public async Task No_vigente(string caso)
    {
        var carrito = CarritoConResumen();
        var comando = Comando(carrito);
        switch (caso)
        {
            case "sin carrito":
                _carritos.Quitar(carrito);
                break;
            case "caducado":
                _reloj.Ahora = Ahora + CarritoWhatsApp.Vigencia;
                break;
            case "de otro id":
                comando = comando with { CarritoId = Guid.NewGuid() };
                break;
            case "en EsperandoNombre":
                carrito.ReiniciarCierre();
                carrito.EsperarNombre();
                break;
            default:
                // «Agregar más» y un nuevo resumen: el «Confirmar» del primero ya no vale (Foco 3).
                carrito.ReiniciarCierre();
                carrito.MostrarResumen(Nombre, new Dictionary<Guid, decimal>
                {
                    [carrito.Lineas.Single(l => l.VarianteId == _tacos.Id).Id] = 130m,
                    [carrito.Lineas.Single(l => l.VarianteId == _agua.Id).Id] = 30m,
                });
                Assert.Equal(2, carrito.VersionResumen);
                comando = comando with { Version = 1 };
                break;
        }

        var resultado = await Cerrar(comando);

        Assert.IsType<ResultadoCierreWhatsApp.NoVigente>(resultado);
        Assert.Empty(_almacen.Pedidos);
        Assert.Empty(_almacen.Consentimientos);
        Assert.Empty(_tablero.Avisos);
        if (caso != "sin carrito")
        {
            Assert.Same(carrito, Assert.Single(_carritos.Carritos));
        }
    }

    [Fact(DisplayName = "025/RF-14: cerrada hace 31 min devuelve Cerrado y conserva el carrito; cerrada hace 29 min registra")]
    public async Task Margen_de_cierre()
    {
        _reloj.Ahora = HoraDeCierre.AddMinutes(31);
        var carrito = CarritoConResumen();

        var cerrado = Assert.IsType<ResultadoCierreWhatsApp.Cerrado>(await Cerrar(Comando(carrito)));

        Assert.StartsWith("Estamos cerrados, abrimos ", cerrado.Mensaje);
        Assert.EndsWith(" a las 09:00.", cerrado.Mensaje);
        Assert.Empty(_almacen.Pedidos);
        Assert.Same(carrito, Assert.Single(_carritos.Carritos));
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);

        _carritos.Quitar(carrito);
        _reloj.Ahora = HoraDeCierre.AddMinutes(29);
        Assert.IsType<ResultadoCierreWhatsApp.Registrado>(await Cerrar(Comando(CarritoConResumen())));
        Assert.Single(_almacen.Pedidos);
    }

    [Fact(DisplayName = "025/RF-15: sin aviso de privacidad devuelve SinAviso y conserva el carrito")]
    public async Task Sin_aviso()
    {
        _aviso = new ProveedorAvisoFalso(null);
        var carrito = CarritoConResumen();

        var resultado = await Cerrar(Comando(carrito));

        Assert.IsType<ResultadoCierreWhatsApp.SinAviso>(resultado);
        Assert.Empty(_almacen.Pedidos);
        Assert.Empty(_almacen.Consentimientos);
        Assert.Same(carrito, Assert.Single(_carritos.Carritos));
        Assert.Equal(PasoCierreWhatsApp.ResumenMostrado, carrito.PasoCierre);
    }

    [Fact(DisplayName = "025/RF-16: con 3 pedidos WhatsAppBot del teléfono en la última hora devuelve Limite; con 2, o con el tercero de hace 61 min, registra")]
    public async Task Limite_por_hora()
    {
        // No cuentan: otro canal, otra sucursal.
        Sembrar(Ahora.AddMinutes(-5), canal: CanalPedido.Web);
        Sembrar(Ahora.AddMinutes(-5), sucursalId: Guid.NewGuid());
        Sembrar(Ahora.AddMinutes(-50));
        Sembrar(Ahora.AddMinutes(-30));
        var tercero = Sembrar(Ahora.AddMinutes(-10));
        var carrito = CarritoConResumen();

        Assert.IsType<ResultadoCierreWhatsApp.Limite>(await Cerrar(Comando(carrito)));
        Assert.Equal(5, _almacen.Pedidos.Count);
        Assert.Same(carrito, Assert.Single(_carritos.Carritos));

        // Con 2 en la última hora registra.
        _almacen.Pedidos.Remove(tercero);
        Assert.IsType<ResultadoCierreWhatsApp.Registrado>(await Cerrar(Comando(carrito)));

        // Con el tercero de hace 61 min (y el recién registrado fuera de la ventana) también registra.
        _almacen.Pedidos.Clear();
        Sembrar(Ahora.AddMinutes(-61));
        Sembrar(Ahora.AddMinutes(-50));
        Sembrar(Ahora.AddMinutes(-30));
        var otro = CarritoConResumen();
        Assert.IsType<ResultadoCierreWhatsApp.Registrado>(await Cerrar(Comando(otro)));
    }

    [Fact(DisplayName = "025/RF-13: un precio distinto al mostrado devuelve Cambios con anterior y nuevo, no registra y conserva la línea")]
    public async Task Cambio_de_precio()
    {
        var carrito = CarritoConResumen(precios: new Dictionary<Guid, decimal> { [_tacos.Id] = 130m, [_agua.Id] = 25m });

        var resultado = await Cerrar(Comando(carrito));

        var cambios = Assert.IsType<ResultadoCierreWhatsApp.Cambios>(resultado);
        Assert.Equal([new CambioCierre(_agua.Id, false, 25m, 30m)], cambios.Lista);
        Assert.Empty(_almacen.Pedidos);
        Assert.Empty(_almacen.Consentimientos);
        Assert.Equal([_tacos.Id, _agua.Id], carrito.Lineas.Select(l => l.VarianteId).ToList());
        Assert.Same(carrito, Assert.Single(_carritos.Carritos));
    }

    [Fact(DisplayName = "025/RF-13: una línea agotada devuelve Cambios Quitada y la quita del carrito; si era la única, el carrito queda vacío en Ninguno")]
    public async Task Linea_agotada()
    {
        _platilloAgua.Desactivar();
        var carrito = CarritoConResumen();

        var cambios = Assert.IsType<ResultadoCierreWhatsApp.Cambios>(await Cerrar(Comando(carrito)));

        Assert.Equal([new CambioCierre(_agua.Id, true, null, null)], cambios.Lista);
        Assert.Equal([_tacos.Id], carrito.Lineas.Select(l => l.VarianteId).ToList());
        Assert.Empty(_almacen.Pedidos);

        _carritos.Quitar(carrito);
        var soloAgua = CarritoConResumen([(_agua, 2)]);

        var unico = Assert.IsType<ResultadoCierreWhatsApp.Cambios>(await Cerrar(Comando(soloAgua)));

        Assert.Equal([new CambioCierre(_agua.Id, true, null, null)], unico.Lista);
        Assert.Empty(soloAgua.Lineas);
        Assert.Equal(PasoCierreWhatsApp.Ninguno, soloAgua.PasoCierre);
        Assert.Same(soloAgua, Assert.Single(_carritos.Carritos));
        Assert.Empty(_almacen.Pedidos);
    }

    private GrupoModificadores GrupoDeTacos(string nombre, int min, int max, params (string Nombre, decimal Extra)[] opciones)
    {
        var grupo = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores(nombre, min, max), Ahora);
        _grupos.Agregar(grupo);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, grupo.Id, _platilloTacos.Id, Ahora));
        var orden = 1;
        foreach (var (n, extra) in opciones)
        {
            _opciones.Agregar(OpcionModificador.Crear(RestauranteId, grupo.Id, new DatosOpcionModificador(n, extra, orden++), Ahora));
        }

        return grupo;
    }

    private OpcionModificador Opcion(GrupoModificadores g, string nombre) =>
        _opciones.ListarActivasDeGruposAsync([g.Id], CancellationToken.None).Result.Single(o => o.Nombre == nombre);

    /// <summary>Carrito con una línea de tacos sin opciones y otra con las opciones dadas, ya con resumen mostrado.</summary>
    private CarritoWhatsApp CarritoConDosLineasDeTacos(decimal precioSinOpciones, decimal precioConOpciones, params Guid[] opcionIds)
    {
        var carrito = CarritoWhatsApp.Crear(RestauranteId, _sucursal.Id, Telefono, _reloj.Ahora);
        carrito.Agregar(_tacos.Id, [], 1, $"m{_mensaje++}", _reloj.Ahora);
        carrito.Agregar(_tacos.Id, opcionIds, 2, $"m{_mensaje++}", _reloj.Ahora);
        carrito.MostrarResumen(Nombre, new Dictionary<Guid, decimal>
        {
            [carrito.Lineas.Single(l => l.OpcionIds.Count == 0).Id] = precioSinOpciones,
            [carrito.Lineas.Single(l => l.OpcionIds.Count > 0).Id] = precioConOpciones,
        });
        _carritos.Agregar(carrito);
        return carrito;
    }

    [Fact(DisplayName = "026/RF-19: un cambio del costo extra respecto al resumen final responde el cambio de precio de esa línea y no registra; si no cambió, el pedido se registra con las opciones en orden canónico")]
    public async Task Cambio_del_extra_y_registro_con_opciones()
    {
        var relleno = GrupoDeTacos("Relleno", 1, 1, ("Tinga", 0m));
        var extras = GrupoDeTacos("Extras", 0, 2, ("Queso extra", 15m));
        var tinga = Opcion(relleno, "Tinga");
        var queso = Opcion(extras, "Queso extra");
        var carrito = CarritoWhatsApp.Crear(RestauranteId, _sucursal.Id, Telefono, _reloj.Ahora);
        carrito.Agregar(_tacos.Id, [tinga.Id, queso.Id], 2, $"m{_mensaje++}", _reloj.Ahora);
        var lineaConOpciones = carrito.Lineas.Single();
        carrito.MostrarResumen(Nombre, new Dictionary<Guid, decimal> { [lineaConOpciones.Id] = 145m });
        _carritos.Agregar(carrito);

        // El extra sube de $15 a $20 entre el resumen final y la confirmación.
        queso.Editar(new DatosOpcionModificador("Queso extra", 20m, 1));

        var cambios = Assert.IsType<ResultadoCierreWhatsApp.Cambios>(await Cerrar(Comando(carrito)));

        Assert.Equal([new CambioCierre(_tacos.Id, false, 145m, 150m)], cambios.Lista);
        Assert.Empty(_almacen.Pedidos);
        Assert.Same(lineaConOpciones, Assert.Single(carrito.Lineas));
        Assert.Equal(145m, lineaConOpciones.PrecioMostrado);

        // Sin cambio de costo: se registra con las opciones en orden canónico.
        _carritos.Quitar(carrito);
        queso.Editar(new DatosOpcionModificador("Queso extra", 15m, 1));
        var igual = CarritoWhatsApp.Crear(RestauranteId, _sucursal.Id, Telefono, _reloj.Ahora);
        igual.Agregar(_tacos.Id, [tinga.Id, queso.Id], 2, $"m{_mensaje++}", _reloj.Ahora);
        igual.MostrarResumen(Nombre, new Dictionary<Guid, decimal> { [igual.Lineas.Single().Id] = 145m });
        _carritos.Agregar(igual);

        var pedido = Assert.IsType<ResultadoCierreWhatsApp.Registrado>(await Cerrar(Comando(igual))).Pedido;

        var linea = Assert.Single(pedido.Lineas);
        Assert.Equal(145m, linea.PrecioUnitario);
        Assert.Equal(290m, linea.Subtotal);
        Assert.Equal(["Tinga", "Queso extra"], linea.Opciones.OrderBy(o => o.Orden).Select(o => o.NombreOpcion).ToList());
        Assert.Equal([tinga.Id, queso.Id], linea.Opciones.OrderBy(o => o.Orden).Select(o => o.OpcionId).ToList());
    }

    [Fact(DisplayName = "026/RF-19: el cambio de precio de una línea no toca la otra línea de la misma variante")]
    public async Task Cambio_de_precio_de_una_linea_no_toca_la_otra()
    {
        var extras = GrupoDeTacos("Extras", 0, 2, ("Queso extra", 15m));
        var queso = Opcion(extras, "Queso extra");
        var carrito = CarritoConDosLineasDeTacos(130m, 145m, queso.Id);
        var sinOpciones = carrito.Lineas.Single(l => l.OpcionIds.Count == 0);
        var conQueso = carrito.Lineas.Single(l => l.OpcionIds.Count > 0);
        queso.Editar(new DatosOpcionModificador("Queso extra", 20m, 1));

        var cambios = Assert.IsType<ResultadoCierreWhatsApp.Cambios>(await Cerrar(Comando(carrito)));

        Assert.Equal([new CambioCierre(_tacos.Id, false, 145m, 150m)], cambios.Lista);
        Assert.Equal([sinOpciones.Id, conQueso.Id], carrito.Lineas.Select(l => l.Id).ToList());
        Assert.Equal(130m, sinOpciones.PrecioMostrado);
        Assert.Empty(_almacen.Pedidos);
    }

    [Fact(DisplayName = "026/RF-18: al confirmar, una línea cuya opción ya no se ofrece se quita (025/RF-13) y la otra línea de la misma variante con otras opciones se queda")]
    public async Task Opcion_retirada_quita_solo_esa_linea()
    {
        var extras = GrupoDeTacos("Extras", 0, 2, ("Queso extra", 15m));
        var queso = Opcion(extras, "Queso extra");
        var carrito = CarritoConDosLineasDeTacos(130m, 145m, queso.Id);
        var sinOpciones = carrito.Lineas.Single(l => l.OpcionIds.Count == 0);
        queso.Desactivar();

        var cambios = Assert.IsType<ResultadoCierreWhatsApp.Cambios>(await Cerrar(Comando(carrito)));

        Assert.Equal([new CambioCierre(_tacos.Id, true, null, null)], cambios.Lista);
        Assert.Equal([sinOpciones.Id], carrito.Lineas.Select(l => l.Id).ToList());
        Assert.Equal(0, sinOpciones.Orden);
        Assert.Empty(_almacen.Pedidos);
    }

    [Fact(DisplayName = "025/RF-09: el tablero recibe Nuevo tras registrar, y un fallo del notificador no cambia el resultado Registrado")]
    public async Task Avisa_al_tablero()
    {
        var resultado = await Cerrar(Comando(CarritoConResumen()));

        var pedido = Assert.IsType<ResultadoCierreWhatsApp.Registrado>(resultado).Pedido;
        Assert.Equal(
            new NotificadorTableroEspia.Aviso(RestauranteId, _sucursal.Id, pedido.Id, TipoCambioTablero.Nuevo),
            Assert.Single(_tablero.Avisos));

        _tablero.Fallar = true;
        var otro = await Cerrar(Comando(CarritoConResumen([(_agua, 1)])));

        Assert.IsType<ResultadoCierreWhatsApp.Registrado>(otro);
        Assert.Equal(2, _almacen.Pedidos.Count);
    }

    [Fact(DisplayName = "025/RNF-01: el log del registro no contiene el teléfono, el nombre ni el platillo")]
    public async Task Log_sin_datos_del_cliente()
    {
        var resultado = await Cerrar(Comando(CarritoConResumen()));

        var pedido = Assert.IsType<ResultadoCierreWhatsApp.Registrado>(resultado).Pedido;
        Assert.NotEmpty(_log.Entradas);
        Assert.Contains(_log.Entradas, e => e.Mensaje.Contains(pedido.Id.ToString(), StringComparison.Ordinal));
        foreach (var (_, mensaje, _) in _log.Entradas)
        {
            Assert.DoesNotContain("5512345678", mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("Ana", mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("López", mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("Tacos", mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain("Agua", mensaje, StringComparison.Ordinal);
        }
    }
}
