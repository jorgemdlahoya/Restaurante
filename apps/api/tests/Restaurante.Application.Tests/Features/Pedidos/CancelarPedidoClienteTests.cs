using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Features.Pedidos.CancelarPedidoCliente;
using Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;
using Restaurante.Application.Features.Pedidos.ObtenerPedidoPublico;
using Restaurante.Application.Features.Pedidos.ReenviarCodigoPedido;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Restaurantes;
using Restaurante.Domain.Sucursales;
using RestauranteEntidad = Restaurante.Domain.Restaurantes.Restaurante;

namespace Restaurante.Application.Tests.Features.Pedidos;

/// <summary>Cancelación del pedido web por el cliente (018/HU-04).</summary>
public sealed class CancelarPedidoClienteTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private const string Telefono = "+525512345678";

    private readonly RestauranteEntidad _resto = RestauranteEntidad.Crear("Resto A", "resto-a", Paleta.Vacia, Ahora);
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly RestauranteRepositoryEnMemoria _restaurantes = new();
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly VerificacionPedidoRepositoryEnMemoria _verificaciones;
    private readonly EnviadorWhatsAppPrueba _whatsApp = new();
    private readonly NotificadorTableroEspia _notificador = new();
    private readonly Sucursal _sucursal;
    private readonly Pedido _pedido;

    public CancelarPedidoClienteTests()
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
        _almacen.Verificaciones.Add(VerificacionPedido.Crear(
            _resto.Id, _sucursal.Id, _pedido.Id, "4821", Ahora, _pedido.LimiteConfirmacion));
    }

    private Pedido NuevoPedido()
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var linea = new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m);
        return Pedido.Crear(_resto.Id, _sucursal.Id, 7, new DateOnly(2026, 11, 24), CanalPedido.Web,
            "José Ñúñez", Telefono, [linea], Guid.NewGuid(), Ahora);
    }

    private Task<PedidoPublicoDto> CancelarAsync(Guid? pedidoId = null) =>
        new CancelarPedidoClienteHandler(_pedidos, _verificaciones, _reloj)
            .Handle(new CancelarPedidoClienteCommand(pedidoId ?? _pedido.Id), CancellationToken.None);

    [Fact(DisplayName = "018/RF-15: el cliente cancela su pedido pendiente: queda Cancelada, sin WhatsApp ni aviso al tablero, y responde el pedido")]
    public async Task Cancela_el_pedido_pendiente()
    {
        _reloj.Ahora = Ahora.AddMinutes(3);

        var dto = await CancelarAsync();

        Assert.Equal(EstadoPedido.Cancelada, _pedido.Estado);
        Assert.Equal(Ahora.AddMinutes(3), _pedido.CanceladoEn);
        Assert.Null(_pedido.CanceladoPorUsuarioId);
        Assert.Equal(Pedido.MotivoCanceladoPorCliente, _pedido.MotivoCancelacion);
        Assert.Equal(1, _verificaciones.Guardados);
        Assert.Empty(_whatsApp.Mensajes);
        Assert.Empty(_notificador.Avisos);

        // La respuesta es la del GET del pedido: sin verificación porque ya no está pendiente.
        var consulta = await new ObtenerPedidoPublicoHandler(_pedidos, _verificaciones, _reloj)
            .Handle(new ObtenerPedidoPublicoQuery(_pedido.Id), CancellationToken.None);
        Assert.Equal(consulta, dto);
        Assert.Equal((7, "Cancelada", 30m, "5678"), (dto.Numero, dto.Estado, dto.Total, dto.TelefonoTerminacion));
        Assert.Null(dto.Verificacion);
    }

    [Fact(DisplayName = "018/RF-16: un pedido confirmado responde 409 Este pedido ya no se puede cancelar")]
    public async Task Pedido_confirmado_responde_409()
    {
        _pedido.Confirmar();

        var error = await Assert.ThrowsAsync<ConflictoException>(() => CancelarAsync());

        Assert.Equal("Este pedido ya no se puede cancelar", error.Message);
        Assert.Equal(EstadoPedido.Confirmada, _pedido.Estado);
    }

    [Fact(DisplayName = "018/RF-16: un pedido pendiente vencido se expira y responde 409 Tu pedido expiró. Vuelve a hacerlo")]
    public async Task Pedido_vencido_se_expira_y_responde_409()
    {
        _reloj.Ahora = _pedido.LimiteConfirmacion.AddSeconds(1);

        var error = await Assert.ThrowsAsync<ConflictoException>(() => CancelarAsync());

        Assert.Equal("Tu pedido expiró. Vuelve a hacerlo", error.Message);
        Assert.Equal(EstadoPedido.Expirada, _pedido.Estado);
        Assert.Equal(1, _verificaciones.Guardados);
    }

    [Fact(DisplayName = "018/RF-16: un pedido inexistente responde 404")]
    public async Task Pedido_inexistente_responde_404()
    {
        var error = await Assert.ThrowsAsync<NoEncontradoException>(() => CancelarAsync(Guid.NewGuid()));

        Assert.Equal("Pedido no encontrado", error.Message);
        Assert.Equal(EstadoPedido.PendienteConfirmacion, _pedido.Estado);
    }

    [Fact(DisplayName = "018/RF-18: confirmar o reenviar el código de un pedido cancelado responde 409 Este pedido ya no se puede confirmar sin enviar WhatsApp")]
    public async Task Confirmar_o_reenviar_un_pedido_cancelado_responde_409()
    {
        await CancelarAsync();

        var confirmar = await Assert.ThrowsAsync<ConflictoException>(() =>
            new ConfirmarPedidoWebHandler(_pedidos, _verificaciones, _reloj,
                CreadorTrabajosImpresionDePrueba.SinImpresoras(_reloj), new AvisosPedidoConfirmado(
                    _notificador, new NotificadorImpresionEspia(), new LoggerGrabador<AvisosPedidoConfirmado>()))
                .Handle(new ConfirmarPedidoWebCommand(_pedido.Id, "4821"), CancellationToken.None));
        var servicio = new ServicioCodigoPedido(
            _whatsApp, _verificaciones, _sucursales, _restaurantes, _reloj, new LoggerGrabador<ServicioCodigoPedido>());
        var reenviar = await Assert.ThrowsAsync<ConflictoException>(() =>
            new ReenviarCodigoPedidoHandler(_pedidos, _verificaciones, servicio, _reloj, new OpcionesVerificacion(false))
                .Handle(new ReenviarCodigoPedidoCommand(_pedido.Id), CancellationToken.None));

        Assert.Equal("Este pedido ya no se puede confirmar", confirmar.Message);
        Assert.Equal("Este pedido ya no se puede confirmar", reenviar.Message);
        Assert.Empty(_whatsApp.Mensajes);
        Assert.Empty(_notificador.Avisos);
        Assert.Equal(EstadoPedido.Cancelada, _pedido.Estado);
    }

    [Fact(DisplayName = "018/RF-16: el validador rechaza un id vacío")]
    public void Validador_rechaza_id_vacio()
    {
        var validador = new CancelarPedidoClienteValidator();

        Assert.False(validador.Validate(new CancelarPedidoClienteCommand(Guid.Empty)).IsValid);
        Assert.True(validador.Validate(new CancelarPedidoClienteCommand(Guid.NewGuid())).IsValid);
    }
}
