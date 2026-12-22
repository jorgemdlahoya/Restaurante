using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Impresion;
using Restaurante.Application.Tests.Dobles;
using Restaurante.Domain.Impresion;
using Restaurante.Domain.Pedidos;

namespace Restaurante.Application.Tests.Features.Impresion;

/// <summary>Cola del teléfono: lista, reclamo y resultado de los trabajos de impresión (021/RF-14 a RF-18).</summary>
public class ColaImpresionTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 10, 13, 0, 0, TimeSpan.Zero);

    private readonly Guid _restauranteId = Guid.NewGuid();
    private readonly Guid _sucursalId = Guid.NewGuid();
    private readonly TrabajosImpresionEnMemoria _trabajos = new();
    private readonly RelojFijo _reloj = new(Ahora);
    private readonly DispositivoFalso _dispositivo = new(Guid.NewGuid(), EstacionImpresion.Cocina);
    private readonly AlmacenPedidos _almacen = new();
    private readonly PedidoRepositoryEnMemoria _pedidos;

    public ColaImpresionTests() => _pedidos = new PedidoRepositoryEnMemoria(_almacen);

    private TrabajoImpresion Trabajo(EstacionImpresion estacion, DateTimeOffset creadoEn, int numero = 1)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var pedido = Pedido.Crear(_restauranteId, _sucursalId, numero, DateOnly.FromDateTime(creadoEn.UtcDateTime),
            CanalPedido.Web, "José Ñúñez", "+525512345678",
            [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)], Guid.NewGuid(), creadoEn);
        _almacen.Pedidos.Add(pedido);
        var trabajo = TrabajoImpresion.Crear(pedido, estacion, creadoEn);
        _trabajos.Agregar(trabajo);
        return trabajo;
    }

    /// <summary>Cancela el pedido del trabajo (el cliente cancela antes de confirmar).</summary>
    private void CancelarPedido(TrabajoImpresion trabajo) =>
        _almacen.Pedidos.Single(p => p.Id == trabajo.PedidoId).CancelarPorCliente(Ahora);

    private static byte[] Bytes(TrabajoReclamadoDto dto) => Convert.FromBase64String(dto.Ticket);

    private Task<IReadOnlyList<TrabajoImpresionDto>> ListarAsync() =>
        new ListarTrabajosDisponiblesHandler(_trabajos, _dispositivo, _reloj)
            .Handle(new ListarTrabajosDisponiblesQuery(), CancellationToken.None);

    private Task<TrabajoReclamadoDto> ReclamarAsync(Guid id, ITrabajoImpresionRepository? repo = null) =>
        new ReclamarTrabajoHandler(repo ?? _trabajos, _pedidos, _dispositivo, _reloj)
            .Handle(new ReclamarTrabajoCommand(id), CancellationToken.None);

    private Task<TrabajoImpresionDto> InformarAsync(Guid id, bool impreso) =>
        new InformarResultadoTrabajoHandler(_trabajos, _dispositivo, _reloj)
            .Handle(new InformarResultadoTrabajoCommand(id, impreso), CancellationToken.None);

    [Fact(DisplayName = "021/RF-14: la lista trae Pendiente, Fallido y reclamos vencidos de las estaciones del dispositivo, del más antiguo al más reciente")]
    public async Task Lista_disponibles_en_orden()
    {
        var reciente = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1), numero: 4);
        var vencido = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-10), numero: 1);
        vencido.Reclamar(Guid.NewGuid(), Ahora.AddMinutes(-3));
        var vigente = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-9), numero: 2);
        vigente.Reclamar(Guid.NewGuid(), Ahora.AddMinutes(-1));
        var fallido = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-8), numero: 3);
        var otro = Guid.NewGuid();
        fallido.Reclamar(otro, Ahora.AddMinutes(-8));
        fallido.InformarResultado(otro, impreso: false, Ahora.AddMinutes(-8));
        var impreso = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-7), numero: 5);
        impreso.Reclamar(otro, Ahora.AddMinutes(-7));
        impreso.InformarResultado(otro, impreso: true, Ahora.AddMinutes(-7));
        Trabajo(EstacionImpresion.Mostrador, Ahora.AddMinutes(-20), numero: 6);

        var lista = await ListarAsync();

        Assert.Equal([vencido.Id, fallido.Id, reciente.Id], lista.Select(t => t.Id));
        var primero = lista[0];
        Assert.Equal(vencido.PedidoId, primero.PedidoId);
        Assert.Equal(1, primero.NumeroOrden);
        Assert.Equal("Cocina", primero.Estacion);
        Assert.Equal("Enviado", primero.Estado);
        Assert.Equal(1, primero.Intentos);
        Assert.Equal("Fallido", lista[1].Estado);
        Assert.Equal("Pendiente", lista[2].Estado);
    }

    [Fact(DisplayName = "021/RF-15: reclamar devuelve el trabajo Enviado; reclamarlo de nuevo devuelve lo mismo")]
    public async Task Reclamar_y_repetir()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));

        var primero = await ReclamarAsync(trabajo.Id);
        _reloj.Ahora = Ahora.AddSeconds(30);
        var segundo = await ReclamarAsync(trabajo.Id);

        Assert.Equal("Enviado", primero.Estado);
        Assert.Equal(1, primero.Intentos);
        Assert.Equal(primero, segundo);
        Assert.Equal(_dispositivo.Id, trabajo.DispositivoId);
        Assert.Equal(Ahora, trabajo.ReclamadoEn);
    }

    [Fact(DisplayName = "021/RF-16: si GuardarCambiosAsync lanza ConflictoConcurrenciaException, reclamar lanza ConflictoException con el mensaje exacto")]
    public async Task Conflicto_de_concurrencia_es_409()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));

        var error = await Assert.ThrowsAsync<ConflictoException>(() =>
            ReclamarAsync(trabajo.Id, new TrabajosQueChocan(_trabajos)));

        Assert.Equal("El trabajo ya lo tomó otro dispositivo.", error.Message);
    }

    [Fact(DisplayName = "021/RF-16: reclamar un trabajo que otro dispositivo tiene vigente lanza el conflicto sin cambiarlo")]
    public async Task Reclamo_ajeno_vigente()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));
        var otro = Guid.NewGuid();
        trabajo.Reclamar(otro, Ahora.AddMinutes(-1));

        var error = await Assert.ThrowsAsync<TrabajoNoDisponibleException>(() => ReclamarAsync(trabajo.Id));

        Assert.Equal("El trabajo ya lo tomó otro dispositivo.", error.Message);
        Assert.Equal(otro, trabajo.DispositivoId);
        Assert.Equal(1, trabajo.Intentos);
    }

    [Fact(DisplayName = "021/RF-17: informar impreso pasa el trabajo a Impreso; sin reclamo lanza el conflicto")]
    public async Task Informar_resultado()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));
        var sinReclamo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1), numero: 2);
        await ReclamarAsync(trabajo.Id);

        var resultado = await InformarAsync(trabajo.Id, impreso: true);
        var repetido = await InformarAsync(trabajo.Id, impreso: true);
        var error = await Assert.ThrowsAsync<TrabajoNoReclamadoException>(() => InformarAsync(sinReclamo.Id, impreso: true));

        Assert.Equal("Impreso", resultado.Estado);
        Assert.Equal(resultado, repetido);
        Assert.Equal("El trabajo no está reclamado por este dispositivo.", error.Message);
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, sinReclamo.Estado);
    }

    [Fact(DisplayName = "021/RF-18: un trabajo de una estación que el dispositivo no atiende o inexistente → NoEncontradoException")]
    public async Task Estacion_ajena_o_inexistente_es_404()
    {
        var mostrador = Trabajo(EstacionImpresion.Mostrador, Ahora.AddMinutes(-1));

        await Assert.ThrowsAsync<NoEncontradoException>(() => ReclamarAsync(mostrador.Id));
        await Assert.ThrowsAsync<NoEncontradoException>(() => ReclamarAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<NoEncontradoException>(() => InformarAsync(mostrador.Id, impreso: true));
        await Assert.ThrowsAsync<NoEncontradoException>(() => InformarAsync(Guid.NewGuid(), impreso: false));
        Assert.Equal(EstadoTrabajoImpresion.Pendiente, mostrador.Estado);
    }

    [Fact(DisplayName = "022/RF-01: reclamar devuelve el trabajo Enviado y un ticket base64 que empieza por 1B 40")]
    public async Task Reclamar_entrega_el_ticket()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1), numero: 12);

        var dto = await ReclamarAsync(trabajo.Id);

        Assert.Equal("Enviado", dto.Estado);
        Assert.Equal(1, dto.Intentos);
        Assert.Equal(12, dto.NumeroOrden);
        Assert.Equal("Cocina", dto.Estacion);
        Assert.Equal(trabajo.PedidoId, dto.PedidoId);
        var bytes = Bytes(dto);
        Assert.Equal([0x1B, 0x40], bytes[..2]);
        Assert.Equal([0x1D, 0x56, 0x42, 0x03], bytes[^4..]);
    }

    [Fact(DisplayName = "022/RF-02: un dispositivo de 80 mm recibe el ticket de 48 columnas y uno de 58 mm el de 32")]
    public async Task Ticket_con_el_ancho_del_dispositivo()
    {
        var trabajo58 = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1), numero: 1);
        var trabajo80 = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1), numero: 2);

        _dispositivo.Ancho = AnchoPapel.Mm58;
        var ticket58 = System.Text.Encoding.ASCII.GetString(Bytes(await ReclamarAsync(trabajo58.Id)));
        _dispositivo.Ancho = AnchoPapel.Mm80;
        var ticket80 = System.Text.Encoding.ASCII.GetString(Bytes(await ReclamarAsync(trabajo80.Id)));

        Assert.Contains(new string('-', 32) + "\n", ticket58);
        Assert.DoesNotContain(new string('-', 33), ticket58);
        Assert.Contains(new string('-', 48) + "\n", ticket80);
    }

    [Fact(DisplayName = "022/RF-12: reclamar un trabajo cuyo pedido está Cancelada lo deja Descartado, no arma ticket y lanza PedidoCanceladoException")]
    public async Task Pedido_cancelado_descarta_el_trabajo()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));
        CancelarPedido(trabajo);

        var error = await Assert.ThrowsAsync<PedidoCanceladoException>(() => ReclamarAsync(trabajo.Id));

        Assert.Equal("El pedido de este trabajo fue cancelado.", error.Message);
        Assert.Equal(EstadoTrabajoImpresion.Descartado, trabajo.Estado);
        Assert.Equal(0, trabajo.Intentos);
        Assert.Null(trabajo.DispositivoId);
        Assert.Equal(0, _pedidos.ConsultasDatosTicket);
    }

    [Fact(DisplayName = "022/RF-12: reclamar un trabajo ya Descartado lanza PedidoCanceladoException")]
    public async Task Trabajo_descartado_sigue_dando_409()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));
        Assert.True(trabajo.Descartar(Ahora));

        await Assert.ThrowsAsync<PedidoCanceladoException>(() => ReclamarAsync(trabajo.Id));

        Assert.Equal(EstadoTrabajoImpresion.Descartado, trabajo.Estado);
        Assert.Equal(0, _pedidos.ConsultasDatosTicket);
    }

    [Fact(DisplayName = "022/RF-12: el mismo dispositivo que repite el reclamo vigente de un pedido cancelado después recibe 409")]
    public async Task Repetir_reclamo_vigente_con_pedido_cancelado_da_409()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));
        var primero = await ReclamarAsync(trabajo.Id);
        Assert.NotEmpty(primero.Ticket);
        CancelarPedido(trabajo);
        var consultas = _pedidos.ConsultasDatosTicket;

        await Assert.ThrowsAsync<PedidoCanceladoException>(() => ReclamarAsync(trabajo.Id));

        Assert.Equal(EstadoTrabajoImpresion.Enviado, trabajo.Estado);
        Assert.Equal(1, trabajo.Intentos);
        Assert.Equal(consultas, _pedidos.ConsultasDatosTicket);
    }

    [Fact(DisplayName = "022/RF-13: si el trabajo es Enviado vigente de otro dispositivo y el pedido se canceló, responde 409 de cancelación sin cambiar el trabajo")]
    public async Task Enviado_vigente_de_otro_con_pedido_cancelado()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));
        var otro = Guid.NewGuid();
        trabajo.Reclamar(otro, Ahora.AddSeconds(-30));
        CancelarPedido(trabajo);

        await Assert.ThrowsAsync<PedidoCanceladoException>(() => ReclamarAsync(trabajo.Id));

        Assert.Equal(EstadoTrabajoImpresion.Enviado, trabajo.Estado);
        Assert.Equal(otro, trabajo.DispositivoId);
        Assert.Equal(1, trabajo.Intentos);
    }

    [Fact(DisplayName = "022/RF-12: si al descartar hay conflicto de concurrencia, la respuesta sigue siendo la de cancelación")]
    public async Task Conflicto_al_descartar_sigue_siendo_cancelacion()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));
        CancelarPedido(trabajo);

        await Assert.ThrowsAsync<PedidoCanceladoException>(() =>
            ReclamarAsync(trabajo.Id, new TrabajosQueChocan(_trabajos)));
    }

    [Fact(DisplayName = "022/RF-01: si armar el ticket falla, el trabajo no queda Enviado")]
    public async Task Si_armar_falla_no_queda_enviado()
    {
        var trabajo = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));
        _pedidos.ZonaHoraria = "Zona/Inexistente";

        await Assert.ThrowsAnyAsync<Exception>(() => ReclamarAsync(trabajo.Id));

        Assert.Equal(EstadoTrabajoImpresion.Pendiente, trabajo.Estado);
        Assert.Equal(0, trabajo.Intentos);
        Assert.Null(trabajo.DispositivoId);
    }

    /// <summary>El ticket va en CP858: «Ó» es un byte no ASCII, así que se busca sólo «REIMPRESI».</summary>
    private static bool TieneLeyendaDeReimpresion(TrabajoReclamadoDto dto) =>
        Bytes(dto).AsSpan().IndexOf("REIMPRESI"u8) >= 0;

    [Fact(DisplayName = "030/RF-18: reclamar un trabajo de reimpresión devuelve un ticket que contiene REIMPRESI")]
    public async Task Reclamar_reimpresion_lleva_la_leyenda()
    {
        var original = Trabajo(EstacionImpresion.Cocina, Ahora.AddHours(-1));
        var pedido = _almacen.Pedidos.Single(p => p.Id == original.PedidoId);
        var reimpresion = TrabajoImpresion.CrearReimpresion(
            pedido, EstacionImpresion.Cocina, Guid.NewGuid(), Ahora.AddMinutes(-1));
        _trabajos.Agregar(reimpresion);

        var dto = await ReclamarAsync(reimpresion.Id);

        Assert.True(TieneLeyendaDeReimpresion(dto));
        // Hora de la reimpresión (12:59 UTC = 06:59 en la sucursal), no la del pedido ni la del reclamo.
        Assert.True(Bytes(dto).AsSpan().IndexOf("10/12/2026 06:59"u8) >= 0);
    }

    [Fact(DisplayName = "030/RF-19: reclamar el original no la contiene")]
    public async Task Reclamar_original_sin_leyenda()
    {
        var original = Trabajo(EstacionImpresion.Cocina, Ahora.AddMinutes(-1));

        var dto = await ReclamarAsync(original.Id);

        Assert.False(TieneLeyendaDeReimpresion(dto));
    }

    private sealed class DispositivoFalso(Guid id, EstacionImpresion estaciones) : IDispositivoActual
    {
        public Guid Id { get; } = id;

        public EstacionImpresion Estaciones { get; } = estaciones;

        public AnchoPapel Ancho { get; set; } = AnchoPapel.Mm58;
    }

    /// <summary>Repositorio cuyo guardado simula que otro reclamo ganó (xmin cambiado).</summary>
    private sealed class TrabajosQueChocan(ITrabajoImpresionRepository interno) : ITrabajoImpresionRepository
    {
        public Task<IReadOnlyList<TrabajoImpresion>> ListarPorEstacionesAsync(EstacionImpresion estaciones, CancellationToken ct) =>
            interno.ListarPorEstacionesAsync(estaciones, ct);

        public Task<TrabajoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) => interno.ObtenerPorIdAsync(id, ct);

        public Task<IReadOnlyList<TrabajoImpresion>> ListarPorPedidoAsync(
            Guid pedidoId, EstacionImpresion estacion, CancellationToken ct) =>
            interno.ListarPorPedidoAsync(pedidoId, estacion, ct);

        public void Agregar(TrabajoImpresion trabajo) => interno.Agregar(trabajo);

        public Task GuardarCambiosAsync(CancellationToken ct) =>
            throw new ConflictoConcurrenciaException(new InvalidOperationException("xmin"));
    }
}
