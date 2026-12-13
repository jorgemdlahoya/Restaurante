using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Pedidos;

/// <summary>Aviso a los tableros al confirmar un pedido web (017/RF-18, RF-20).</summary>
public class ConfirmarPedidoWebNotificacionTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Guid _sucursalId = Guid.NewGuid();
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly VerificacionPedidoRepositoryEnMemoria _verificaciones;
    private readonly NotificadorTableroEspia _notificador = new();
    private readonly LoggerGrabador<AvisosPedidoConfirmado> _log = new();
    private readonly Pedido _pedido;

    public ConfirmarPedidoWebNotificacionTests()
    {
        _pedidos = new(_almacen);
        _verificaciones = new(_almacen, new ContextoRestauranteFalso(_restauranteId));
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        _pedido = Pedido.Crear(_restauranteId, _sucursalId, 7, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)],
            Guid.NewGuid(), Ahora);
        _almacen.Pedidos.Add(_pedido);
        _almacen.Verificaciones.Add(
            VerificacionPedido.Crear(_restauranteId, _sucursalId, _pedido.Id, Codigo, Ahora, _pedido.LimiteConfirmacion));
    }

    private Task<PedidoConfirmadoDto> ConfirmarAsync(string codigo = Codigo) =>
        new ConfirmarPedidoWebHandler(_pedidos, _verificaciones, new RelojFijo(Ahora),
            CreadorTrabajosImpresionDePrueba.SinImpresoras(new RelojFijo(Ahora)),
            new AvisosPedidoConfirmado(_notificador, new NotificadorImpresionEspia(), _log))
            .Handle(new ConfirmarPedidoWebCommand(_pedido.Id, codigo), CancellationToken.None);

    [Fact(DisplayName = "017/RF-18: confirmar un pedido pendiente notifica Nuevo con su restaurante y sucursal")]
    public async Task Confirmar_pendiente_notifica_nuevo()
    {
        var guardadosAlAvisar = -1;
        _notificador.AlAvisar = () => guardadosAlAvisar = _verificaciones.Guardados;

        await ConfirmarAsync();

        var aviso = Assert.Single(_notificador.Avisos);
        Assert.Equal(
            new NotificadorTableroEspia.Aviso(_restauranteId, _sucursalId, _pedido.Id, TipoCambioTablero.Nuevo), aviso);
        // El aviso sale después de guardar.
        Assert.Equal(1, guardadosAlAvisar);
    }

    [Fact(DisplayName = "017/RF-18: confirmar un pedido ya confirmado no notifica")]
    public async Task Confirmar_ya_confirmado_no_notifica()
    {
        await ConfirmarAsync();
        _notificador.Avisos.Clear();

        var repetida = await ConfirmarAsync();

        Assert.Equal("Confirmada", repetida.Estado);
        Assert.Empty(_notificador.Avisos);
    }

    [Fact(DisplayName = "017/RF-18: un código incorrecto no notifica")]
    public async Task Codigo_incorrecto_no_notifica()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => ConfirmarAsync("0000"));

        Assert.Empty(_notificador.Avisos);
    }

    [Fact(DisplayName = "017/RF-20: si el notificador falla la confirmación responde igual")]
    public async Task Notificador_que_falla_no_cambia_la_respuesta()
    {
        _notificador.Fallar = true;

        var dto = await ConfirmarAsync();

        Assert.Equal(new PedidoConfirmadoDto(7, "Confirmada"), dto);
        Assert.Equal(EstadoPedido.Confirmada, _pedido.Estado);
        Assert.Single(_notificador.Avisos);
        // El fallo queda registrado como Warning, sólo con el id del pedido (sin nombre ni teléfono del cliente).
        var entrada = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Warning, entrada.Nivel);
        Assert.Contains(_pedido.Id.ToString(), entrada.Mensaje);
        Assert.DoesNotContain("Ñúñez", entrada.Mensaje);
        Assert.DoesNotContain("+525512345678", entrada.Mensaje);
        Assert.NotNull(entrada.Excepcion);
    }

    [Fact(DisplayName = "017/RF-18: un aviso correcto no registra advertencias")]
    public async Task Aviso_correcto_no_registra()
    {
        await ConfirmarAsync();

        Assert.Empty(_log.Entradas);
    }
}
