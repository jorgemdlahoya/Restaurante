using Microsoft.Extensions.Logging;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Features.Tablero.Acciones;
using Restaurante.Application.Features.WhatsApp.Avisos;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Tablero;

public sealed class AvisoListaTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 8, 14, 0, 0, TimeSpan.FromHours(-6));
    private const string TelefonoCliente = "+525512345678";
    private const string WhatsAppSucursal = "+525599990000";
    private const string TextoEsperado = "¡Hola Ana! Tu orden #7 está lista. Ya puedes pasar a recogerla.";

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _repo;
    private readonly NotificadorTableroEspia _notificador = new();
    private readonly SucursalRepositoryEnMemoria _sucursales;
    private readonly EnviadorWhatsAppPrueba _enviador = new();
    private readonly BajasAvisosEnMemoria _bajas = new();
    private readonly LoggerGrabador<MarcarListaHandler> _log = new();
    private readonly LoggerGrabador<AccionTablero> _logAccion = new();
    private readonly Guid _sucursalId;
    private readonly MarcarListaHandler _handler;

    public AvisoListaTests()
    {
        _repo = new PedidoRepositoryEnMemoria(_almacen);
        _sucursales = new SucursalRepositoryEnMemoria(new ContextoRestauranteFalso(_restauranteId));
        var sucursal = SucursalesDePrueba.Crear(_restauranteId, "centro", "Centro", "CEN", WhatsAppSucursal);
        _sucursales.Sucursales.Add(sucursal);
        _sucursalId = sucursal.Id;

        var accion = new AccionTablero(_repo, _notificador, _logAccion);
        _handler = new MarcarListaHandler(accion, _sucursales, _enviador, _bajas, _log);
    }

    private Pedido Sembrar(EstadoPedido estado, int numero = 7, Guid? sucursalId = null)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []);
        var pedido = Pedido.Crear(_restauranteId, sucursalId ?? _sucursalId, numero, new DateOnly(2026, 12, 8),
            CanalPedido.Web, "Ana", TelefonoCliente, [new LineaValidada(variante, [], 1, 130m)], Guid.NewGuid(), Creado);
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
        _almacen.Pedidos.Add(pedido);
        return pedido;
    }

    private Task<AccionTableroDto> Lista(Guid id) =>
        _handler.Handle(new MarcarListaCommand(id), CancellationToken.None);

    [Fact(DisplayName = "020/RF-01: MensajeLista.Texto da el texto exacto")]
    public void Texto_exacto()
    {
        Assert.Equal(TextoEsperado, MensajeLista.Texto("Ana", 7));
    }

    [Fact(DisplayName = "020/RF-01: marcar Lista un pedido EnPreparacion envía el aviso")]
    public async Task Marcar_lista_envia_el_aviso()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);

        await Lista(pedido.Id);

        var mensaje = Assert.Single(_enviador.Mensajes);
        Assert.Equal((WhatsAppSucursal, TelefonoCliente, TextoEsperado), mensaje);
        Assert.False(pedido.AvisoListaFallido);
    }

    [Fact(DisplayName = "031/RF-02: el aviso de orden lista es OrdenLista(nombre, número) con el origen de la sucursal")]
    public async Task Marcar_lista_envia_el_aviso_tipado()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);

        await Lista(pedido.Id);

        var (origen, telefono, aviso) = Assert.Single(_enviador.Avisos);
        Assert.Equal(new OrigenWhatsApp(_sucursalId, WhatsAppSucursal, null), origen);
        Assert.Equal(TelefonoCliente, telefono);
        Assert.Equal(new AvisoWhatsApp.OrdenLista("Ana", 7), aviso);
    }

    [Fact(DisplayName = "031/RF-02: el origen lleva el PhoneNumberId de la sucursal")]
    public async Task El_origen_lleva_el_phone_number_id_de_la_sucursal()
    {
        var sucursal = SucursalesDePrueba.Crear(
            _restauranteId, "norte", "Norte", "NOR", "+525588880000", "109876543210987");
        _sucursales.Sucursales.Add(sucursal);
        var pedido = Sembrar(EstadoPedido.EnPreparacion, sucursalId: sucursal.Id);

        await Lista(pedido.Id);

        var (origen, _, _) = Assert.Single(_enviador.Avisos);
        Assert.Equal(new OrigenWhatsApp(sucursal.Id, "+525588880000", "109876543210987"), origen);
    }

    [Fact(DisplayName = "031/RF-07: con baja de avisos, marcar lista no llama al enviador")]
    public async Task Con_baja_de_avisos_no_se_llama_al_enviador()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        await _bajas.DarDeBajaAsync(_restauranteId, _sucursalId, TelefonoCliente, Creado, CancellationToken.None);

        await Lista(pedido.Id);

        Assert.Empty(_enviador.Avisos);
    }

    [Fact(DisplayName = "020/RF-02: un pedido ya ListaParaEntrega no envía nada")]
    public async Task Ya_lista_no_envia()
    {
        var pedido = Sembrar(EstadoPedido.ListaParaEntrega);

        var dto = await Lista(pedido.Id);

        Assert.Equal("ListaParaEntrega", dto.Estado);
        Assert.Empty(_enviador.Mensajes);
        Assert.Empty(_notificador.Avisos);
        Assert.False(pedido.AvisoListaFallido);
    }

    [Fact(DisplayName = "020/RF-02: el envío ocurre después de guardar y avisar al tablero")]
    public async Task El_envio_ocurre_tras_guardar_y_avisar()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        var observado = new EnviadorObservador(_repo, _notificador);
        var handler = new MarcarListaHandler(
            new AccionTablero(_repo, _notificador, _logAccion), _sucursales, observado, _bajas, _log);

        await handler.Handle(new MarcarListaCommand(pedido.Id), CancellationToken.None);

        Assert.True(observado.Llamado);
        Assert.Equal(1, observado.GuardadosAlEnviar);
        Assert.Equal(1, observado.AvisosAlEnviar);
    }

    [Fact(DisplayName = "020/RF-03: Lista sobre un pedido Confirmada lanza la transición inválida y no envía")]
    public async Task Lista_sobre_confirmada_lanza_y_no_envia()
    {
        var pedido = Sembrar(EstadoPedido.Confirmada);

        await Assert.ThrowsAsync<TransicionInvalidaException>(() => Lista(pedido.Id));

        Assert.Empty(_enviador.Mensajes);
        Assert.False(pedido.AvisoListaFallido);
    }

    [Theory(DisplayName = "020/RF-04: la respuesta es la de 017 con envío correcto y con envío fallido")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task La_respuesta_es_la_de_017(bool fallar)
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _enviador.Fallar = fallar;

        var dto = await Lista(pedido.Id);

        Assert.Equal(new AccionTableroDto(pedido.Id, "ListaParaEntrega", pedido.Pagado, pedido.PagadoEn), dto);
    }

    [Theory(DisplayName = "020/RF-05: un envío fallido marca el pedido, lo guarda y avisa al tablero")]
    [InlineData("falso")]
    [InlineData("lanza")]
    [InlineData("sucursal")]
    public async Task Un_envio_fallido_marca_guarda_y_avisa(string caso)
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion, sucursalId: caso == "sucursal" ? Guid.NewGuid() : null);
        _enviador.Fallar = caso == "falso";
        _enviador.Lanzar = caso == "lanza";

        await Lista(pedido.Id);

        Assert.Equal(EstadoPedido.ListaParaEntrega, pedido.Estado);
        Assert.True(pedido.AvisoListaFallido);
        Assert.Equal(2, _repo.Guardados);
        Assert.Equal(2, _notificador.Avisos.Count);
        Assert.All(_notificador.Avisos, a => Assert.Equal(TipoCambioTablero.Actualizado, a.Tipo));
        Assert.All(_notificador.Avisos, a => Assert.Equal(pedido.Id, a.PedidoId));
    }

    [Fact(DisplayName = "020/RF-08: la marca de aviso fallido avisa a los tableros de la sucursal del pedido con Actualizado")]
    public async Task La_marca_avisa_a_los_tableros_con_actualizado()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _enviador.Fallar = true;
        var guardadosAlAvisar = new List<int>();
        _notificador.AlAvisar = () => guardadosAlAvisar.Add(_repo.Guardados);

        await Lista(pedido.Id);

        Assert.Equal(2, _notificador.Avisos.Count);
        Assert.Equal(
            new NotificadorTableroEspia.Aviso(_restauranteId, _sucursalId, pedido.Id, TipoCambioTablero.Actualizado),
            _notificador.Avisos[1]);
        // El segundo aviso llega después de guardar la marca.
        Assert.Equal([1, 2], guardadosAlAvisar);
        Assert.True(pedido.AvisoListaFallido);
    }

    [Fact(DisplayName = "023/RF-21: con baja activa, marcar lista no llama al enviador y deja AvisoListaFallido")]
    public async Task Con_baja_activa_no_envia_y_marca_aviso_fallido()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        await _bajas.DarDeBajaAsync(_restauranteId, _sucursalId, TelefonoCliente, Creado, CancellationToken.None);

        var dto = await Lista(pedido.Id);

        Assert.Empty(_enviador.Mensajes);
        Assert.Equal("ListaParaEntrega", dto.Estado);
        Assert.True(pedido.AvisoListaFallido);
        var (_, mensaje, _) = Assert.Single(_log.Entradas);
        Assert.DoesNotContain(TelefonoCliente, mensaje);
    }

    [Fact(DisplayName = "023/RF-21: la baja de otra sucursal no impide el aviso")]
    public async Task La_baja_de_otra_sucursal_no_impide_el_aviso()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        await _bajas.DarDeBajaAsync(_restauranteId, Guid.NewGuid(), TelefonoCliente, Creado, CancellationToken.None);

        await Lista(pedido.Id);

        Assert.Single(_enviador.Mensajes);
        Assert.False(pedido.AvisoListaFallido);
    }

    [Fact(DisplayName = "023/RF-21: un error al consultar la baja cuenta como no enviado")]
    public async Task Un_error_al_consultar_la_baja_cuenta_como_no_enviado()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        var handler = new MarcarListaHandler(
            new AccionTablero(_repo, _notificador, _logAccion), _sucursales, _enviador, new BajasQueLanzan(), _log);

        var dto = await handler.Handle(new MarcarListaCommand(pedido.Id), CancellationToken.None);

        Assert.Equal("ListaParaEntrega", dto.Estado);
        Assert.Empty(_enviador.Mensajes);
        Assert.True(pedido.AvisoListaFallido);
    }

    private sealed class BajasQueLanzan : IBajaAvisosRepository
    {
        public Task<bool> EstaDadoDeBajaAsync(Guid sucursalId, string telefono, CancellationToken ct) =>
            throw new InvalidOperationException("fallo");

        public Task DarDeBajaAsync(Guid restauranteId, Guid sucursalId, string telefono, DateTimeOffset ahora, CancellationToken ct) =>
            Task.CompletedTask;

        public Task QuitarAsync(Guid sucursalId, string telefono, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact(DisplayName = "020/RF-05: un envío correcto no marca el pedido")]
    public async Task Un_envio_correcto_no_marca()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);

        await Lista(pedido.Id);

        Assert.False(pedido.AvisoListaFallido);
        Assert.Equal(1, _repo.Guardados);
        Assert.Single(_notificador.Avisos);
        Assert.Empty(_log.Entradas);
    }

    [Theory(DisplayName = "020/RF-09: el log del fallo lleva el id y no el nombre, el teléfono ni el texto")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task El_log_lleva_solo_el_id(bool lanzar)
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _enviador.Fallar = !lanzar;
        _enviador.Lanzar = lanzar;

        await Lista(pedido.Id);

        var (nivel, mensaje, excepcion) = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Warning, nivel);
        Assert.Contains(pedido.Id.ToString(), mensaje);
        Assert.DoesNotContain("Ana", mensaje);
        Assert.DoesNotContain(TelefonoCliente, mensaje);
        Assert.DoesNotContain(WhatsAppSucursal, mensaje);
        Assert.DoesNotContain("orden #7", mensaje);
        Assert.Null(excepcion);
        Assert.All(_logAccion.Entradas, e => Assert.DoesNotContain("Ana", e.Mensaje));
    }

    [Fact(DisplayName = "020/RNF-02: un conflicto al guardar la marca recarga y la reaplica")]
    public async Task Un_conflicto_al_guardar_la_marca_recarga_y_reaplica()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _enviador.Fallar = true;
        // El guardado de la transición pasa; el de la marca choca una vez, y entre tanto Caja marca "Pagado".
        _repo.AlGuardar = () =>
        {
            _repo.AlGuardar = null;
            _repo.ChoquesPendientes = 1;
            _repo.AlDescartar = () => pedido.MarcarPagado(Creado.AddMinutes(5));
        };

        await Lista(pedido.Id);

        Assert.True(pedido.AvisoListaFallido);
        Assert.True(pedido.Pagado);
        Assert.Equal(EstadoPedido.ListaParaEntrega, pedido.Estado);
        Assert.Equal(2, _repo.Guardados);
    }

    [Fact(DisplayName = "020/RNF-02: dos conflictos al guardar la marca registran el id y no lanzan")]
    public async Task Dos_conflictos_al_guardar_la_marca_registran_el_id_y_no_lanzan()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _enviador.Fallar = true;
        _repo.AlGuardar = () =>
        {
            _repo.AlGuardar = null;
            _repo.ChoquesPendientes = 2;
        };

        var dto = await Lista(pedido.Id);

        Assert.Equal("ListaParaEntrega", dto.Estado);
        Assert.Equal(1, _repo.Guardados);
        var (nivel, mensaje, excepcion) = Assert.Single(_logAccion.Entradas);
        Assert.Equal(LogLevel.Warning, nivel);
        Assert.Contains(pedido.Id.ToString(), mensaje);
        Assert.DoesNotContain("Ana", mensaje);
        Assert.DoesNotContain(TelefonoCliente, mensaje);
        Assert.Null(excepcion);
    }

    [Fact(DisplayName = "020/RF-05: un fallo inesperado al guardar la marca no cambia la respuesta a Cocina")]
    public async Task Un_fallo_inesperado_al_guardar_la_marca_no_cambia_la_respuesta()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _enviador.Fallar = true;
        _repo.AlGuardar = () =>
        {
            _repo.AlGuardar = null;
            _repo.ChoquesPendientes = 1;
            _repo.AlDescartar = () => throw new InvalidOperationException("fallo inesperado Ana " + TelefonoCliente);
        };

        var dto = await Lista(pedido.Id);

        Assert.Equal(new AccionTableroDto(pedido.Id, "ListaParaEntrega", pedido.Pagado, pedido.PagadoEn), dto);
        var (nivel, mensaje, excepcion) = Assert.Single(_logAccion.Entradas);
        Assert.Equal(LogLevel.Warning, nivel);
        Assert.Contains(pedido.Id.ToString(), mensaje);
        Assert.DoesNotContain("Ana", mensaje);
        Assert.DoesNotContain(TelefonoCliente, mensaje);
        Assert.Null(excepcion);
    }

    [Theory(DisplayName = "020/RNF-01: con el token de la petición cancelado tras guardar se envía y se marca igual")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Con_el_token_cancelado_tras_guardar_se_envia_y_se_marca_igual(bool fallar)
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _enviador.Fallar = fallar;
        using var cts = new CancellationTokenSource();
        _repo.AlGuardar = () =>
        {
            _repo.AlGuardar = null;
            cts.Cancel();
        };

        var dto = await _handler.Handle(new MarcarListaCommand(pedido.Id), cts.Token);

        Assert.Equal("ListaParaEntrega", dto.Estado);
        Assert.Equal(fallar, pedido.AvisoListaFallido);
        Assert.Equal(fallar ? 0 : 1, _enviador.Mensajes.Count);
        Assert.Equal(fallar ? 2 : 1, _repo.Guardados);
    }

    [Fact(DisplayName = "020/RF-02: dos Lista a la vez (conflicto en la transición) envían un solo aviso")]
    public async Task Dos_lista_a_la_vez_envian_un_solo_aviso()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        _repo.ChoquesPendientes = 1;
        // La otra petición ya marcó Lista (y envió su aviso) antes de que reintentemos.
        _repo.AlDescartar = () => pedido.MarcarLista();

        var dto = await Lista(pedido.Id);

        Assert.Equal("ListaParaEntrega", dto.Estado);
        Assert.Empty(_enviador.Mensajes);
        Assert.False(pedido.AvisoListaFallido);
    }

    [Fact(DisplayName = "020/RF-05: si el pedido se entregó antes de guardar la marca, la marca se guarda sin error")]
    public async Task Si_el_pedido_se_entrego_antes_de_la_marca_se_guarda_sin_error()
    {
        var pedido = Sembrar(EstadoPedido.EnPreparacion);
        // Caja entrega el pedido mientras se intenta el envío, que además falla.
        var enviador = new EnviadorObservador(_repo, _notificador, resultado: false)
        {
            AlEnviar = () => typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, EstadoPedido.Entregada),
        };
        var handler = new MarcarListaHandler(
            new AccionTablero(_repo, _notificador, _logAccion), _sucursales, enviador, _bajas, _log);

        var dto = await handler.Handle(new MarcarListaCommand(pedido.Id), CancellationToken.None);

        Assert.Equal("ListaParaEntrega", dto.Estado);
        Assert.Equal(EstadoPedido.Entregada, pedido.Estado);
        Assert.True(pedido.AvisoListaFallido);
        Assert.Equal(2, _repo.Guardados);
        Assert.Empty(_logAccion.Entradas);
    }

    /// <summary>Enviador que anota cuántos guardados y avisos había cuando se le pidió enviar.</summary>
    private sealed class EnviadorObservador(
        PedidoRepositoryEnMemoria repo, NotificadorTableroEspia notificador, bool resultado = true)
        : IEnviadorWhatsApp
    {
        public Action? AlEnviar { get; set; }

        public bool Llamado { get; private set; }

        public int GuardadosAlEnviar { get; private set; }

        public int AvisosAlEnviar { get; private set; }

        public Task<bool> EnviarAsync(OrigenWhatsApp origen, string telefonoCliente, AvisoWhatsApp aviso, CancellationToken ct)
        {
            Llamado = true;
            GuardadosAlEnviar = repo.Guardados;
            AvisosAlEnviar = notificador.Avisos.Count;
            AlEnviar?.Invoke();
            return Task.FromResult(resultado);
        }
    }
}
