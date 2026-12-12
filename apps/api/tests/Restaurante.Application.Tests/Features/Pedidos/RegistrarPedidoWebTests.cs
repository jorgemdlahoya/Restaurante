using Microsoft.Extensions.Logging.Abstractions;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Privacidad;
using Restaurante.Domain.Restaurantes;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Application.Tests.Features.Pedidos;

public class RegistrarPedidoWebTests
{
    // El nombre del restaurante entra en el mensaje del código (016): el restaurante existe en su repositorio.
    private static readonly RestauranteEntidad Resto =
        RestauranteEntidad.Crear("Resto A", "resto-a", Paleta.Vacia, DateTimeOffset.UnixEpoch);

    private static readonly Guid RestauranteId = Resto.Id;

    // 2026-11-24 (martes) 18:00Z = 12:00 en Ciudad de México (UTC-6); la sucursal abre martes 09:00-18:00.
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);

    // Cierra a las 18:00 locales = 00:00Z del miércoles.
    private static readonly DateTimeOffset HoraDeCierre = new(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);

    private readonly ContextoRestauranteFalso _restaurante = new(RestauranteId);
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly CierreTemporalRepositoryEnMemoria _cierres;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly Sucursal _sucursal;
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly ConsentimientoRepositoryEnMemoria _consentimientos;
    private ProveedorAvisoFalso _aviso = new(new AvisoPrivacidad("2026-11-10", null, null, null, null, null, null));

    private readonly Variante _tacos;
    private readonly OpcionModificador _queso;
    private readonly Variante _agua;

    public RegistrarPedidoWebTests()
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
        _cierres = new(new ContextoSucursalFalso(_sucursal.Id));
        _disponibilidad = new(_categorias, _platillos, _variantes, _restaurante, new ContextoSucursalFalso(_sucursal.Id));
        _pedidos = new(_almacen);
        _consentimientos = new(_almacen);

        var categoria = Categoria.Crear(RestauranteId, new DatosCategoria("Antojitos", null, 1), Ahora);
        _categorias.Categorias.Add(categoria);
        var platilloTacos = Platillo.Crear(RestauranteId, categoria.Id, new DatosPlatillo("Tacos", null, null, 1, []), Ahora);
        var platilloAgua = Platillo.Crear(RestauranteId, categoria.Id, new DatosPlatillo("Agua", null, null, 2, []), Ahora);
        _platillos.Platillos.AddRange([platilloTacos, platilloAgua]);
        _tacos = Variante.Crear(RestauranteId, platilloTacos.Id, new DatosVariante("Regular", 130m, null), Ahora);
        _agua = Variante.Crear(RestauranteId, platilloAgua.Id, new DatosVariante("Regular", 30m, null), Ahora);
        _variantes.Variantes.AddRange([_tacos, _agua]);
        var extras = GrupoModificadores.Crear(RestauranteId, new DatosGrupoModificadores("Extras", 0, 2), Ahora);
        _grupos.Agregar(extras);
        _queso = OpcionModificador.Crear(RestauranteId, extras.Id, new DatosOpcionModificador("Queso", 5m, 1), Ahora);
        _opciones.Agregar(_queso);
        _grupos.AgregarVinculo(GrupoPlatillo.Crear(RestauranteId, extras.Id, platilloTacos.Id, Ahora));
    }

    private RegistrarPedidoWebHandler Handler(Guid? sucursalId = null) =>
        new(_sucursales, _cierres, new ContextoSucursalFalso(sucursalId ?? _sucursal.Id), _reloj, _aviso,
            new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones), _pedidos, _consentimientos, new BajasAvisosEnMemoria(),
            Verificaciones(), Servicio(), new OpcionesVerificacion(false));

    private VerificacionPedidoRepositoryEnMemoria Verificaciones() => new(_almacen, _restaurante);

    private ServicioCodigoPedido Servicio()
    {
        var restaurantes = new RestauranteRepositoryEnMemoria();
        restaurantes.Agregar(Resto);
        return new ServicioCodigoPedido(
            new EnviadorWhatsAppPrueba(), Verificaciones(), _sucursales, restaurantes, _reloj,
            NullLogger<ServicioCodigoPedido>.Instance);
    }

    private LineaPedidoComando LineaTacosConQueso(int cantidad = 2, decimal precio = 135m) =>
        new(_tacos.Id, [_queso.Id], cantidad, precio);

    private LineaPedidoComando LineaAgua(int cantidad = 1, decimal precio = 30m) => new(_agua.Id, [], cantidad, precio);

    private static RegistrarPedidoWebCommand Comando(
        IReadOnlyList<LineaPedidoComando> lineas,
        Guid? clave = null,
        decimal? totalVisto = null,
        string slug = "resto-a",
        string nombre = "José Ñúñez") =>
        new(slug, nombre, "55 1234 5678", true, clave ?? Guid.NewGuid(), totalVisto, lineas);

    [Fact(DisplayName = "015/RF-01: registra el pedido pendiente con número y total, y lo marca como creado")]
    public async Task Registra_el_pedido_pendiente()
    {
        var resultado = await Handler().Handle(Comando([LineaTacosConQueso(), LineaAgua()]), CancellationToken.None);

        Assert.True(resultado.Creado);
        Assert.Equal(1, resultado.Pedido.Numero);
        Assert.Equal("PendienteConfirmacion", resultado.Pedido.Estado);
        Assert.Equal(300m, resultado.Pedido.Total);
        var pedido = Assert.Single(_almacen.Pedidos);
        Assert.Equal(resultado.Pedido.Id, pedido.Id);
        Assert.Equal("José Ñúñez", pedido.NombreCliente);
        Assert.Equal("+525512345678", pedido.TelefonoCliente);
        Assert.Equal(DateOnly.FromDateTime(new DateTime(2026, 11, 24)), pedido.FechaLocal);
        Assert.Equal(2, pedido.Lineas.Count);
        Assert.Equal("Queso", Assert.Single(pedido.Lineas[0].Opciones).NombreOpcion);
    }

    [Fact(DisplayName = "015/RF-02: un nombre con marcas combinantes (NFD) se acepta y se guarda en FormC")]
    public async Task Nombre_en_nfd_se_acepta()
    {
        var nfd = "José Ñúñez";
        Assert.Empty(new ValidadorRegistrarPedidoWeb().Validate(Comando([LineaAgua()], nombre: nfd)).Errors);

        await Handler().Handle(Comando([LineaAgua()], nombre: nfd), CancellationToken.None);

        Assert.Equal("José Ñúñez", Assert.Single(_almacen.Pedidos).NombreCliente);
    }

    public static TheoryData<string, RegistrarPedidoWebCommand, string> Invalidos()
    {
        var linea = new LineaPedidoComando(Guid.NewGuid(), [], 1, 10m);
        RegistrarPedidoWebCommand Base(
            string? nombre = "José Ñúñez", string? telefono = "55 1234 5678", bool? consentimiento = true,
            Guid? clave = null, IReadOnlyList<LineaPedidoComando>? lineas = null) =>
            new("resto-a", nombre, telefono, consentimiento, clave ?? Guid.NewGuid(), null, lineas ?? [linea]);

        return new()
        {
            { "nombre", Base(nombre: "Al"), "El nombre debe tener al menos 3 caracteres" },
            { "nombre", Base(nombre: null), "El nombre debe tener al menos 3 caracteres" },
            { "nombre", Base(nombre: new string('a', 81)), "El nombre no puede superar 80 caracteres" },
            { "nombre", Base(nombre: "Juan123"), "El nombre sólo puede tener letras, espacios, apóstrofo y guion" },
            { "telefono", Base(telefono: "123456789"), "El teléfono debe tener 10 dígitos" },
            { "telefono", Base(telefono: null), "El teléfono debe tener 10 dígitos" },
            { "consentimiento", Base(consentimiento: false), "Debes aceptar el Aviso de Privacidad" },
            { "consentimiento", Base(consentimiento: null), "Debes aceptar el Aviso de Privacidad" },
            { "claveIdempotencia", new("resto-a", "José", "5512345678", true, null, null, [linea]), "La clave del pedido es obligatoria" },
            { "lineas", Base(lineas: []), "Agrega al menos un platillo" },
            { "lineas", new("resto-a", "José", "5512345678", true, Guid.NewGuid(), null, null), "Agrega al menos un platillo" },
            { "lineas[0].cantidad", Base(lineas: [linea with { Cantidad = 0 }]), "La cantidad debe estar entre 1 y 99" },
            { "lineas[0].cantidad", Base(lineas: [linea with { Cantidad = 100 }]), "La cantidad debe estar entre 1 y 99" },
            { "lineas[0].cantidad", Base(lineas: [linea with { Cantidad = null }]), "La cantidad debe estar entre 1 y 99" },
            {
                "lineas",
                Base(lineas: [
                    linea with { OpcionIds = [OpcionA, OpcionB] },
                    linea with { OpcionIds = [OpcionB, OpcionA] },
                ]),
                "Hay platillos repetidos con la misma configuración"
            },
        };
    }

    private static readonly Guid OpcionA = Guid.NewGuid();
    private static readonly Guid OpcionB = Guid.NewGuid();

    [Theory(DisplayName = "015/RF-02: valida nombre, teléfono, líneas y cantidades con los mensajes exactos")]
    [MemberData(nameof(Invalidos))]
    public void Valida_con_los_mensajes_exactos(string campo, RegistrarPedidoWebCommand comando, string mensaje)
    {
        var errores = new ValidadorRegistrarPedidoWeb().Validate(comando).Errors;

        var error = Assert.Single(errores, e => string.Equals(e.PropertyName, campo, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(mensaje, error.ErrorMessage);
    }

    [Fact(DisplayName = "015/RF-02: la misma variante con opciones distintas no es un repetido")]
    public void Misma_variante_con_otras_opciones_es_valida()
    {
        var variante = Guid.NewGuid();
        var comando = Comando([
            new LineaPedidoComando(variante, [], 1, 10m),
            new LineaPedidoComando(variante, [OpcionA], 1, 10m),
        ]);

        Assert.Empty(new ValidadorRegistrarPedidoWeb().Validate(comando).Errors);
    }

    [Fact(DisplayName = "015/RF-08: el validador rechaza el pedido sin consentimiento")]
    public void Sin_consentimiento_el_validador_rechaza()
    {
        var comando = Comando([LineaAgua()]) with { Consentimiento = false };

        var error = Assert.Single(new ValidadorRegistrarPedidoWeb().Validate(comando).Errors);
        Assert.Equal("Debes aceptar el Aviso de Privacidad", error.ErrorMessage);
    }

    [Fact(DisplayName = "015/RF-04: el total del navegador se ignora y se guarda el calculado")]
    public async Task El_total_visto_se_ignora()
    {
        var resultado = await Handler().Handle(
            Comando([new LineaPedidoComando(_tacos.Id, [], 2, 130m)], totalVisto: 1.00m), CancellationToken.None);

        Assert.Equal(260m, resultado.Pedido.Total);
        Assert.Equal(260m, Assert.Single(_almacen.Pedidos).Total);
    }

    [Fact(DisplayName = "015/RF-07: la misma clave devuelve el mismo pedido sin crear otro")]
    public async Task La_misma_clave_devuelve_el_mismo_pedido()
    {
        var clave = Guid.NewGuid();
        var primero = await Handler().Handle(Comando([LineaAgua()], clave), CancellationToken.None);
        var segundo = await Handler().Handle(Comando([LineaAgua()], clave), CancellationToken.None);

        Assert.True(primero.Creado);
        Assert.False(segundo.Creado);
        Assert.Equal(primero.Pedido, segundo.Pedido);
        Assert.Single(_almacen.Pedidos);
    }

    [Fact(DisplayName = "015/RF-07: una carrera con la misma clave devuelve el pedido existente")]
    public async Task Una_carrera_devuelve_el_pedido_existente()
    {
        var clave = Guid.NewGuid();
        var ganador = await Handler().Handle(Comando([LineaAgua()], clave), CancellationToken.None);
        _pedidos.OcultarPrimeraBusqueda = true;

        var perdedor = await Handler().Handle(Comando([LineaAgua()], clave), CancellationToken.None);

        Assert.False(perdedor.Creado);
        Assert.Equal(ganador.Pedido, perdedor.Pedido);
        Assert.Single(_almacen.Pedidos);
        Assert.Single(_almacen.Consentimientos);
    }

    [Fact(DisplayName = "015/RF-06: reejecutar la transacción no repite número, pedido ni consentimiento")]
    public async Task Reejecutar_la_transaccion_no_duplica()
    {
        _pedidos.ReejecutarTransaccion = true;

        var resultado = await Handler().Handle(Comando([LineaAgua()]), CancellationToken.None);

        Assert.Equal(1, resultado.Pedido.Numero);
        Assert.Single(_almacen.Pedidos);
        Assert.Single(_almacen.Consentimientos);
        Assert.Equal(1, _almacen.Numeros.Single().Value);
    }

    [Fact(DisplayName = "015/RF-09: guarda el consentimiento con la versión vigente del aviso y busca el slug en minúsculas")]
    public async Task Guarda_el_consentimiento_con_la_version_del_aviso()
    {
        var resultado = await Handler().Handle(Comando([LineaAgua()], slug: "  Resto-A "), CancellationToken.None);

        var consentimiento = Assert.Single(_almacen.Consentimientos);
        Assert.Equal("2026-11-10", consentimiento.VersionAviso);
        Assert.Equal("+525512345678", consentimiento.Telefono);
        Assert.Equal(resultado.Pedido.Id, consentimiento.PedidoId);
        Assert.Equal(_sucursal.Id, consentimiento.SucursalId);
        Assert.Equal(CanalPedido.Web, consentimiento.Canal);
        Assert.Equal(Ahora, consentimiento.OtorgadoEn);
        Assert.Equal(["resto-a"], _aviso.SlugsPedidos);
    }

    [Fact(DisplayName = "015/RF-09: sin aviso válido responde conflicto y no registra")]
    public async Task Sin_aviso_valido_es_conflicto()
    {
        _aviso = new ProveedorAvisoFalso(null);

        var ex = await Assert.ThrowsAsync<ConflictoException>(
            () => Handler().Handle(Comando([LineaAgua()]), CancellationToken.None));

        Assert.Equal("Aviso de privacidad no disponible", ex.Message);
        Assert.Empty(_almacen.Pedidos);
        Assert.Empty(_almacen.Numeros);
    }

    [Fact(DisplayName = "015/RF-10: un cambio de precio lanza el detalle con el total nuevo y no registra")]
    public async Task Un_cambio_de_precio_no_registra()
    {
        var ex = await Assert.ThrowsAsync<PedidoCambiadoException>(() => Handler().Handle(
            Comando([LineaTacosConQueso(precio: 130m), LineaAgua()]), CancellationToken.None));

        var cambio = Assert.Single(ex.Cambios);
        Assert.Equal(new Restaurante.Domain.Pedidos.CambioPedido(0, "precio", 130m, 135m), cambio);
        Assert.Equal(300m, ex.Total);
        Assert.Empty(_almacen.Pedidos);
        Assert.Empty(_almacen.Numeros);
    }

    [Fact(DisplayName = "015/RF-10: un platillo agotado se informa como quitada y el total sólo cuenta lo válido")]
    public async Task Un_agotado_se_informa_como_quitada()
    {
        var agotado = Domain.Menu.VarianteAgotada.Crear(RestauranteId, _sucursal.Id, _agua.Id, Guid.NewGuid(), Ahora);
        _disponibilidad.VariantesAgotadas.Add(agotado);

        var ex = await Assert.ThrowsAsync<PedidoCambiadoException>(() => Handler().Handle(
            Comando([LineaTacosConQueso(), LineaAgua()]), CancellationToken.None));

        Assert.Equal(new Restaurante.Domain.Pedidos.CambioPedido(1, "quitada", null, null), Assert.Single(ex.Cambios));
        Assert.Equal(270m, ex.Total);
    }

    [Fact(DisplayName = "015/RF-11: acepta dentro de los 30 minutos tras el cierre y rechaza después")]
    public async Task Acepta_en_el_margen_y_rechaza_despues()
    {
        _reloj.Ahora = HoraDeCierre.AddMinutes(10);
        var aceptado = await Handler().Handle(Comando([LineaAgua()]), CancellationToken.None);
        Assert.True(aceptado.Creado);
        // 00:10Z del 25 son las 18:10 del 24 en Ciudad de México: la fecha local no es la UTC (015/RF-06).
        Assert.Equal(new DateOnly(2026, 11, 24), Assert.Single(_almacen.Pedidos).FechaLocal);

        _reloj.Ahora = HoraDeCierre.AddMinutes(31);
        var ex = await Assert.ThrowsAsync<ConflictoException>(
            () => Handler().Handle(Comando([LineaAgua()]), CancellationToken.None));

        Assert.StartsWith("Estamos cerrados, abrimos ", ex.Message);
        Assert.Single(_almacen.Pedidos);
    }

    [Fact(DisplayName = "015/RF-11: un cierre temporal vigente desde hace más de 30 minutos rechaza el pedido")]
    public async Task Un_cierre_temporal_vigente_rechaza()
    {
        _cierres.Cierres.Add(CierreTemporal.Crear(
            RestauranteId, _sucursal.Id, Ahora.AddMinutes(-60), Ahora.AddMinutes(60), null, Ahora.AddMinutes(-60)));

        var ex = await Assert.ThrowsAsync<ConflictoException>(
            () => Handler().Handle(Comando([LineaAgua()]), CancellationToken.None));

        Assert.StartsWith("Estamos cerrados", ex.Message);
        Assert.Empty(_almacen.Pedidos);
    }

    [Fact(DisplayName = "015/RF-11: un cierre temporal que empezó hace 10 minutos se acepta por el margen")]
    public async Task Un_cierre_temporal_reciente_se_acepta_por_el_margen()
    {
        _cierres.Cierres.Add(CierreTemporal.Crear(
            RestauranteId, _sucursal.Id, Ahora.AddMinutes(-10), Ahora.AddMinutes(60), null, Ahora.AddMinutes(-10)));

        var resultado = await Handler().Handle(Comando([LineaAgua()]), CancellationToken.None);

        Assert.True(resultado.Creado);
        Assert.Single(_almacen.Pedidos);
    }

    [Fact(DisplayName = "015/RF-12: una sucursal inactiva o ajena es no disponible, incluso con un pedido existente")]
    public async Task Sucursal_no_disponible()
    {
        var clave = Guid.NewGuid();
        await Handler().Handle(Comando([LineaAgua()], clave), CancellationToken.None);
        _sucursal.Desactivar();

        await Assert.ThrowsAsync<SucursalNoDisponibleException>(
            () => Handler().Handle(Comando([LineaAgua()], clave), CancellationToken.None));
        await Assert.ThrowsAsync<SucursalNoDisponibleException>(
            () => Handler(Guid.NewGuid()).Handle(Comando([LineaAgua()]), CancellationToken.None));
    }

    [Fact(DisplayName = "015/RNF-01: una variante de otro restaurante se responde como quitada")]
    public async Task Variante_de_otro_restaurante_es_quitada()
    {
        var otro = Guid.NewGuid();
        var platilloAjeno = Platillo.Crear(otro, _categorias.Categorias[0].Id, new DatosPlatillo("Ajeno", null, null, 3, []), Ahora);
        var varianteAjena = Variante.Crear(otro, platilloAjeno.Id, new DatosVariante("Regular", 10m, null), Ahora);
        _platillos.Platillos.Add(platilloAjeno);
        _variantes.Variantes.Add(varianteAjena);

        var ex = await Assert.ThrowsAsync<PedidoCambiadoException>(() => Handler().Handle(
            Comando([new LineaPedidoComando(varianteAjena.Id, [], 1, 10m)]), CancellationToken.None));

        Assert.Equal("quitada", Assert.Single(ex.Cambios).Tipo);
        Assert.Equal(0m, ex.Total);
        Assert.Empty(_almacen.Pedidos);
    }

    [Fact(DisplayName = "015/RF-01: los números del día siguen en la misma sucursal y reinician al día siguiente")]
    public async Task Numeros_consecutivos_por_dia_local()
    {
        var uno = await Handler().Handle(Comando([LineaAgua()]), CancellationToken.None);
        var dos = await Handler().Handle(Comando([LineaAgua()]), CancellationToken.None);
        _reloj.Ahora = Ahora.AddDays(7);
        var tres = await Handler().Handle(Comando([LineaAgua()]), CancellationToken.None);

        Assert.Equal([1, 2, 1], [uno.Pedido.Numero, dos.Pedido.Numero, tres.Pedido.Numero]);
    }
}
