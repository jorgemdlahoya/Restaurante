using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Privacidad;
using Restaurante.Domain.Restaurantes;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Application.Tests.Features.Pedidos;

/// <summary>Envío del código de confirmación al registrar el pedido web (016/HU-01).</summary>
public partial class RegistrarPedidoWebCodigoTests
{
    // 2026-11-24 (martes) 18:00Z = 12:00 en Ciudad de México (UTC-6); la sucursal abre martes 09:00-18:00.
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525512345678";

    private readonly RestauranteEntidad _resto = RestauranteEntidad.Crear("Resto A", "resto-a", Paleta.Vacia, Ahora);
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly RestauranteRepositoryEnMemoria _restaurantes = new();
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly CierreTemporalRepositoryEnMemoria _cierres;
    private readonly CategoriaRepositoryEnMemoria _categorias;
    private readonly PlatilloRepositoryEnMemoria _platillos;
    private readonly VarianteRepositoryEnMemoria _variantes;
    private readonly OpcionModificadorRepositoryEnMemoria _opciones;
    private readonly GrupoModificadoresRepositoryEnMemoria _grupos;
    private readonly DisponibilidadRepositoryEnMemoria _disponibilidad;
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly VerificacionPedidoRepositoryEnMemoria _verificaciones;
    private readonly EnviadorWhatsAppPrueba _whatsApp = new();
    private readonly BajasAvisosEnMemoria _bajas = new();
    private readonly LoggerGrabador<ServicioCodigoPedido> _log = new();
    private readonly ProveedorAvisoFalso _aviso = new(new AvisoPrivacidad("2026-11-10", null, null, null, null, null, null));
    private readonly Sucursal _sucursal;
    private readonly Variante _agua;

    public RegistrarPedidoWebCodigoTests()
    {
        _restaurantes.Agregar(_resto);
        var contexto = new ContextoRestauranteFalso(_resto.Id);
        _sucursales = new(contexto);
        _sucursal = SucursalesDePrueba.Crear(_resto.Id, "centro", "Centro", "C", "+525511111111");
        _sucursales.Agregar(_sucursal, Enum.GetValues<DiaSemana>().Select(d => d == DiaSemana.Martes
            ? HorarioDia.Crear(_resto.Id, _sucursal.Id, d, new TimeOnly(9, 0), new TimeOnly(18, 0))
            : HorarioDia.Crear(_resto.Id, _sucursal.Id, d, null, null)).ToList());
        _cierres = new(new ContextoSucursalFalso(_sucursal.Id));
        _categorias = new(contexto);
        _platillos = new(contexto);
        _variantes = new(contexto);
        _opciones = new(contexto);
        _grupos = new(contexto, _platillos, _variantes, _opciones);
        _disponibilidad = new(_categorias, _platillos, _variantes, contexto, new ContextoSucursalFalso(_sucursal.Id));
        _pedidos = new(_almacen);
        _verificaciones = new(_almacen, contexto);

        var categoria = Categoria.Crear(_resto.Id, new DatosCategoria("Bebidas", null, 1), Ahora);
        _categorias.Categorias.Add(categoria);
        var platillo = Platillo.Crear(_resto.Id, categoria.Id, new DatosPlatillo("Agua", null, null, 1, []), Ahora);
        _platillos.Platillos.Add(platillo);
        _agua = Variante.Crear(_resto.Id, platillo.Id, new DatosVariante("Regular", 30m, null), Ahora);
        _variantes.Variantes.Add(_agua);
    }

    private RegistrarPedidoWebHandler Handler(bool modoPruebas = false) =>
        new(_sucursales, _cierres, new ContextoSucursalFalso(_sucursal.Id), _reloj, _aviso,
            new ConstructorMenuOfrecido(_disponibilidad, _grupos, _opciones), _pedidos,
            new ConsentimientoRepositoryEnMemoria(_almacen), _bajas, _verificaciones,
            new ServicioCodigoPedido(_whatsApp, _verificaciones, _sucursales, _reloj, _log),
            new OpcionesVerificacion(modoPruebas));

    private RegistrarPedidoWebCommand Comando(Guid? clave = null, decimal precio = 30m) =>
        new("resto-a", "José Ñúñez", "55 1234 5678", true, clave ?? Guid.NewGuid(), null,
            [new LineaPedidoComando(_agua.Id, [], 1, precio)]);

    private Task<RegistroPedidoResultado> RegistrarAsync(Guid? clave = null, bool modoPruebas = false) =>
        Handler(modoPruebas).Handle(Comando(clave), CancellationToken.None);

    private static string CodigoDelTexto(string texto) => RegexCodigo().Match(texto).Groups[1].Value;

    [GeneratedRegex(@"^(\d{4}) es tu código")]
    private static partial Regex RegexCodigo();

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex RegexGuid();

    private void SembrarEnvios(int cantidad, DateTimeOffset enviadoEn, bool exito = true, Guid? restauranteId = null)
    {
        for (var i = 0; i < cantidad; i++)
        {
            _almacen.Envios.Add(EnvioCodigo.Crear(
                restauranteId ?? _resto.Id, _sucursal.Id, Guid.NewGuid(), Telefono, enviadoEn, exito));
        }
    }

    [Fact(DisplayName = "031/RF-01: el código se envía como aviso CodigoPedido con el origen de la sucursal del pedido")]
    public async Task El_codigo_se_envia_como_aviso_tipado()
    {
        var resultado = await RegistrarAsync(modoPruebas: true);

        var (origen, telefonoCliente, aviso) = Assert.Single(_whatsApp.Avisos);
        Assert.Equal(new OrigenWhatsApp(_sucursal.Id, "+525511111111", null), origen);
        Assert.Equal(Telefono, telefonoCliente);
        Assert.Equal(new AvisoWhatsApp.CodigoPedido(resultado.Pedido.CodigoPrueba!), aviso);
    }

    [Fact(DisplayName = "031/RF-01: el registro envía el código desde el WhatsApp de la sucursal con el texto exacto")]
    public async Task Envia_el_codigo_con_el_texto_exacto()
    {
        var resultado = await RegistrarAsync();

        var (numeroSucursal, telefonoCliente, texto) = Assert.Single(_whatsApp.Mensajes);
        Assert.Equal("+525511111111", numeroSucursal);
        Assert.Equal(Telefono, telefonoCliente);
        var codigo = CodigoDelTexto(texto);
        Assert.Matches("^[0-9]{4}$", codigo);
        Assert.Equal($"{codigo} es tu código de verificación. Este código caduca en 10 minutos.", texto);
        Assert.True(resultado.Creado);
        Assert.True(resultado.Pedido.CodigoEnviado);

        var verificacion = Assert.Single(_almacen.Verificaciones);
        Assert.Equal(resultado.Pedido.Id, verificacion.PedidoId);
        Assert.Equal(_sucursal.Id, verificacion.SucursalId);
        Assert.True(CodigoVerificacion.Coincide(codigo, verificacion.Sal, verificacion.HashCodigo));
        Assert.Equal(Ahora.AddMinutes(10), verificacion.VenceEn);
        Assert.False(verificacion.UltimoEnvioFallido);
        var envio = Assert.Single(_almacen.Envios);
        Assert.Equal((resultado.Pedido.Id, Telefono, Ahora, true), (envio.PedidoId, envio.Telefono, envio.EnviadoEn, envio.Exito));
    }

    [Fact(DisplayName = "023/RF-23: registrar un pedido web quita la baja de ese teléfono en esa sucursal y envía el código")]
    public async Task Registrar_quita_la_baja_de_ese_telefono_en_esa_sucursal()
    {
        var otraSucursal = Guid.NewGuid();
        await _bajas.DarDeBajaAsync(_resto.Id, _sucursal.Id, Telefono, Ahora, CancellationToken.None);
        await _bajas.DarDeBajaAsync(_resto.Id, otraSucursal, Telefono, Ahora, CancellationToken.None);
        await _bajas.DarDeBajaAsync(_resto.Id, _sucursal.Id, "+525500000000", Ahora, CancellationToken.None);

        var resultado = await RegistrarAsync();

        Assert.False(await _bajas.EstaDadoDeBajaAsync(_sucursal.Id, Telefono, CancellationToken.None));
        Assert.True(await _bajas.EstaDadoDeBajaAsync(otraSucursal, Telefono, CancellationToken.None));
        Assert.True(await _bajas.EstaDadoDeBajaAsync(_sucursal.Id, "+525500000000", CancellationToken.None));
        Assert.Single(_whatsApp.Mensajes);
        Assert.True(resultado.Pedido.CodigoEnviado);
    }

    [Fact(DisplayName = "023/RF-23: con baja activa el código se envía igual")]
    public async Task Con_baja_activa_el_codigo_se_envia_igual()
    {
        await _bajas.DarDeBajaAsync(_resto.Id, _sucursal.Id, Telefono, Ahora, CancellationToken.None);

        var resultado = await RegistrarAsync();

        var (_, telefonoCliente, texto) = Assert.Single(_whatsApp.Mensajes);
        Assert.Equal(Telefono, telefonoCliente);
        Assert.Contains("es tu código de verificación", texto);
        Assert.True(resultado.Pedido.CodigoEnviado);
    }

    [Fact(DisplayName = "016/RF-01: reejecutar la transacción deja una sola verificación y envía una vez")]
    public async Task Reejecutar_la_transaccion_deja_una_verificacion()
    {
        _pedidos.ReejecutarTransaccion = true;

        var resultado = await RegistrarAsync();

        Assert.Equal(resultado.Pedido.Id, Assert.Single(_almacen.Verificaciones).PedidoId);
        Assert.Single(_whatsApp.Mensajes);
        Assert.Single(_almacen.Envios);
    }

    [Fact(DisplayName = "016/RF-02: una clave repetida no genera ni envía otro código")]
    public async Task Clave_repetida_no_genera_otro_codigo()
    {
        var clave = Guid.NewGuid();
        var primero = await RegistrarAsync(clave, modoPruebas: true);
        var verificacion = Assert.Single(_almacen.Verificaciones);
        var hash = verificacion.HashCodigo;

        var segundo = await RegistrarAsync(clave, modoPruebas: true);

        Assert.False(segundo.Creado);
        Assert.Equal(primero.Pedido.Id, segundo.Pedido.Id);
        Assert.True(segundo.Pedido.CodigoEnviado);
        Assert.Null(segundo.Pedido.CodigoPrueba);
        Assert.Single(_whatsApp.Mensajes);
        Assert.Same(verificacion, Assert.Single(_almacen.Verificaciones));
        Assert.Equal(hash, verificacion.HashCodigo);
        Assert.Single(_almacen.Envios);
    }

    [Fact(DisplayName = "016/RF-02: la respuesta repetida indica que el último envío falló")]
    public async Task Clave_repetida_tras_un_envio_fallido()
    {
        var clave = Guid.NewGuid();
        _whatsApp.Fallar = true;
        await RegistrarAsync(clave);
        _whatsApp.Fallar = false;

        var segundo = await RegistrarAsync(clave);

        Assert.False(segundo.Creado);
        Assert.False(segundo.Pedido.CodigoEnviado);
        Assert.Empty(_whatsApp.Mensajes);
    }

    [Fact(DisplayName = "016/RF-02: una carrera con la misma clave devuelve el pedido ganador sin enviar otro código")]
    public async Task Carrera_con_la_misma_clave_no_envia_otro_codigo()
    {
        var clave = Guid.NewGuid();
        var ganador = await RegistrarAsync(clave);
        _pedidos.OcultarPrimeraBusqueda = true;

        var perdedor = await RegistrarAsync(clave, modoPruebas: true);

        Assert.False(perdedor.Creado);
        Assert.Equal(ganador.Pedido.Id, perdedor.Pedido.Id);
        Assert.True(perdedor.Pedido.CodigoEnviado);
        Assert.Null(perdedor.Pedido.CodigoPrueba);
        Assert.Single(_whatsApp.Mensajes);
        Assert.Single(_almacen.Verificaciones);
        Assert.Single(_almacen.Envios);
    }

    [Theory(DisplayName = "016/RF-03: si el envío falla o lanza, el pedido queda registrado con codigoEnviado false")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Envio_fallido_conserva_el_pedido(bool lanza)
    {
        _whatsApp.Fallar = !lanza;
        _whatsApp.Lanzar = lanza;

        var resultado = await RegistrarAsync(modoPruebas: true);

        Assert.True(resultado.Creado);
        Assert.False(resultado.Pedido.CodigoEnviado);
        Assert.Equal(resultado.Pedido.Id, Assert.Single(_almacen.Pedidos).Id);
        var verificacion = Assert.Single(_almacen.Verificaciones);
        Assert.True(verificacion.UltimoEnvioFallido);
        Assert.Equal(VerificacionPedido.Reenvios, verificacion.ReenviosRestantes);
        Assert.False(Assert.Single(_almacen.Envios).Exito);

        var codigo = resultado.Pedido.CodigoPrueba!;
        var error = Assert.Single(_log.Entradas, e => e.Nivel == LogLevel.Error);
        Assert.Contains(resultado.Pedido.Id.ToString(), error.Mensaje);
        Assert.Contains(_sucursal.Id.ToString(), error.Mensaje);
        // Foco 4: ningún log de error lleva el código (ni la excepción, cuyo mensaje lo contiene).
        Assert.All(_log.Entradas, e =>
        {
            Assert.Null(e.Excepcion);
            Assert.DoesNotContain(codigo, RegexGuid().Replace(e.Mensaje, string.Empty));
        });
    }

    [Fact(DisplayName = "016/RF-03: si el enviador agota su tiempo, el pedido queda registrado y el envío anotado como fallido")]
    public async Task Envio_con_tiempo_agotado_conserva_el_pedido()
    {
        var clave = Guid.NewGuid();
        _whatsApp.AgotarTiempo = true;

        var resultado = await RegistrarAsync(clave, modoPruebas: true);

        Assert.True(resultado.Creado);
        Assert.False(resultado.Pedido.CodigoEnviado);
        Assert.Equal(resultado.Pedido.Id, Assert.Single(_almacen.Pedidos).Id);
        var verificacion = Assert.Single(_almacen.Verificaciones);
        Assert.True(verificacion.UltimoEnvioFallido);
        Assert.False(Assert.Single(_almacen.Envios).Exito);

        var codigo = resultado.Pedido.CodigoPrueba!;
        Assert.Single(_log.Entradas, e => e.Nivel == LogLevel.Error);
        Assert.All(_log.Entradas, e =>
        {
            Assert.Null(e.Excepcion);
            Assert.DoesNotContain(codigo, RegexGuid().Replace(e.Mensaje, string.Empty));
        });

        // El reintento idempotente refleja que el envío falló.
        _whatsApp.AgotarTiempo = false;
        var repetido = await RegistrarAsync(clave);
        Assert.False(repetido.Creado);
        Assert.False(repetido.Pedido.CodigoEnviado);
    }

    [Fact(DisplayName = "016/RF-03: un conflicto al anotar el envío se registra y no deshace el registro")]
    public async Task Conflicto_al_anotar_el_envio_se_ignora()
    {
        // La transacción del registro guarda con el repositorio de pedidos; el conflicto llega en el guardado
        // aparte que anota el envío.
        _verificaciones.ChocarAlGuardar = true;

        var resultado = await RegistrarAsync();

        Assert.True(resultado.Creado);
        Assert.True(resultado.Pedido.CodigoEnviado);
        Assert.Single(_almacen.Pedidos);
        Assert.Single(_almacen.Verificaciones);
        Assert.Equal(0, _verificaciones.Guardados);
        Assert.Contains(_log.Entradas, e => e.Nivel == LogLevel.Warning);
    }

    [Fact(DisplayName = "016/RF-03: si la petición se cancela tras guardar el pedido, el código se envía y el envío queda anotado")]
    public async Task Cancelar_tras_el_commit_no_impide_enviar_ni_anotar()
    {
        var clave = Guid.NewGuid();
        using var peticion = new CancellationTokenSource();
        _pedidos.AlGuardar = peticion.Cancel;

        var resultado = await Handler().Handle(Comando(clave), peticion.Token);

        Assert.True(resultado.Creado);
        Assert.True(resultado.Pedido.CodigoEnviado);
        Assert.Single(_whatsApp.Mensajes);
        Assert.True(Assert.Single(_almacen.Envios).Exito);
        Assert.Equal(1, _verificaciones.Guardados);
        Assert.False(Assert.Single(_almacen.Verificaciones).UltimoEnvioFallido);

        // El reintento con la misma clave refleja el envío real.
        _pedidos.AlGuardar = null;
        var repetido = await RegistrarAsync(clave);
        Assert.False(repetido.Creado);
        Assert.True(repetido.Pedido.CodigoEnviado);
        Assert.Single(_whatsApp.Mensajes);
    }

    [Fact(DisplayName = "016/RF-04: codigoPrueba sólo con el modo de pruebas")]
    public async Task Codigo_de_prueba_solo_en_modo_de_pruebas()
    {
        var apagado = await RegistrarAsync();
        var encendido = await RegistrarAsync(modoPruebas: true);

        Assert.Null(apagado.Pedido.CodigoPrueba);
        Assert.Equal(CodigoDelTexto(_whatsApp.Mensajes[1].Texto), encendido.Pedido.CodigoPrueba);
    }

    [Fact(DisplayName = "016/RF-11: con 5 envíos en la última hora el registro responde 429 sin registrar")]
    public async Task Cinco_envios_en_la_ultima_hora_responde_429()
    {
        SembrarEnvios(5, Ahora.AddMinutes(-59));

        var error = await Assert.ThrowsAsync<DemasiadasSolicitudesException>(() => RegistrarAsync());

        Assert.Equal("Demasiados códigos para este número. Inténtalo más tarde", error.Message);
        Assert.Empty(_almacen.Pedidos);
        Assert.Empty(_almacen.Consentimientos);
        Assert.Empty(_almacen.Verificaciones);
        Assert.Equal(5, _almacen.Envios.Count);
        Assert.Empty(_whatsApp.Mensajes);
    }

    [Fact(DisplayName = "016/RF-11: no cuentan los envíos fallidos, los de hace más de una hora ni los de otro restaurante")]
    public async Task Solo_cuentan_los_envios_con_exito_recientes_del_restaurante()
    {
        SembrarEnvios(4, Ahora.AddMinutes(-10));
        SembrarEnvios(3, Ahora.AddMinutes(-10), exito: false);
        SembrarEnvios(3, Ahora.AddMinutes(-61));
        SembrarEnvios(3, Ahora.AddMinutes(-10), restauranteId: Guid.NewGuid());

        var resultado = await RegistrarAsync();

        Assert.True(resultado.Creado);
        Assert.Single(_whatsApp.Mensajes);
    }

    [Fact(DisplayName = "016/RF-11: el límite se comprueba antes de validar el menú")]
    public async Task El_limite_va_antes_que_el_validador_del_menu()
    {
        SembrarEnvios(5, Ahora.AddMinutes(-1));

        await Assert.ThrowsAsync<DemasiadasSolicitudesException>(() =>
            Handler().Handle(Comando(precio: 99m), CancellationToken.None));
    }

    [Fact(DisplayName = "016/RF-11: un reintento idempotente no recibe 429")]
    public async Task Reintento_idempotente_no_recibe_429()
    {
        var clave = Guid.NewGuid();
        var primero = await RegistrarAsync(clave);
        SembrarEnvios(4, Ahora.AddMinutes(-5));

        var segundo = await RegistrarAsync(clave);

        Assert.False(segundo.Creado);
        Assert.Equal(primero.Pedido.Id, segundo.Pedido.Id);
        Assert.Equal(5, _almacen.Envios.Count);
        Assert.Single(_whatsApp.Mensajes);
    }
}
