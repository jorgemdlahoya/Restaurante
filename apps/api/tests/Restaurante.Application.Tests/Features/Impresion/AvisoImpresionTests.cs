using Microsoft.Extensions.Logging;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Features.Pedidos.ConfirmarPedidoWeb;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Impresion;

/// <summary>Aviso en tiempo real a los teléfonos de impresión al confirmar el pedido (021/RF-19, RF-20).</summary>
public class AvisoImpresionTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);
    private const string Codigo = "4821";

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Guid _sucursalId = Guid.NewGuid();
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;
    private readonly VerificacionPedidoRepositoryEnMemoria _verificaciones;
    private readonly DispositivosImpresionEnMemoria _dispositivos;
    private readonly NotificadorImpresionEspia _notificador = new();
    private readonly LoggerGrabador<AvisosPedidoConfirmado> _log = new();
    private readonly Pedido _pedido;

    public AvisoImpresionTests()
    {
        _pedidos = new(_almacen);
        _verificaciones = new(_almacen, new ContextoRestauranteFalso(_restauranteId));
        _dispositivos = new(new ContextoSucursalFalso(_sucursalId));
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        _pedido = Pedido.Crear(_restauranteId, _sucursalId, 7, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "José Ñúñez", "+525512345678", [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)],
            Guid.NewGuid(), Ahora);
        _almacen.Pedidos.Add(_pedido);
        _almacen.Verificaciones.Add(
            VerificacionPedido.Crear(_restauranteId, _sucursalId, _pedido.Id, Codigo, Ahora, _pedido.LimiteConfirmacion));
    }

    private void ConImpresora() => _dispositivos.Agregar(DispositivoImpresion.Crear(
        _restauranteId, _sucursalId, "Barra", AnchoPapel.Mm80,
        EstacionImpresion.Mostrador | EstacionImpresion.Cocina, new string('a', 64), Ahora));

    private Task<PedidoConfirmadoDto> ConfirmarAsync() =>
        new ConfirmarPedidoWebHandler(_pedidos, _verificaciones, new RelojFijo(Ahora),
            new Restaurante.Application.Features.Impresion.CreadorTrabajosImpresion(
                _dispositivos, new TrabajosImpresionEnMemoria(), new RelojFijo(Ahora)),
            new AvisosPedidoConfirmado(new NotificadorTableroEspia(), _notificador, _log))
            .Handle(new ConfirmarPedidoWebCommand(_pedido.Id, Codigo), CancellationToken.None);

    [Fact(DisplayName = "021/RF-19: tras confirmar con trabajos creados se avisa una vez con el id del pedido y CancellationToken.None")]
    public async Task Con_trabajos_avisa_una_vez()
    {
        ConImpresora();

        await ConfirmarAsync();

        var aviso = Assert.Single(_notificador.Avisos);
        Assert.Equal(_restauranteId, aviso.RestauranteId);
        Assert.Equal(_sucursalId, aviso.SucursalId);
        Assert.Equal(_pedido.Id, aviso.PedidoId);
        Assert.Equal(CancellationToken.None, aviso.Token);
    }

    [Fact(DisplayName = "021/RF-19: sin trabajos creados no se avisa")]
    public async Task Sin_trabajos_no_avisa()
    {
        await ConfirmarAsync();

        Assert.Empty(_notificador.Avisos);
    }

    [Fact(DisplayName = "021/RF-20: si el notificador lanza, la confirmación responde igual y el log sólo lleva el id del pedido")]
    public async Task Notificador_que_lanza_no_cambia_la_respuesta()
    {
        ConImpresora();
        _notificador.Fallar = true;

        var dto = await ConfirmarAsync();

        Assert.Equal(new PedidoConfirmadoDto(7, "Confirmada"), dto);
        Assert.Equal(EstadoPedido.Confirmada, _pedido.Estado);
        var entrada = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Warning, entrada.Nivel);
        Assert.Contains(_pedido.Id.ToString(), entrada.Mensaje);
        Assert.DoesNotContain("Ñúñez", entrada.Mensaje);
        Assert.DoesNotContain("+525512345678", entrada.Mensaje);
    }
}
