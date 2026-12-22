using Microsoft.Extensions.Logging;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Tablero.Reimpresion;
using Restaurante.Application.Tests.Comun;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;
using Restaurante.Domain.Usuarios;

namespace Restaurante.Application.Tests.Features.Tablero;

public sealed class ReimprimirTicketTests
{
    private static readonly DateTimeOffset Creado = new(2026, 12, 22, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 12, 22, 15, 30, 0, TimeSpan.Zero);
    private const string NombreCliente = "Ana López";
    private const string TelefonoCliente = "+525512345678";

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Guid _sucursalId = Guid.NewGuid();
    private readonly Guid _usuarioId = Guid.NewGuid();
    private readonly AlmacenPedidos _almacen = new();
    private readonly DispositivosImpresionEnMemoria _dispositivos;
    private readonly TrabajosImpresionEnMemoria _trabajos = new();
    private readonly NotificadorImpresionEspia _notificador = new();
    private readonly LoggerGrabador<ReimprimirTicketHandler> _log = new();

    public ReimprimirTicketTests()
    {
        _dispositivos = new DispositivosImpresionEnMemoria(new ContextoSucursalFalso(_sucursalId));
    }

    private void ConImpresora(EstacionImpresion estaciones = EstacionImpresion.Mostrador | EstacionImpresion.Cocina) =>
        _dispositivos.Dispositivos.Add(DispositivoImpresion.Crear(
            _restauranteId, _sucursalId, "Impresora", AnchoPapel.Mm80, estaciones, "huella", Creado));

    private Pedido Sembrar(EstadoPedido estado = EstadoPedido.Confirmada)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Tacos", "Orden", false, 130m, []);
        var pedido = Pedido.Crear(_restauranteId, _sucursalId, 7, new DateOnly(2026, 12, 22), CanalPedido.Web,
            NombreCliente, TelefonoCliente, [new LineaValidada(variante, [], 1, 130m)], Guid.NewGuid(), Creado);
        typeof(Pedido).GetProperty(nameof(Pedido.Estado))!.SetValue(pedido, estado);
        _almacen.Pedidos.Add(pedido);
        return pedido;
    }

    private TrabajoImpresion SembrarTrabajo(Pedido pedido, EstacionImpresion estacion, EstadoTrabajoImpresion estado,
        DateTimeOffset? reclamadoEn = null)
    {
        var trabajo = TrabajoImpresion.Crear(pedido, estacion, Creado);
        if (estado != EstadoTrabajoImpresion.Pendiente)
        {
            var dispositivo = Guid.NewGuid();
            trabajo.Reclamar(dispositivo, reclamadoEn ?? Ahora);
            if (estado != EstadoTrabajoImpresion.Enviado)
            {
                trabajo.InformarResultado(dispositivo, estado == EstadoTrabajoImpresion.Impreso, Ahora);
            }
        }

        _trabajos.Trabajos.Add(trabajo);
        return trabajo;
    }

    private Task<ReimpresionDto> Reimprimir(Guid pedidoId, EstacionImpresion estacion, Rol rol = Rol.Cajero)
    {
        var handler = new ReimprimirTicketHandler(
            new PedidoRepositoryEnMemoria(_almacen), new UsuarioActualFalso(_usuarioId, rol), _dispositivos, _trabajos,
            new RelojFijo(Ahora), _notificador, _log);
        return handler.Handle(new ReimprimirTicketCommand(pedidoId, estacion), CancellationToken.None);
    }

    /// <summary>Lanza el error esperado sin agregar trabajos ni avisar a los teléfonos.</summary>
    private async Task<TException> Rechaza<TException>(
        Guid pedidoId, EstacionImpresion estacion, Rol rol = Rol.Cajero) where TException : Exception
    {
        var antes = _trabajos.Trabajos.Count;

        var error = await Assert.ThrowsAsync<TException>(() => Reimprimir(pedidoId, estacion, rol));

        Assert.Equal(antes, _trabajos.Trabajos.Count);
        Assert.Empty(_notificador.Avisos);
        return error;
    }

    [Theory(DisplayName = "030/RF-01: en Confirmada, EnPreparacion y ListaParaEntrega crea un trabajo de reimpresión Pendiente y devuelve su id, el pedido y la estación")]
    [InlineData(EstadoPedido.Confirmada, EstacionImpresion.Mostrador)]
    [InlineData(EstadoPedido.EnPreparacion, EstacionImpresion.Cocina)]
    [InlineData(EstadoPedido.ListaParaEntrega, EstacionImpresion.Mostrador)]
    public async Task Crea_el_trabajo_de_reimpresion(EstadoPedido estado, EstacionImpresion estacion)
    {
        ConImpresora();
        var pedido = Sembrar(estado);

        var dto = await Reimprimir(pedido.Id, estacion);

        var trabajo = Assert.Single(_trabajos.Trabajos);
        Assert.Equal(new ReimpresionDto(trabajo.Id, pedido.Id, estacion.ToString()), dto);
        Assert.True(trabajo.EsReimpresion);
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, trabajo.Estado);
        Assert.Equal(estacion, trabajo.Estacion);
        Assert.Equal(Ahora, trabajo.CreadoEn);
    }

    [Fact(DisplayName = "030/RF-02: un pedido que no está en el contexto lanza NoEncontradoException")]
    public async Task Pedido_inexistente()
    {
        ConImpresora();
        Sembrar();

        await Rechaza<NoEncontradoException>(Guid.NewGuid(), EstacionImpresion.Cocina);
    }

    [Theory(DisplayName = "030/RF-03: en PendienteConfirmacion, Entregada, Expirada y Cancelada lanza ReimpresionNoPermitidaException con «Este pedido ya no se puede reimprimir»")]
    [InlineData(EstadoPedido.PendienteConfirmacion)]
    [InlineData(EstadoPedido.Entregada)]
    [InlineData(EstadoPedido.Expirada)]
    [InlineData(EstadoPedido.Cancelada)]
    public async Task Estado_no_reimprimible(EstadoPedido estado)
    {
        ConImpresora();
        var pedido = Sembrar(estado);

        var error = await Rechaza<ReimpresionNoPermitidaException>(pedido.Id, EstacionImpresion.Cocina);

        Assert.Equal("Este pedido ya no se puede reimprimir", error.Message);
    }

    [Fact(DisplayName = "030/RF-03: un Cancelada con su original todavía Pendiente responde que no se puede reimprimir, no que hay uno esperando")]
    public async Task Cancelada_con_original_pendiente()
    {
        ConImpresora();
        var pedido = Sembrar(EstadoPedido.Cancelada);
        SembrarTrabajo(pedido, EstacionImpresion.Cocina, EstadoTrabajoImpresion.Pendiente);

        var error = await Rechaza<ReimpresionNoPermitidaException>(pedido.Id, EstacionImpresion.Cocina);

        Assert.Equal("Este pedido ya no se puede reimprimir", error.Message);
    }

    [Theory(DisplayName = "030/RF-04: el validador rechaza Estacion nula, Ninguna y Mostrador|Cocina en el campo Estacion")]
    [InlineData(null)]
    [InlineData(EstacionImpresion.Ninguna)]
    [InlineData(EstacionImpresion.Mostrador | EstacionImpresion.Cocina)]
    [InlineData((EstacionImpresion)99)]
    public void El_validador_rechaza_estaciones_invalidas(EstacionImpresion? estacion)
    {
        var resultado = new ReimprimirTicketValidator().Validate(
            new ReimprimirTicketCommand(Guid.NewGuid(), estacion));

        var error = Assert.Single(resultado.Errors);
        Assert.Equal("Estacion", error.PropertyName);
    }

    [Fact(DisplayName = "030/RF-04: el validador acepta Mostrador y Cocina y rechaza un PedidoId vacío")]
    public void El_validador_acepta_una_estacion()
    {
        var validador = new ReimprimirTicketValidator();

        Assert.True(validador.Validate(new ReimprimirTicketCommand(Guid.NewGuid(), EstacionImpresion.Mostrador)).IsValid);
        Assert.True(validador.Validate(new ReimprimirTicketCommand(Guid.NewGuid(), EstacionImpresion.Cocina)).IsValid);
        Assert.False(validador.Validate(new ReimprimirTicketCommand(Guid.Empty, EstacionImpresion.Cocina)).IsValid);
    }

    [Theory(DisplayName = "030/RF-05: con un trabajo Pendiente o Enviado (también con el reclamo vencido) lanza ConflictoException con «Ya hay un ticket de Cocina esperando impresión»")]
    [InlineData(EstadoTrabajoImpresion.Pendiente, 0)]
    [InlineData(EstadoTrabajoImpresion.Enviado, 0)]
    [InlineData(EstadoTrabajoImpresion.Enviado, 10)]
    public async Task Con_un_trabajo_esperando(EstadoTrabajoImpresion estado, int minutosDesdeElReclamo)
    {
        ConImpresora();
        var pedido = Sembrar();
        SembrarTrabajo(pedido, EstacionImpresion.Cocina, estado, Ahora.AddMinutes(-minutosDesdeElReclamo));

        var error = await Rechaza<ConflictoException>(pedido.Id, EstacionImpresion.Cocina);

        Assert.Equal("Ya hay un ticket de Cocina esperando impresión", error.Message);
    }

    [Fact(DisplayName = "030/RF-05: con el original y una reimpresión ya Impreso crea otra reimpresión")]
    public async Task Con_todo_impreso_crea_otra_copia()
    {
        ConImpresora();
        var pedido = Sembrar();
        SembrarTrabajo(pedido, EstacionImpresion.Cocina, EstadoTrabajoImpresion.Impreso);
        SembrarTrabajo(pedido, EstacionImpresion.Cocina, EstadoTrabajoImpresion.Impreso);
        // Un trabajo esperando de la otra estación no bloquea.
        SembrarTrabajo(pedido, EstacionImpresion.Mostrador, EstadoTrabajoImpresion.Pendiente);

        var dto = await Reimprimir(pedido.Id, EstacionImpresion.Cocina);

        Assert.Equal(4, _trabajos.Trabajos.Count);
        Assert.Equal(dto.TrabajoId, _trabajos.Trabajos[^1].Id);
    }

    [Fact(DisplayName = "030/RF-06: con un trabajo Fallido lanza ConflictoException con «El ticket de Mostrador falló: reintenta desde el teléfono de impresión»")]
    public async Task Con_un_trabajo_fallido()
    {
        ConImpresora();
        var pedido = Sembrar();
        SembrarTrabajo(pedido, EstacionImpresion.Mostrador, EstadoTrabajoImpresion.Fallido);

        var error = await Rechaza<ConflictoException>(pedido.Id, EstacionImpresion.Mostrador);

        Assert.Equal("El ticket de Mostrador falló: reintenta desde el teléfono de impresión", error.Message);
    }

    [Fact(DisplayName = "030/RF-07: sin impresora activa para la estación lanza ConflictoException con «No hay una impresora activa para Cocina en esta sucursal», aunque además haya un trabajo esperando")]
    public async Task Sin_impresora_activa()
    {
        ConImpresora(EstacionImpresion.Mostrador);
        ConImpresora(EstacionImpresion.Cocina);
        _dispositivos.Dispositivos[^1].DarDeBaja(Creado);
        var pedido = Sembrar();
        SembrarTrabajo(pedido, EstacionImpresion.Cocina, EstadoTrabajoImpresion.Pendiente);

        var error = await Rechaza<ConflictoException>(pedido.Id, EstacionImpresion.Cocina);

        Assert.Equal("No hay una impresora activa para Cocina en esta sucursal", error.Message);
    }

    [Fact(DisplayName = "030/RF-08: tras crear, avisa a los teléfonos con el restaurante, la sucursal y el pedido")]
    public async Task Avisa_a_los_telefonos()
    {
        ConImpresora();
        var pedido = Sembrar();

        await Reimprimir(pedido.Id, EstacionImpresion.Cocina);

        var aviso = Assert.Single(_notificador.Avisos);
        Assert.Equal((_restauranteId, _sucursalId, pedido.Id),
            (aviso.RestauranteId, aviso.SucursalId, aviso.PedidoId));
    }

    [Fact(DisplayName = "030/RF-08: si el aviso a los teléfonos falla, lo registra y devuelve igual el DTO")]
    public async Task Si_el_aviso_falla_responde_igual()
    {
        ConImpresora();
        _notificador.Fallar = true;
        var pedido = Sembrar();

        var dto = await Reimprimir(pedido.Id, EstacionImpresion.Cocina);

        Assert.Equal(Assert.Single(_trabajos.Trabajos).Id, dto.TrabajoId);
        Assert.Contains(_log.Entradas, e => e.Nivel == LogLevel.Warning && e.Mensaje.Contains(pedido.Id.ToString()));
    }

    [Fact(DisplayName = "030/RF-09: si el guardado lanza TrabajoEsperandoException responde ConflictoException con el texto de RF-05")]
    public async Task Choque_concurrente()
    {
        ConImpresora();
        var pedido = Sembrar();
        _trabajos.ChocarAlGuardar = true;

        var error = await Assert.ThrowsAsync<ConflictoException>(
            () => Reimprimir(pedido.Id, EstacionImpresion.Cocina));

        Assert.Equal("Ya hay un ticket de Cocina esperando impresión", error.Message);
        Assert.Empty(_notificador.Avisos);
        Assert.Empty(_log.Entradas);
    }

    [Fact(DisplayName = "030/RF-15: un Cocinero reimprime Cocina")]
    public async Task Cocinero_reimprime_cocina()
    {
        ConImpresora();
        var pedido = Sembrar();

        var dto = await Reimprimir(pedido.Id, EstacionImpresion.Cocina, Rol.Cocinero);

        Assert.Equal("Cocina", dto.Estacion);
        Assert.Single(_trabajos.Trabajos);
    }

    [Fact(DisplayName = "030/RF-16: un Cocinero que pide Mostrador lanza ProhibidoException antes de leer los trabajos")]
    public async Task Cocinero_no_reimprime_mostrador()
    {
        ConImpresora();
        var pedido = Sembrar();

        await Rechaza<ProhibidoException>(pedido.Id, EstacionImpresion.Mostrador, Rol.Cocinero);

        Assert.Equal(0, _trabajos.ConsultasPorPedido);
    }

    [Fact(DisplayName = "030/RF-20: el trabajo guarda SolicitadoPorUsuarioId del usuario actual y el log «Reimpresión solicitada» lleva PedidoId, Estacion y UsuarioId, sin el nombre ni el teléfono del cliente")]
    public async Task Registra_quien_la_pidio()
    {
        ConImpresora();
        var pedido = Sembrar();

        await Reimprimir(pedido.Id, EstacionImpresion.Cocina);

        Assert.Equal(_usuarioId, Assert.Single(_trabajos.Trabajos).SolicitadoPorUsuarioId);
        var entrada = Assert.Single(_log.Entradas);
        Assert.Equal(LogLevel.Information, entrada.Nivel);
        Assert.StartsWith("Reimpresión solicitada", entrada.Mensaje);
        Assert.Contains(pedido.Id.ToString(), entrada.Mensaje);
        Assert.Contains("Cocina", entrada.Mensaje);
        Assert.Contains(_usuarioId.ToString(), entrada.Mensaje);
        Assert.DoesNotContain(NombreCliente, entrada.Mensaje);
        Assert.DoesNotContain(TelefonoCliente, entrada.Mensaje);
    }
}
