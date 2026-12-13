using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Pedidos;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Pedidos;

/// <summary>Avisos compartidos tras confirmar un pedido (025/RF-09, RF-18).</summary>
public class AvisosPedidoConfirmadoTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 14, 0, 0, TimeSpan.Zero);

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Guid _sucursalId = Guid.NewGuid();
    private readonly NotificadorTableroEspia _tablero = new();
    private readonly NotificadorImpresionEspia _impresion = new();
    private readonly LoggerGrabador<AvisosPedidoConfirmado> _log = new();
    private readonly Pedido _pedido;

    public AvisosPedidoConfirmadoTests()
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        _pedido = Pedido.Crear(_restauranteId, _sucursalId, 7, new DateOnly(2026, 12, 8), CanalPedido.WhatsAppBot,
            "José Ñúñez", "+525512345678", [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)],
            Guid.NewGuid(), Ahora);
    }

    private AvisosPedidoConfirmado Avisos() => new(_tablero, _impresion, _log);

    [Fact(DisplayName = "025/RF-18: AvisarAsync avisa Nuevo al tablero con el restaurante, la sucursal y el pedido")]
    public async Task Avisa_nuevo_al_tablero()
    {
        await Avisos().AvisarAsync(_pedido, false);

        var aviso = Assert.Single(_tablero.Avisos);
        Assert.Equal(
            new NotificadorTableroEspia.Aviso(_restauranteId, _sucursalId, _pedido.Id, TipoCambioTablero.Nuevo), aviso);
    }

    [Fact(DisplayName = "025/RF-09: con trabajos avisa a impresión y sin trabajos no")]
    public async Task Avisa_impresion_solo_con_trabajos()
    {
        await Avisos().AvisarAsync(_pedido, false);
        Assert.Empty(_impresion.Avisos);

        await Avisos().AvisarAsync(_pedido, true);
        var aviso = Assert.Single(_impresion.Avisos);
        Assert.Equal(_restauranteId, aviso.RestauranteId);
        Assert.Equal(_sucursalId, aviso.SucursalId);
        Assert.Equal(_pedido.Id, aviso.PedidoId);
        Assert.Equal(CancellationToken.None, aviso.Token);
    }

    [Fact(DisplayName = "025/RF-09: un fallo del tablero no impide el aviso a impresión ni lanza; un fallo de impresión no lanza")]
    public async Task Los_fallos_no_se_propagan()
    {
        _tablero.Fallar = true;
        await Avisos().AvisarAsync(_pedido, true);

        Assert.Single(_tablero.Avisos);
        Assert.Single(_impresion.Avisos);
        var entrada = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Warning, entrada.Nivel);
        Assert.Contains(_pedido.Id.ToString(), entrada.Mensaje);
        Assert.DoesNotContain("Ñúñez", entrada.Mensaje);
        Assert.DoesNotContain("+525512345678", entrada.Mensaje);

        _tablero.Fallar = false;
        _impresion.Fallar = true;
        await Avisos().AvisarAsync(_pedido, true);

        Assert.Equal(2, _log.Entradas.Count);
        Assert.All(_log.Entradas, e => Assert.Equal(LogLevel.Warning, e.Nivel));
    }
}
