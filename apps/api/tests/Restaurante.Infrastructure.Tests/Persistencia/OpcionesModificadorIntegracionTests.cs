using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores.EliminarGrupo;
using Restaurante.Application.Features.OpcionesModificador;
using Restaurante.Domain.Menu;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class OpcionesModificadorIntegracionTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await postgres.CrearBaseAsync();
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        await new AplicadorMigraciones(ctx).AplicarAsync(true, CancellationToken.None);
        return cadena;
    }

    private static async Task<Guid> GuardarGrupoAsync(string cadena, Guid restauranteId, string nombre)
    {
        var grupo = GrupoModificadores.Crear(restauranteId, new DatosGrupoModificadores(nombre, 0, 3), Ahora);
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var repo = new GrupoModificadoresRepository(ctx);
        repo.Agregar(grupo);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return grupo.Id;
    }

    private static async Task<OpcionModificador> GuardarOpcionAsync(
        string cadena, Guid restauranteId, Guid grupoId, string nombre, decimal precio = 0m, int orden = 1)
    {
        var opcion = OpcionModificador.Crear(restauranteId, grupoId, new DatosOpcionModificador(nombre, precio, orden), Ahora);
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var repo = new OpcionModificadorRepository(ctx);
        repo.Agregar(opcion);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return opcion;
    }

    private sealed class RelojDePrueba(DateTimeOffset ahora) : Restaurante.Application.Abstracciones.IReloj
    {
        public DateTimeOffset Ahora { get; } = ahora;
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync();
        await using var cmd = conexion.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact(DisplayName = "011/RF-04: el costo extra se guarda exacto y la lista ordena por orden y nombre")]
    public async Task Costo_exacto_y_orden_de_la_lista()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var g = await GuardarGrupoAsync(cadena, r, "Extras");
        await GuardarOpcionAsync(cadena, r, g, "B", 10.5m, 2);
        await GuardarOpcionAsync(cadena, r, g, "Z", 0m, 1);
        await GuardarOpcionAsync(cadena, r, g, "A", 99999.99m, 1);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var lista = await new OpcionModificadorRepository(ctx).ListarPorGrupoAsync(g, CancellationToken.None);

        Assert.Equal(["A", "Z", "B"], lista.Select(o => o.Nombre));
        Assert.Equal(10.50m, lista[2].PrecioExtra);
        Assert.Equal("10.50", lista[2].PrecioExtra.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(99999.99m, lista[0].PrecioExtra);
    }

    [Fact(DisplayName = "011/RF-03: el índice único traduce a ConflictoCamposException en nombre")]
    public async Task Indice_unico_traduce_a_conflicto_en_nombre()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var g1 = await GuardarGrupoAsync(cadena, r, "Extras");
        var g2 = await GuardarGrupoAsync(cadena, r, "Salsas");
        await GuardarOpcionAsync(cadena, r, g1, "Queso");

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() => GuardarOpcionAsync(cadena, r, g1, "QUESO "));
        Assert.Equal([MensajesOpcion.NombreRepetido], ex.Errores["nombre"]);

        await GuardarOpcionAsync(cadena, r, g2, "Queso");

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var repo = new OpcionModificadorRepository(ctx);
        Assert.True(await repo.ExisteNombreAsync(g1, "queso", null, CancellationToken.None));
        Assert.False(await repo.ExisteNombreAsync(g1, "tocino", null, CancellationToken.None));
    }

    [Fact(DisplayName = "011/RF-08: una opción eliminada no se ve y libera su nombre")]
    public async Task Opcion_eliminada_no_se_ve_y_libera_su_nombre()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var g = await GuardarGrupoAsync(cadena, r, "Extras");
        var opcion = await GuardarOpcionAsync(cadena, r, g, "Queso");

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new OpcionModificadorRepository(ctx);
            (await repo.ObtenerPorIdAsync(opcion.Id, CancellationToken.None))!.Eliminar(Ahora.AddDays(1));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new OpcionModificadorRepository(ctx);
            Assert.Null(await repo.ObtenerPorIdAsync(opcion.Id, CancellationToken.None));
            Assert.Empty(await repo.ListarPorGrupoAsync(g, CancellationToken.None));
            Assert.Empty(await repo.ListarParaModificarAsync(g, CancellationToken.None));
            Assert.False(await repo.ExisteNombreAsync(g, "queso", null, CancellationToken.None));
        }

        await GuardarOpcionAsync(cadena, r, g, "queso");
    }

    [Fact(DisplayName = "011/RF-02: la base rechaza costos o órdenes fuera de rango")]
    public async Task Base_rechaza_costos_u_ordenes_fuera_de_rango()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var g = await GuardarGrupoAsync(cadena, r, "Extras");

        string Insertar(string nombre, string precio, int orden) =>
            "INSERT INTO opciones_modificador (id, restaurante_id, grupo_id, nombre, nombre_normalizado, precio_extra, orden, activa, creada_en) " +
            $"VALUES (gen_random_uuid(), '{r}', '{g}', '{nombre}', '{nombre}', {precio}, {orden}, true, now())";

        var costoNegativo = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(cadena, Insertar("a", "-1", 1)));
        Assert.Equal("ck_opciones_modificador_precio_extra", costoNegativo.ConstraintName);
        var costoAlto = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(cadena, Insertar("b", "100000", 1)));
        Assert.Equal("ck_opciones_modificador_precio_extra", costoAlto.ConstraintName);
        var ordenCero = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(cadena, Insertar("c", "0", 0)));
        Assert.Equal("ck_opciones_modificador_orden", ordenCero.ConstraintName);
        await EjecutarAsync(cadena, Insertar("d", "0", 1));
    }

    [Fact(DisplayName = "011/RNF-01: las opciones de otro restaurante no se ven")]
    public async Task Opciones_de_otro_restaurante_no_se_ven()
    {
        var cadena = await BaseMigradaAsync();
        var a = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var b = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var g = await GuardarGrupoAsync(cadena, a, "Extras");
        var opcion = await GuardarOpcionAsync(cadena, a, g, "Queso");

        await using var ctx = PostgresFixture.CrearContexto(cadena, b);
        var repo = new OpcionModificadorRepository(ctx);
        Assert.Null(await repo.ObtenerPorIdAsync(opcion.Id, CancellationToken.None));
        Assert.Empty(await repo.ListarPorGrupoAsync(g, CancellationToken.None));
        Assert.Empty(await repo.ListarParaModificarAsync(g, CancellationToken.None));
        Assert.False(await repo.ExisteNombreAsync(g, "queso", null, CancellationToken.None));
    }

    [Fact(DisplayName = "013/RF-02: lista las opciones activas de varios grupos en orden")]
    public async Task Lista_las_opciones_activas_de_varios_grupos_en_orden()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var otro = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var g1 = await GuardarGrupoAsync(cadena, r, "Extras");
        var g2 = await GuardarGrupoAsync(cadena, r, "Salsas");
        var g3 = await GuardarGrupoAsync(cadena, r, "Bebidas");
        var gOtro = await GuardarGrupoAsync(cadena, otro, "Extras");

        var queso = await GuardarOpcionAsync(cadena, r, g1, "Queso", 10m, 2);
        var huevo = await GuardarOpcionAsync(cadena, r, g1, "Huevo", 5m, 1);
        var tocino = await GuardarOpcionAsync(cadena, r, g1, "Tocino", 0m, 1);
        var picante = await GuardarOpcionAsync(cadena, r, g2, "Picante");
        var inactiva = await GuardarOpcionAsync(cadena, r, g2, "Inactiva", 0m, 2);
        var eliminada = await GuardarOpcionAsync(cadena, r, g2, "Eliminada", 0m, 3);
        await GuardarOpcionAsync(cadena, r, g3, "Fuera de la consulta");
        await GuardarOpcionAsync(cadena, otro, gOtro, "Ajena");

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new OpcionModificadorRepository(ctx);
            (await repo.ObtenerPorIdAsync(inactiva.Id, CancellationToken.None))!.Desactivar();
            (await repo.ObtenerPorIdAsync(eliminada.Id, CancellationToken.None))!.Eliminar(Ahora.AddDays(1));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r);
        var lector = new OpcionModificadorRepository(lectura);

        var lista = await lector.ListarActivasDeGruposAsync([g1, g2, gOtro], CancellationToken.None);

        Assert.Equal(4, lista.Count);
        Assert.Equal(["Huevo", "Tocino", "Queso"], lista.Where(o => o.GrupoId == g1).Select(o => o.Nombre));
        Assert.Equal(["Picante"], lista.Where(o => o.GrupoId == g2).Select(o => o.Nombre));
        // Agrupadas: los grupos no se intercalan.
        Assert.Equal(2, lista.Select(o => o.GrupoId).Aggregate(new List<Guid>(), (l, g) =>
        {
            if (l.Count == 0 || l[^1] != g) l.Add(g);
            return l;
        }).Count);
        Assert.DoesNotContain(lista, o => o.Id == inactiva.Id || o.Id == eliminada.Id);
        Assert.Equal(5m, lista.First(o => o.Id == huevo.Id).PrecioExtra);
        Assert.Equal(3, lista.Count(o => o.GrupoId == g1));
        Assert.All(lista, o => Assert.Equal(r, o.RestauranteId));
        Assert.Empty(lectura.ChangeTracker.Entries<OpcionModificador>());

        Assert.Empty(await lector.ListarActivasDeGruposAsync([], CancellationToken.None));
    }

    [Fact(DisplayName = "013/RF-03: las opciones activas de grupos de otro restaurante no se ven")]
    public async Task Opciones_activas_de_grupos_de_otro_restaurante_no_se_ven()
    {
        var cadena = await BaseMigradaAsync();
        var a = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var b = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var g = await GuardarGrupoAsync(cadena, a, "Extras");
        await GuardarOpcionAsync(cadena, a, g, "Queso");

        await using var ctx = PostgresFixture.CrearContexto(cadena, b);
        Assert.Empty(await new OpcionModificadorRepository(ctx).ListarActivasDeGruposAsync([g], CancellationToken.None));
    }

    [Fact(DisplayName = "011/RF-10: eliminar un grupo marca sus opciones en la base")]
    public async Task Eliminar_un_grupo_marca_sus_opciones_en_la_base()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var g1 = await GuardarGrupoAsync(cadena, r, "Extras");
        var g2 = await GuardarGrupoAsync(cadena, r, "Salsas");
        var huevo = await GuardarOpcionAsync(cadena, r, g1, "Huevo");
        var queso = await GuardarOpcionAsync(cadena, r, g1, "Queso", 0m, 2);
        var picante = await GuardarOpcionAsync(cadena, r, g2, "Picante");
        var reloj = new RelojDePrueba(Ahora.AddDays(1));

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var handler = new EliminarGrupoHandler(
                new GrupoModificadoresRepository(ctx), new OpcionModificadorRepository(ctx), reloj);
            await handler.Handle(new EliminarGrupoCommand(g1), CancellationToken.None);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new OpcionModificadorRepository(ctx);
            Assert.Null(await repo.ObtenerPorIdAsync(huevo.Id, CancellationToken.None));
            Assert.Null(await repo.ObtenerPorIdAsync(queso.Id, CancellationToken.None));
            Assert.NotNull(await repo.ObtenerPorIdAsync(picante.Id, CancellationToken.None));
            Assert.Empty(await repo.ListarPorGrupoAsync(g1, CancellationToken.None));
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var eliminadas = await ctx.Set<OpcionModificador>().IgnoreQueryFilters().AsNoTracking()
                .Where(o => o.GrupoId == g1).Select(o => o.EliminadaEn).ToListAsync();
            Assert.Equal(2, eliminadas.Count);
            Assert.All(eliminadas, e => Assert.Equal(reloj.Ahora, e));
        }

        await GuardarOpcionAsync(cadena, r, g2, "Huevo");
    }
}
