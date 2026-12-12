using Microsoft.Extensions.Logging;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Tablero.Acciones;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Tablero;

public sealed class AccionesTableroTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));
    private static readonly DateTimeOffset Ahora = new(2026, 12, 8, 15, 30, 0, TimeSpan.Zero);

    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _repo;
    private readonly NotificadorTableroEspia _notificador = new();
    private readonly LoggerGrabador<AccionTablero> _log = new();
    private readonly RelojFijoProveedor _tiempo = new(Ahora);
    private readonly AccionTablero _accion;
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly Guid _sucursalId;

    public AccionesTableroTests()
    {
        _repo = new PedidoRepositoryEnMemoria(_almacen);
        _accion = new AccionTablero(_repo, _notificador, _log);
        var restauranteId = Guid.NewGuid();
        _sucursales = new SucursalRepositoryEnMemoria(new ContextoRestauranteFalso(restauranteId));
        var sucursal = SucursalesDePrueba.Crear(restauranteId, "centro", "Centro", "CEN", "+525599990000");
        _sucursales.Sucursales.Add(sucursal);
        _sucursalId = sucursal.Id;
    }

    private Pedido Sembrar(EstadoPedido estado, bool pagado = false)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []);
        var pedido = Pedido.Crear(Guid.NewGuid(), _sucursalId, 1, new DateOnly(2026, 12, 8), CanalPedido.Web,
            "Ana López", "+525512345678", [new LineaValidada(variante, [], 1, 130m)], Guid.NewGuid(), Creado);
        if (pagado)
        {
            pedido.Confirmar();
            pedido.MarcarPagado(Creado.AddMinutes(5));
        }

        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);

        _almacen.Pedidos.Add(pedido);
        return pedido;
    }

    [Fact(DisplayName = "017/RF-06: iniciar preparación guarda y notifica Actualizado")]
    public async Task Iniciar_preparacion_guarda_y_notifica_actualizado()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);

        var dto = await new IniciarPreparacionHandler(_accion)
            .Handle(new IniciarPreparacionCommand(pedido.Id), CancellationToken.None);

        Assert.Equal(new AccionTableroDto(pedido.Id, "EnPreparacion", false, null), dto);
        Assert.Equal(EstadoPedido.EnPreparacion, pedido.Estado);
        Assert.Equal(1, _repo.Guardados);
        var aviso = Assert.Single(_notificador.Avisos);
        Assert.Equal(
            new NotificadorTableroEspia.Aviso(pedido.RestauranteId, pedido.SucursalId, pedido.Id, TipoCambioTablero.Actualizado),
            aviso);
    }

    [Fact(DisplayName = "017/RF-07: marcar lista guarda y notifica")]
    public async Task Marcar_lista_guarda_y_notifica()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);

        var dto = await new MarcarListaHandler(_accion, _sucursales, new EnviadorWhatsAppPrueba(), new BajasAvisosEnMemoria(), new LoggerGrabador<MarcarListaHandler>())
            .Handle(new MarcarListaCommand(pedido.Id), CancellationToken.None);

        Assert.Equal("ListaParaEntrega", dto.Estado);
        Assert.Equal(1, _repo.Guardados);
        Assert.Single(_notificador.Avisos);
    }

    [Fact(DisplayName = "017/RF-13: cobrar usa la hora del TimeProvider y repetirlo no guarda ni notifica")]
    public async Task Cobrar_usa_la_hora_del_time_provider_y_repetirlo_no_guarda_ni_notifica()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        var handler = new MarcarPagadoHandler(_accion, _tiempo);

        var primero = await handler.Handle(new MarcarPagadoCommand(pedido.Id), CancellationToken.None);
        _tiempo.Ahora = Ahora.AddMinutes(10);
        var segundo = await handler.Handle(new MarcarPagadoCommand(pedido.Id), CancellationToken.None);

        Assert.Equal(new AccionTableroDto(pedido.Id, "EnPreparacion", true, Ahora), primero);
        Assert.Equal(primero, segundo);
        Assert.Equal(1, _repo.Guardados);
        Assert.Single(_notificador.Avisos);
    }

    [Fact(DisplayName = "017/RF-14: entregar guarda y notifica")]
    public async Task Entregar_guarda_y_notifica()
    {
        var pedido = Sembrar(EstadoPedido.ListaParaEntrega, pagado: true);

        var dto = await new EntregarPedidoHandler(_accion)
            .Handle(new EntregarPedidoCommand(pedido.Id), CancellationToken.None);

        Assert.Equal("Entregada", dto.Estado);
        Assert.True(dto.Pagado);
        Assert.Equal(1, _repo.Guardados);
        Assert.Single(_notificador.Avisos);
    }

    [Fact(DisplayName = "017/RF-03: un pedido inexistente en el contexto lanza NoEncontrado")]
    public async Task Pedido_inexistente_lanza_no_encontrado()
    {
        await Assert.ThrowsAsync<NoEncontradoException>(() =>
            new MarcarListaHandler(_accion, _sucursales, new EnviadorWhatsAppPrueba(), new BajasAvisosEnMemoria(), new LoggerGrabador<MarcarListaHandler>()).Handle(new MarcarListaCommand(Guid.NewGuid()), CancellationToken.None));

        Assert.Empty(_notificador.Avisos);
    }

    [Fact(DisplayName = "017/RNF-05: un conflicto se reintenta una vez y el segundo responde El pedido cambió")]
    public async Task Un_conflicto_se_reintenta_una_vez_y_el_segundo_responde_el_pedido_cambio()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);
        _repo.ChoquesPendientes = 1;

        var dto = await new IniciarPreparacionHandler(_accion)
            .Handle(new IniciarPreparacionCommand(pedido.Id), CancellationToken.None);

        Assert.Equal("EnPreparacion", dto.Estado);
        Assert.Equal(1, _repo.Guardados);
        Assert.Single(_notificador.Avisos);

        var otro = Sembrar(EstadoPedido.Confirmada);
        _repo.ChoquesPendientes = 2;
        var error = await Assert.ThrowsAsync<ConflictoException>(() =>
            new IniciarPreparacionHandler(_accion).Handle(new IniciarPreparacionCommand(otro.Id), CancellationToken.None));

        Assert.Equal("El pedido cambió. Actualiza el tablero", error.Message);
        Assert.Equal(EstadoPedido.Confirmada, otro.Estado);
        Assert.Single(_notificador.Avisos);
    }

    [Fact(DisplayName = "017/RNF-05: si el conflicto lo causó otro cajero igual, el reintento no guarda ni notifica")]
    public async Task Si_otro_ya_aplico_la_misma_accion_el_reintento_no_guarda_ni_notifica()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _repo.ChoquesPendientes = 1;
        // Lo que otro proceso dejó guardado antes de que reintentemos: ya pagado.
        _repo.AlDescartar = () => pedido.MarcarPagado(Creado.AddMinutes(1));

        var dto = await new MarcarPagadoHandler(_accion, _tiempo)
            .Handle(new MarcarPagadoCommand(pedido.Id), CancellationToken.None);

        Assert.True(dto.Pagado);
        Assert.Equal(Creado.AddMinutes(1), dto.PagadoEn);
        Assert.Equal(0, _repo.Guardados);
        Assert.Empty(_notificador.Avisos);
    }

    [Fact(DisplayName = "017/RF-20: si el notificador falla la acción responde 200")]
    public async Task Si_el_notificador_falla_la_accion_responde_200()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);
        _notificador.Fallar = true;

        var dto = await new IniciarPreparacionHandler(_accion)
            .Handle(new IniciarPreparacionCommand(pedido.Id), CancellationToken.None);

        Assert.Equal("EnPreparacion", dto.Estado);
        Assert.Equal(1, _repo.Guardados);
        Assert.Single(_notificador.Avisos);
        var (nivel, mensaje, _) = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Warning, nivel);
        Assert.Contains(pedido.Id.ToString(), mensaje);
        Assert.DoesNotContain("Ana", mensaje);
        Assert.DoesNotContain("López", mensaje);
        Assert.DoesNotContain("+525512345678", mensaje);
    }

    [Fact(DisplayName = "017/RF-06: el validador rechaza un id vacío")]
    public void El_validador_rechaza_un_id_vacio()
    {
        Assert.False(new ValidadorIniciarPreparacion().Validate(new IniciarPreparacionCommand(Guid.Empty)).IsValid);
        Assert.False(new ValidadorMarcarLista().Validate(new MarcarListaCommand(Guid.Empty)).IsValid);
        Assert.False(new ValidadorMarcarPagado().Validate(new MarcarPagadoCommand(Guid.Empty)).IsValid);
        Assert.False(new ValidadorEntregarPedido().Validate(new EntregarPedidoCommand(Guid.Empty)).IsValid);
        Assert.True(new ValidadorMarcarLista().Validate(new MarcarListaCommand(Guid.NewGuid())).IsValid);
    }

    private sealed class RelojFijoProveedor(DateTimeOffset ahora) : TimeProvider
    {
        public DateTimeOffset Ahora { get; set; } = ahora;

        public override DateTimeOffset GetUtcNow() => Ahora;
    }
}
