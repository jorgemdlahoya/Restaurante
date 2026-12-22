using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Impresion;
using Restaurante.Domain.Impresion;
using Restaurante.Infrastructure.Persistencia;
using Restaurante.Infrastructure.Tests.Persistencia;

namespace Restaurante.Infrastructure.Tests.Impresion;

/// <summary>Persistencia de la cola de impresión y del registro de impresoras (021).</summary>
[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class ColaImpresionPersistenciaTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = SemillaVerificacion.Ahora;
    private static int _huella;

    private static string NuevaHuella() => Interlocked.Increment(ref _huella).ToString("D64");

    private static async Task<DispositivoImpresion> SembrarImpresoraAsync(
        string cadena, Guid r, Guid s, string nombre = "Barra", EstacionImpresion estaciones = EstacionImpresion.Mostrador,
        bool baja = false, string? huella = null)
    {
        var d = DispositivoImpresion.Crear(r, s, nombre, AnchoPapel.Mm58, estaciones, huella ?? NuevaHuella(), Ahora);
        if (baja)
        {
            d.DarDeBaja(Ahora.AddMinutes(1));
        }

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new DispositivoImpresionRepository(ctx);
        repo.Agregar(d);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return d;
    }

    private static async Task<TrabajoImpresion> SembrarTrabajoAsync(
        string cadena, Guid r, Guid s, EstacionImpresion estacion = EstacionImpresion.Mostrador, Guid? pedidoId = null)
    {
        pedidoId ??= await SemillaVerificacion.SembrarPedidoAsync(cadena, r, s, Ahora);
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var pedido = (await new PedidoRepository(ctx).ObtenerPorIdAsync(pedidoId.Value, CancellationToken.None))!;
        var trabajo = TrabajoImpresion.Crear(pedido, estacion, Ahora);
        var repo = new TrabajoImpresionRepository(ctx);
        repo.Agregar(trabajo);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return trabajo;
    }

    [Fact(DisplayName = "021/RF-07: la tabla dispositivos_impresion guarda la huella y no tiene columna para el código")]
    public async Task La_tabla_guarda_la_huella_y_no_tiene_columna_para_el_codigo()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-rf07");
        var huella = NuevaHuella();
        await SembrarImpresoraAsync(cadena, r, s, huella: huella);

        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync();
        await using var cmd = conexion.CreateCommand();
        cmd.CommandText =
            "SELECT column_name FROM information_schema.columns WHERE table_name = 'dispositivos_impresion'";
        var columnas = new List<string>();
        await using (var lector = await cmd.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                columnas.Add(lector.GetString(0));
            }
        }

        Assert.Contains("huella_codigo", columnas);
        Assert.DoesNotContain(columnas, c => c is "codigo" or "codigo_vinculacion");

        await using var consulta = conexion.CreateCommand();
        consulta.CommandText = "SELECT huella_codigo FROM dispositivos_impresion";
        Assert.Equal(huella, (string?)await consulta.ExecuteScalarAsync());
    }

    [Fact(DisplayName = "021/RF-12: el índice único impide dos trabajos del mismo pedido y estación")]
    public async Task El_indice_unico_impide_dos_trabajos_del_mismo_pedido_y_estacion()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-rf12");
        var primero = await SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Cocina);

        // Otra estación del mismo pedido sí se admite.
        await SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Mostrador, primero.PedidoId);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(
            () => SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Cocina, primero.PedidoId));
        var pg = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pg.SqlState);
        // Dos originales pendientes violan ambos índices: PostgreSQL debe informar el de los originales, que es el que
        // VerificacionPedidoRepository traduce.
        Assert.Equal(TrabajoImpresionConfiguration.IndicePedidoEstacion, pg.ConstraintName);
    }

    private static async Task<TrabajoImpresion> SembrarReimpresionAsync(
        string cadena, Guid r, Guid s, Guid pedidoId, EstacionImpresion estacion = EstacionImpresion.Mostrador,
        Guid? usuarioId = null)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var pedido = (await new PedidoRepository(ctx).ObtenerPorIdAsync(pedidoId, CancellationToken.None))!;
        var trabajo = TrabajoImpresion.CrearReimpresion(pedido, estacion, usuarioId ?? Guid.NewGuid(), Ahora.AddMinutes(5));
        var repo = new TrabajoImpresionRepository(ctx);
        repo.Agregar(trabajo);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return trabajo;
    }

    private static async Task ImprimirAsync(string cadena, Guid r, Guid s, Guid trabajoId, bool impreso = true)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new TrabajoImpresionRepository(ctx);
        var t = (await repo.ObtenerPorIdAsync(trabajoId, CancellationToken.None))!;
        var dispositivo = Guid.NewGuid();
        t.Reclamar(dispositivo, Ahora);
        t.InformarResultado(dispositivo, impreso, Ahora);
        await repo.GuardarCambiosAsync(CancellationToken.None);
    }

    [Fact(DisplayName = "030/RF-10: con el original Impreso, una reimpresión del mismo pedido y estación se guarda")]
    public async Task Con_el_original_impreso_la_reimpresion_se_guarda()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-030-rf10a");
        var original = await SembrarTrabajoAsync(cadena, r, s);
        await ImprimirAsync(cadena, r, s, original.Id);

        var primera = await SembrarReimpresionAsync(cadena, r, s, original.PedidoId);
        await ImprimirAsync(cadena, r, s, primera.Id);
        // Una tercera copia: los trabajos Impreso no bloquean.
        await SembrarReimpresionAsync(cadena, r, s, original.PedidoId);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var lista = await new TrabajoImpresionRepository(ctx)
            .ListarPorPedidoAsync(original.PedidoId, EstacionImpresion.Mostrador, CancellationToken.None);
        Assert.Equal(3, lista.Count);
    }

    [Fact(DisplayName = "030/RF-10: dos originales del mismo pedido y estación violan ix_trabajos_impresion_pedido_estacion aunque el primero esté Impreso")]
    public async Task Dos_originales_violan_el_indice_aunque_el_primero_este_impreso()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-030-rf10b");
        var primero = await SembrarTrabajoAsync(cadena, r, s);
        await ImprimirAsync(cadena, r, s, primero.Id);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(
            () => SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Mostrador, primero.PedidoId));

        var pg = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pg.SqlState);
        Assert.Equal(TrabajoImpresionConfiguration.IndicePedidoEstacion, pg.ConstraintName);
    }

    [Fact(DisplayName = "030/RF-09: con el original Pendiente, una reimpresión del mismo pedido y estación lanza TrabajoEsperandoException")]
    public async Task Con_el_original_pendiente_la_reimpresion_lanza_trabajo_esperando()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-030-rf09a");
        var original = await SembrarTrabajoAsync(cadena, r, s);

        await Assert.ThrowsAsync<TrabajoEsperandoException>(
            () => SembrarReimpresionAsync(cadena, r, s, original.PedidoId));

        // La otra estación del mismo pedido no está bloqueada.
        await SembrarReimpresionAsync(cadena, r, s, original.PedidoId, EstacionImpresion.Cocina);
    }

    [Fact(DisplayName = "030/RF-09: con el original Fallido, una reimpresión lanza TrabajoEsperandoException; con Descartado se guarda")]
    public async Task Un_original_fallido_bloquea_y_uno_descartado_no()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-030-rf09b");
        var fallido = await SembrarTrabajoAsync(cadena, r, s);
        await ImprimirAsync(cadena, r, s, fallido.Id, impreso: false);
        var descartado = await SembrarTrabajoAsync(cadena, r, s);
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new TrabajoImpresionRepository(ctx);
            var t = (await repo.ObtenerPorIdAsync(descartado.Id, CancellationToken.None))!;
            Assert.True(t.Descartar(Ahora));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await Assert.ThrowsAsync<TrabajoEsperandoException>(
            () => SembrarReimpresionAsync(cadena, r, s, fallido.PedidoId));
        await SembrarReimpresionAsync(cadena, r, s, descartado.PedidoId);
    }

    [Fact(DisplayName = "030/RF-10: es_reimpresion y solicitado_por_usuario_id se leen tal como se guardaron")]
    public async Task Las_columnas_de_reimpresion_se_leen_como_se_guardaron()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-030-rf10c");
        var original = await SembrarTrabajoAsync(cadena, r, s);
        await ImprimirAsync(cadena, r, s, original.Id);
        var usuario = Guid.NewGuid();
        var copia = await SembrarReimpresionAsync(cadena, r, s, original.PedidoId, usuarioId: usuario);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new TrabajoImpresionRepository(ctx);
        var leidoOriginal = (await repo.ObtenerPorIdAsync(original.Id, CancellationToken.None))!;
        var leidaCopia = (await repo.ObtenerPorIdAsync(copia.Id, CancellationToken.None))!;

        Assert.False(leidoOriginal.EsReimpresion);
        Assert.Null(leidoOriginal.SolicitadoPorUsuarioId);
        Assert.True(leidaCopia.EsReimpresion);
        Assert.Equal(usuario, leidaCopia.SolicitadoPorUsuarioId);
    }

    [Fact(DisplayName = "030/RF-10: ListarPorPedidoAsync devuelve sólo los trabajos de ese pedido y estación de la sucursal del contexto")]
    public async Task ListarPorPedido_acota_pedido_estacion_y_ambito()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-030-rf10d");
        var s2 = await SemillaVerificacion.SembrarSucursalAsync(cadena, r, "otra");
        var (r2, sr2) = await SemillaVerificacion.SembrarAsync(cadena, "imp-030-rf10e");
        var propio = await SembrarTrabajoAsync(cadena, r, s);
        await SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Cocina, propio.PedidoId);
        await SembrarTrabajoAsync(cadena, r, s);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var lista = await new TrabajoImpresionRepository(ctx)
                .ListarPorPedidoAsync(propio.PedidoId, EstacionImpresion.Mostrador, CancellationToken.None);
            var unico = Assert.Single(lista);
            Assert.Equal(propio.Id, unico.Id);
            Assert.Equal(EntityState.Unchanged, ctx.Entry(unico).State);
        }

        foreach (var (rx, sx) in new[] { (r, s2), (r2, sr2) })
        {
            await using var ajeno = PostgresFixture.CrearContexto(cadena, rx, sx);
            Assert.Empty(await new TrabajoImpresionRepository(ajeno)
                .ListarPorPedidoAsync(propio.PedidoId, EstacionImpresion.Mostrador, CancellationToken.None));
        }
    }

    [Fact(DisplayName = "021/RF-16: de dos reclamos concurrentes del mismo trabajo (dos contextos) sólo uno se guarda; el otro lanza ConflictoConcurrenciaException")]
    public async Task De_dos_reclamos_concurrentes_solo_uno_se_guarda()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-rf16");
        var trabajo = await SembrarTrabajoAsync(cadena, r, s);

        await using var ctxA = PostgresFixture.CrearContexto(cadena, r, s);
        await using var ctxB = PostgresFixture.CrearContexto(cadena, r, s);
        var repoA = new TrabajoImpresionRepository(ctxA);
        var repoB = new TrabajoImpresionRepository(ctxB);
        var a = (await repoA.ObtenerPorIdAsync(trabajo.Id, CancellationToken.None))!;
        var b = (await repoB.ObtenerPorIdAsync(trabajo.Id, CancellationToken.None))!;
        var dispositivoA = Guid.NewGuid();
        a.Reclamar(dispositivoA, Ahora);
        b.Reclamar(Guid.NewGuid(), Ahora);

        await repoA.GuardarCambiosAsync(CancellationToken.None);
        await Assert.ThrowsAsync<ConflictoConcurrenciaException>(() => repoB.GuardarCambiosAsync(CancellationToken.None));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var leido = (await new TrabajoImpresionRepository(ctx).ObtenerPorIdAsync(trabajo.Id, CancellationToken.None))!;
        Assert.Equal(EstadoTrabajoImpresion.Enviado, leido.Estado);
        Assert.Equal(dispositivoA, leido.DispositivoId);
        Assert.Equal(1, leido.Intentos);
    }

    [Fact(DisplayName = "021/RNF-01: el reclamo concurrente usa xmin como versión de fila en trabajos e impresoras")]
    public async Task Trabajos_e_impresoras_usan_xmin_como_version()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        foreach (var tipo in new[] { typeof(TrabajoImpresion), typeof(DispositivoImpresion) })
        {
            var xmin = ctx.Model.FindEntityType(tipo)!.FindProperty("xmin");
            Assert.NotNull(xmin);
            Assert.True(xmin.IsConcurrencyToken);
        }
    }

    [Fact(DisplayName = "021/RNF-03: los filtros ocultan impresoras y trabajos de otra sucursal y de otro restaurante")]
    public async Task Los_filtros_ocultan_impresoras_y_trabajos_de_otro_ambito()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-rnf03");
        var s2 = await SemillaVerificacion.SembrarSucursalAsync(cadena, r, "otra");
        var (r2, sr2) = await SemillaVerificacion.SembrarAsync(cadena, "imp-rnf03b");
        var huella = NuevaHuella();
        var impresora = await SembrarImpresoraAsync(cadena, r, s, "Barra", EstacionImpresion.Cocina, huella: huella);
        var trabajo = await SembrarTrabajoAsync(cadena, r, s);

        foreach (var (rx, sx) in new[] { (r, s2), (r2, sr2) })
        {
            await using var ctx = PostgresFixture.CrearContexto(cadena, rx, sx);
            var repoD = new DispositivoImpresionRepository(ctx);
            var repoT = new TrabajoImpresionRepository(ctx);
            Assert.Empty(await repoD.ListarAsync(CancellationToken.None));
            Assert.Null(await repoD.ObtenerPorIdAsync(impresora.Id, CancellationToken.None));
            Assert.Null(await repoD.ObtenerPorHuellaAsync(huella, CancellationToken.None));
            Assert.False(await repoD.ExisteNombreAsync("Barra", null, CancellationToken.None));
            Assert.Equal(EstacionImpresion.Ninguna, await repoD.EstacionesAtendidasAsync(s, CancellationToken.None));
            Assert.Empty(await repoT.ListarPorEstacionesAsync(
                EstacionImpresion.Mostrador | EstacionImpresion.Cocina, CancellationToken.None));
            Assert.Null(await repoT.ObtenerPorIdAsync(trabajo.Id, CancellationToken.None));
        }

        await using var propio = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new DispositivoImpresionRepository(propio);
        Assert.Single(await repo.ListarAsync(CancellationToken.None));
        Assert.Equal(EstacionImpresion.Cocina, await repo.EstacionesAtendidasAsync(s, CancellationToken.None));
        Assert.True(await repo.ExisteNombreAsync("BARRA", null, CancellationToken.None));
        Assert.False(await repo.ExisteNombreAsync("BARRA", impresora.Id, CancellationToken.None));
        Assert.Single(await new TrabajoImpresionRepository(propio).ListarPorEstacionesAsync(
            EstacionImpresion.Mostrador, CancellationToken.None));
    }

    [Fact(DisplayName = "021/RF-06: una impresora con EliminadaEn no aparece en ListarAsync ni en ObtenerPorHuellaAsync")]
    public async Task Una_impresora_dada_de_baja_no_aparece()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-rf06");
        var huellaBaja = NuevaHuella();
        var huellaActiva = NuevaHuella();
        await SembrarImpresoraAsync(cadena, r, s, "Vieja", EstacionImpresion.Cocina, baja: true, huella: huellaBaja);
        var activa = await SembrarImpresoraAsync(cadena, r, s, "Nueva", EstacionImpresion.Mostrador, huella: huellaActiva);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new DispositivoImpresionRepository(ctx);
        var lista = await repo.ListarAsync(CancellationToken.None);
        Assert.Equal(activa.Id, Assert.Single(lista).Id);
        Assert.Null(await repo.ObtenerPorHuellaAsync(huellaBaja, CancellationToken.None));
        Assert.Equal(activa.Id, (await repo.ObtenerPorHuellaAsync(huellaActiva, CancellationToken.None))!.Id);
        Assert.False(await repo.ExisteNombreAsync("Vieja", null, CancellationToken.None));
        Assert.Equal(EstacionImpresion.Mostrador, await repo.EstacionesAtendidasAsync(s, CancellationToken.None));
    }

    [Fact(DisplayName = "021/RF-14: ListarPorEstaciones excluye los impresos y de otras estaciones, ordenado por creación")]
    public async Task ListarPorEstaciones_excluye_impresos_y_ordena()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-rf14");
        var uno = await SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Mostrador);
        var dos = await SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Mostrador);
        var impreso = await SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Mostrador);
        await SembrarTrabajoAsync(cadena, r, s, EstacionImpresion.Cocina);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new TrabajoImpresionRepository(ctx);
            var t = (await repo.ObtenerPorIdAsync(impreso.Id, CancellationToken.None))!;
            var disp = Guid.NewGuid();
            t.Reclamar(disp, Ahora);
            t.InformarResultado(disp, true, Ahora);
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var lista = await new TrabajoImpresionRepository(lectura)
            .ListarPorEstacionesAsync(EstacionImpresion.Mostrador, CancellationToken.None);
        Assert.Equal(new[] { uno.Id, dos.Id }.Order().ToArray(), lista.Select(x => x.Id).Order().ToArray());
        Assert.All(lista, x => Assert.Equal(EstacionImpresion.Mostrador, x.Estacion));
    }

    private static async Task CancelarPedidoAsync(string cadena, Guid r, Guid s, Guid pedidoId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, r, s);
        var repo = new PedidoRepository(ctx);
        var pedido = (await repo.ObtenerPorIdAsync(pedidoId, CancellationToken.None))!;
        pedido.Confirmar();
        pedido.CancelarEnCaja("Duplicado", Guid.NewGuid(), Ahora);
        await repo.GuardarCambiosAsync(CancellationToken.None);
    }

    [Fact(DisplayName = "022/RF-11: la cola no lista los trabajos de un pedido cancelado en caja ni los Descartado")]
    public async Task La_cola_no_lista_cancelados_ni_descartados()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-022-rf11");
        var vigente = await SembrarTrabajoAsync(cadena, r, s);
        var deCancelado = await SembrarTrabajoAsync(cadena, r, s);
        var descartado = await SembrarTrabajoAsync(cadena, r, s);
        await CancelarPedidoAsync(cadena, r, s, deCancelado.PedidoId);
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var repo = new TrabajoImpresionRepository(ctx);
            var t = (await repo.ObtenerPorIdAsync(descartado.Id, CancellationToken.None))!;
            Assert.True(t.Descartar(Ahora));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var lista = await new TrabajoImpresionRepository(lectura)
            .ListarPorEstacionesAsync(EstacionImpresion.Mostrador, CancellationToken.None);

        Assert.Equal(vigente.Id, Assert.Single(lista).Id);
    }

    [Fact(DisplayName = "022/RF-12: reclamar un trabajo de pedido cancelado persiste Descartado")]
    public async Task Reclamar_un_trabajo_de_pedido_cancelado_persiste_descartado()
    {
        var cadena = await SemillaVerificacion.BaseMigradaAsync(postgres);
        var (r, s) = await SemillaVerificacion.SembrarAsync(cadena, "imp-022-rf12");
        var trabajo = await SembrarTrabajoAsync(cadena, r, s);
        await CancelarPedidoAsync(cadena, r, s, trabajo.PedidoId);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, s))
        {
            var handler = new ReclamarTrabajoHandler(
                new TrabajoImpresionRepository(ctx), new PedidoRepository(ctx),
                new DispositivoFijo(), new RelojFijo(Ahora));
            await Assert.ThrowsAsync<PedidoCanceladoException>(
                () => handler.Handle(new ReclamarTrabajoCommand(trabajo.Id), CancellationToken.None));
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r, s);
        var leido = (await new TrabajoImpresionRepository(lectura).ObtenerPorIdAsync(trabajo.Id, CancellationToken.None))!;
        Assert.Equal(EstadoTrabajoImpresion.Descartado, leido.Estado);
        Assert.Equal(0, leido.Intentos);
    }

    private sealed class DispositivoFijo : IDispositivoActual
    {
        public Guid Id { get; } = Guid.NewGuid();

        public EstacionImpresion Estaciones => EstacionImpresion.Mostrador | EstacionImpresion.Cocina;

        public AnchoPapel Ancho => AnchoPapel.Mm58;
    }

    private sealed class RelojFijo(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset Ahora => ahora;
    }
}
