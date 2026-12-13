using System.Text.RegularExpressions;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;
using Restaurante.Application.Features.Pedidos.ReenviarCodigoPedido;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Restaurantes;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Application.Tests.Features.Pedidos;

/// <summary>Reenvío del código de confirmación del pedido web (016/HU-03).</summary>
public partial class ReenviarCodigoPedidoTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525512345678";
    private const string CodigoInicial = "4821";

    private readonly RestauranteEntidad _resto = RestauranteEntidad.Crear("Resto A", "resto-a", Paleta.Vacia, Ahora);
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly RestauranteRepositoryEnMemoria _restaurantes = new();
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly VerificacionPedidoRepositoryEnMemoria _verificaciones;
    private readonly EnviadorWhatsAppPrueba _whatsApp = new();
    private readonly LoggerGrabador<ServicioCodigoPedido> _log = new();
    private readonly Sucursal _sucursal;
    private readonly Pedido _pedido;
    private readonly VerificacionPedido _verificacion;

    public ReenviarCodigoPedidoTests()
    {
        _restaurantes.Agregar(_resto);
        var contexto = new ContextoRestauranteFalso(_resto.Id);
        _sucursales = new(contexto);
        _sucursal = SucursalesDePrueba.Crear(_resto.Id, "centro", "Centro", "C", "+525511111111");
        _sucursales.Agregar(_sucursal, []);
        _pedidos = new(_almacen);
        _verificaciones = new(_almacen, contexto);

        _pedido = NuevoPedido();
        _almacen.Pedidos.Add(_pedido);
        _verificacion = VerificacionPedido.Crear(
            _resto.Id, _sucursal.Id, _pedido.Id, CodigoInicial, Ahora, _pedido.LimiteConfirmacion);
        _almacen.Verificaciones.Add(_verificacion);
    }

    private Pedido NuevoPedido()
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m);
        return Pedido.Crear(_resto.Id, _sucursal.Id, 7, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", Telefono, [linea], Guid.NewGuid(), Ahora);
    }

    private ReenviarCodigoPedidoHandler Handler(bool modoPruebas = false) =>
        new(_pedidos, _verificaciones,
            new ServicioCodigoPedido(_whatsApp, _verificaciones, _sucursales, _restaurantes, _reloj, _log),
            _reloj, new OpcionesVerificacion(modoPruebas));

    private Task<CodigoReenviadoDto> ReenviarAsync(bool modoPruebas = false, Guid? pedidoId = null) =>
        Handler(modoPruebas).Handle(new ReenviarCodigoPedidoCommand(pedidoId ?? _pedido.Id), CancellationToken.None);

    private Task<PedidoConfirmadoDto> ConfirmarAsync(string codigo) =>
        new ConfirmarPedidoWebHandler(_pedidos, _verificaciones, _reloj,
            CreadorTrabajosImpresionDePrueba.SinImpresoras(_reloj), new AvisosPedidoConfirmado(
                new NotificadorTableroEspia(), new NotificadorImpresionEspia(), new LoggerGrabador<AvisosPedidoConfirmado>()))
            .Handle(new ConfirmarPedidoWebCommand(_pedido.Id, codigo), CancellationToken.None);

    private string UltimoCodigoEnviado() => RegexCodigo().Match(_whatsApp.Mensajes[^1].Texto).Groups[1].Value;

    [GeneratedRegex(@" es (\d{4})\. ")]
    private static partial Regex RegexCodigo();

    private static void ForzarEstado(Pedido pedido, EstadoPedido estado) =>
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);

    [Fact(DisplayName = "016/RF-09: reenviar invalida el código anterior y el nuevo confirma")]
    public async Task Reenviar_invalida_el_anterior_y_el_nuevo_confirma()
    {
        // Gasta un intento para comprobar que el reenvío los reinicia.
        await Assert.ThrowsAsync<CodigoIncorrectoException>(() => ConfirmarAsync(CodigoInicial == "0000" ? "1111" : "0000"));
        _reloj.Ahora = Ahora.AddMinutes(2);
        var (salAnterior, hashAnterior) = (_verificacion.Sal, _verificacion.HashCodigo);

        var reenviado = await ReenviarAsync();

        Assert.True(reenviado.CodigoEnviado);
        Assert.Equal(VerificacionPedido.Reenvios - 1, reenviado.ReenviosRestantes);
        Assert.Equal(Ahora.AddMinutes(12), reenviado.VenceEn);
        Assert.Null(reenviado.CodigoPrueba);
        Assert.Equal(VerificacionPedido.Intentos, _verificacion.IntentosRestantes);
        var mensaje = Assert.Single(_whatsApp.Mensajes);
        Assert.Equal(("+525511111111", Telefono), (mensaje.NumeroSucursal, mensaje.TelefonoCliente));
        var nuevo = UltimoCodigoEnviado();
        Assert.Equal($"Tu código para confirmar el pedido #7 en Resto A es {nuevo}. Vence en 10 minutos.", mensaje.Texto);
        var envio = Assert.Single(_almacen.Envios);
        Assert.True(envio.Exito);

        // El código anterior quedó invalidado: sal y hash se sustituyeron y sólo el nuevo coincide con lo guardado
        // (comprobación determinista aunque el código nuevo salga igual al anterior, 1 de cada 10 000).
        Assert.NotEqual(salAnterior, _verificacion.Sal);
        Assert.NotEqual(hashAnterior, _verificacion.HashCodigo);
        Assert.True(CodigoVerificacion.Coincide(nuevo, _verificacion.Sal, _verificacion.HashCodigo));

        var confirmado = await ConfirmarAsync(nuevo);
        Assert.Equal("Confirmada", confirmado.Estado);
    }

    [Fact(DisplayName = "016/RF-09: el vencimiento del código reenviado no pasa del límite del pedido")]
    public async Task Vencimiento_no_pasa_del_limite_del_pedido()
    {
        _reloj.Ahora = Ahora.AddMinutes(12);

        var reenviado = await ReenviarAsync();

        Assert.Equal(_pedido.LimiteConfirmacion, reenviado.VenceEn);
    }

    [Fact(DisplayName = "016/RF-10: el cuarto reenvío responde 409")]
    public async Task Cuarto_reenvio_responde_409()
    {
        for (var i = VerificacionPedido.Reenvios - 1; i >= 0; i--)
        {
            Assert.Equal(i, (await ReenviarAsync()).ReenviosRestantes);
        }

        await Assert.ThrowsAsync<ReenviosAgotadosException>(() => ReenviarAsync());

        Assert.Equal(VerificacionPedido.Reenvios, _whatsApp.Mensajes.Count);
        Assert.Equal(VerificacionPedido.Reenvios, _almacen.Envios.Count);
    }

    [Fact(DisplayName = "016/RF-10: un reenvío cuyo envío falla no se descuenta")]
    public async Task Reenvio_con_envio_fallido_no_se_descuenta()
    {
        _whatsApp.Fallar = true;
        var fallido = await ReenviarAsync();

        Assert.False(fallido.CodigoEnviado);
        Assert.True(_verificacion.UltimoEnvioFallido);
        var envio = Assert.Single(_almacen.Envios);
        Assert.False(envio.Exito);

        // El reenvío fallido no se descuenta: siguen los 3.
        Assert.Equal(3, fallido.ReenviosRestantes);

        _whatsApp.Fallar = false;
        var siguiente = await ReenviarAsync();

        // Sólo se descuenta el reenvío cuyo código sí llegó.
        Assert.True(siguiente.CodigoEnviado);
        Assert.Equal(2, siguiente.ReenviosRestantes);
        Assert.False(_verificacion.UltimoEnvioFallido);
    }

    [Fact(DisplayName = "016/RF-10: con 1 reenvío restante, un reenvío fallido responde 1 y el siguiente sí se envía")]
    public async Task Con_un_restante_el_fallido_responde_uno()
    {
        Assert.Equal(2, (await ReenviarAsync()).ReenviosRestantes);
        Assert.Equal(1, (await ReenviarAsync()).ReenviosRestantes);

        _whatsApp.Fallar = true;
        var fallido = await ReenviarAsync();
        Assert.False(fallido.CodigoEnviado);
        Assert.Equal(1, fallido.ReenviosRestantes);

        _whatsApp.Fallar = false;
        var ultimo = await ReenviarAsync();
        Assert.True(ultimo.CodigoEnviado);
        Assert.Equal(0, ultimo.ReenviosRestantes);
        await Assert.ThrowsAsync<ReenviosAgotadosException>(() => ReenviarAsync());
    }

    [Fact(DisplayName = "016/RF-10: un enviador que lanza responde codigoEnviado false y el log no trae el código")]
    public async Task Enviador_que_lanza_no_filtra_el_codigo()
    {
        _whatsApp.Lanzar = true;

        var reenviado = await ReenviarAsync();

        Assert.False(reenviado.CodigoEnviado);
        Assert.True(_verificacion.UltimoEnvioFallido);
        Assert.DoesNotContain(_log.Entradas, e => e.Mensaje.Contains("Tu código", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "016/RF-10: si el enviador agota su tiempo, el reenvío responde codigoEnviado false y no se descuenta")]
    public async Task Reenvio_con_tiempo_agotado_no_se_descuenta()
    {
        _whatsApp.AgotarTiempo = true;

        var reenviado = await ReenviarAsync(modoPruebas: true);

        Assert.False(reenviado.CodigoEnviado);
        Assert.Equal(VerificacionPedido.Reenvios, reenviado.ReenviosRestantes);
        Assert.True(_verificacion.UltimoEnvioFallido);
        Assert.False(Assert.Single(_almacen.Envios).Exito);

        var codigo = reenviado.CodigoPrueba!;
        Assert.Single(_log.Entradas, e => e.Nivel == Microsoft.Extensions.Logging.LogLevel.Error);
        Assert.All(_log.Entradas, e =>
        {
            Assert.Null(e.Excepcion);
            Assert.DoesNotContain("Tu código", e.Mensaje, StringComparison.Ordinal);
            Assert.DoesNotContain(codigo, RegexGuid().Replace(e.Mensaje, string.Empty));
        });
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex RegexGuid();

    [Fact(DisplayName = "016/RF-11: el reenvío respeta el límite por teléfono")]
    public async Task Reenvio_respeta_limite_por_telefono()
    {
        for (var i = 0; i < ServicioCodigoPedido.LimiteEnvios; i++)
        {
            _almacen.Envios.Add(EnvioCodigo.Crear(_resto.Id, _sucursal.Id, Guid.NewGuid(), Telefono, Ahora.AddMinutes(-30), true));
        }

        var error = await Assert.ThrowsAsync<DemasiadasSolicitudesException>(() => ReenviarAsync());

        Assert.Equal("Demasiados códigos para este número. Inténtalo más tarde", error.Message);
        Assert.Empty(_whatsApp.Mensajes);
        Assert.Equal(ServicioCodigoPedido.LimiteEnvios, _almacen.Envios.Count);
        Assert.Equal(VerificacionPedido.Reenvios, _verificacion.ReenviosRestantes);
        Assert.Equal(0, _verificaciones.Guardados);
    }

    [Fact(DisplayName = "016/RF-13: reenviar en un pedido expirado responde 409")]
    public async Task Reenviar_pedido_expirado_responde_409()
    {
        _pedido.Expirar();

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ReenviarAsync());

        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", error.Message);
        Assert.Empty(_whatsApp.Mensajes);
        Assert.Equal(0, _verificaciones.Guardados);
    }

    [Fact(DisplayName = "016/RF-13: reenviar en un pedido vencido lo expira y responde 409")]
    public async Task Reenviar_pedido_vencido_lo_expira()
    {
        _reloj.Ahora = Ahora.AddMinutes(15).AddTicks(1);

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ReenviarAsync());

        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", error.Message);
        Assert.Equal(EstadoPedido.Expirada, _pedido.Estado);
        Assert.Equal(1, _verificaciones.Guardados);
        Assert.Empty(_whatsApp.Mensajes);
        Assert.Equal(VerificacionPedido.Reenvios, _verificacion.ReenviosRestantes);
    }

    [Theory(DisplayName = "016/RF-13: reenviar en un pedido confirmado u otro estado responde Este pedido ya no se puede confirmar")]
    [InlineData(EstadoPedido.Confirmada)]
    [InlineData(EstadoPedido.EnPreparacion)]
    [InlineData(EstadoPedido.Cancelada)]
    public async Task Reenviar_en_otro_estado_responde_409(EstadoPedido estado)
    {
        ForzarEstado(_pedido, estado);

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ReenviarAsync());

        Assert.Equal("Este pedido ya no se puede confirmar", error.Message);
        Assert.Empty(_whatsApp.Mensajes);
    }

    [Fact(DisplayName = "016/RF-04: el reenvío trae codigoPrueba sólo con el modo de pruebas")]
    public async Task Codigo_prueba_solo_con_modo_pruebas()
    {
        var apagado = await ReenviarAsync();
        Assert.Null(apagado.CodigoPrueba);

        var encendido = await ReenviarAsync(modoPruebas: true);
        Assert.Equal(UltimoCodigoEnviado(), encendido.CodigoPrueba);
    }

    [Fact(DisplayName = "016/RF-14: reenviar un pedido que no existe responde Pedido no encontrado")]
    public async Task Pedido_inexistente_responde_404()
    {
        var error = await Assert.ThrowsAsync<NoEncontradoException>(() => ReenviarAsync(pedidoId: Guid.NewGuid()));

        Assert.Equal("Pedido no encontrado", error.Message);
        Assert.Empty(_whatsApp.Mensajes);
    }

    [Fact(DisplayName = "016/RF-09: un pedido de la 015 sin verificación recibe su primer código sin descontar")]
    public async Task Pedido_sin_verificacion_recibe_primer_codigo()
    {
        _almacen.Verificaciones.Clear();

        var reenviado = await ReenviarAsync();

        Assert.True(reenviado.CodigoEnviado);
        Assert.Equal(VerificacionPedido.Reenvios, reenviado.ReenviosRestantes);
        var creada = Assert.Single(_almacen.Verificaciones);
        Assert.Equal((_resto.Id, _sucursal.Id, _pedido.Id), (creada.RestauranteId, creada.SucursalId, creada.PedidoId));
        Assert.Equal("Confirmada", (await ConfirmarAsync(UltimoCodigoEnviado())).Estado);
    }

    [Fact(DisplayName = "016/RNF-02: tras tres recargas con conflicto el reenvío responde Inténtalo de nuevo sin enviar")]
    public async Task Conflicto_persistente_responde_intentalo_de_nuevo()
    {
        _almacen.Verificaciones.Clear();
        _verificaciones.ChoquesPendientes = 4;

        var error = await Assert.ThrowsAsync<ConflictoException>(() => ReenviarAsync());

        Assert.Equal("Inténtalo de nuevo", error.Message);
        Assert.Equal(3, _verificaciones.Recargas);
        Assert.Empty(_whatsApp.Mensajes);
        Assert.Empty(_almacen.Verificaciones);
    }
}
