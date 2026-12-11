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

    private TrabajoImpresion Trabajo(EstacionImpresion estacion, DateTimeOffset creadoEn, int numero = 1)
    {
        var variante = new VarianteOfrecida(Guid.NewGuid(), Guid.NewGuid(), "Agua", "Regular", true, 30m, Array.Empty<GrupoOfrecido>());
        var pedido = Pedido.Crear(_restauranteId, _sucursalId, numero, DateOnly.FromDateTime(creadoEn.UtcDateTime),
            CanalPedido.Web, "José Ñúñez", "+525512345678",
            [new LineaValidada(variante, Array.Empty<OpcionOfrecida>(), 1, 30m)], Guid.NewGuid(), creadoEn);
        var trabajo = TrabajoImpresion.Crear(pedido, estacion, creadoEn);
        _trabajos.Agregar(trabajo);
        return trabajo;
    }

    private Task<IReadOnlyList<TrabajoImpresionDto>> ListarAsync() =>
        new ListarTrabajosDisponiblesHandler(_trabajos, _dispositivo, _reloj)
            .Handle(new ListarTrabajosDisponiblesQuery(), CancellationToken.None);

    private Task<TrabajoImpresionDto> ReclamarAsync(Guid id, ITrabajoImpresionRepository? repo = null) =>
        new ReclamarTrabajoHandler(repo ?? _trabajos, _dispositivo, _reloj)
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

    private sealed class DispositivoFalso(Guid id, EstacionImpresion estaciones) : IDispositivoActual
    {
        public Guid Id { get; } = id;

        public EstacionImpresion Estaciones { get; } = estaciones;
    }

    /// <summary>Repositorio cuyo guardado simula que otro reclamo ganó (xmin cambiado).</summary>
    private sealed class TrabajosQueChocan(ITrabajoImpresionRepository interno) : ITrabajoImpresionRepository
    {
        public Task<IReadOnlyList<TrabajoImpresion>> ListarPorEstacionesAsync(EstacionImpresion estaciones, CancellationToken ct) =>
            interno.ListarPorEstacionesAsync(estaciones, ct);

        public Task<TrabajoImpresion?> ObtenerPorIdAsync(Guid id, CancellationToken ct) => interno.ObtenerPorIdAsync(id, ct);

        public void Agregar(TrabajoImpresion trabajo) => interno.Agregar(trabajo);

        public Task GuardarCambiosAsync(CancellationToken ct) =>
            throw new ConflictoConcurrenciaException(new InvalidOperationException("xmin"));
    }
}
