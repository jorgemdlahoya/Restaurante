using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Restaurante.Application.Abstracciones;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.Platillos;
using Restaurante.Application.Features.Platillos.CrearPlatillo;
using Restaurante.Application.Features.Platillos.EliminarPlatillo;
using Restaurante.Application.Features.Variantes;
using Restaurante.Application.Features.Variantes.EditarVariante;
using Restaurante.Application.Features.Variantes.EliminarVariante;
using Restaurante.Domain.Menu;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class VariantesIntegracionTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await postgres.CrearBaseAsync();
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        await new AplicadorMigraciones(ctx).AplicarAsync(true, CancellationToken.None);
        return cadena;
    }

    private static async Task<Guid> SembrarCategoriaAsync(string cadena, Guid restauranteId, string nombre)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var repo = new CategoriaRepository(ctx);
        var categoria = Categoria.Crear(restauranteId, new DatosCategoria(nombre, null, 1), Ahora);
        repo.Agregar(categoria);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return categoria.Id;
    }

    private static async Task<Guid> SembrarPlatilloAsync(string cadena, Guid restauranteId, Guid categoriaId, string nombre)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var repo = new PlatilloRepository(ctx);
        var platillo = Platillo.Crear(restauranteId, categoriaId, new DatosPlatillo(nombre, null, null, 1, []), Ahora);
        repo.Agregar(platillo);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return platillo.Id;
    }

    private static async Task GuardarAsync(string cadena, Guid restauranteId, Variante variante)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var repo = new VarianteRepository(ctx);
        repo.Agregar(variante);
        await repo.GuardarCambiosAsync(CancellationToken.None);
    }

    private static Variante Nueva(Guid restauranteId, Guid platilloId, string nombre, decimal precio, string? sku = null) =>
        Variante.Crear(restauranteId, platilloId, new DatosVariante(nombre, precio, sku), Ahora);

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync();
        await using var cmd = conexion.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact(DisplayName = "007/RF-05: el precio se guarda exacto y la lista ordena por precio y nombre")]
    public async Task Precio_exacto_y_lista_ordena_por_precio_y_nombre()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var c = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var p = await SembrarPlatilloAsync(cadena, r, c, "Pozole");
        var exacta = Nueva(r, p, "Exacta", 45.5m);
        await GuardarAsync(cadena, r, Nueva(r, p, "B", 20m));
        await GuardarAsync(cadena, r, Nueva(r, p, "Z", 10m));
        await GuardarAsync(cadena, r, Nueva(r, p, "A", 10m));
        await GuardarAsync(cadena, r, exacta);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var repo = new VarianteRepository(ctx);
        var lista = await repo.ListarPorPlatilloAsync(p, CancellationToken.None);
        Assert.Equal(["A", "Z", "B", "Exacta"], lista.Select(v => v.Nombre));
        Assert.Equal(45.50m, lista[3].Precio);
        Assert.Equal(4, await repo.ContarPorPlatilloAsync(p, CancellationToken.None));
        var cargada = await repo.ObtenerPorIdAsync(exacta.Id, CancellationToken.None);
        Assert.Equal(45.50m, cargada!.Precio);
    }

    [Fact(DisplayName = "007/RF-04: los índices únicos traducen a ConflictoCamposException por campo")]
    public async Task Indices_unicos_traducen_a_conflicto_por_campo()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var c = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var p1 = await SembrarPlatilloAsync(cadena, r, c, "Pozole");
        var p2 = await SembrarPlatilloAsync(cadena, r, c, "Menudo");
        await GuardarAsync(cadena, r, Nueva(r, p1, "Grande", 10m, "abc-1"));

        var porNombre = await Assert.ThrowsAsync<ConflictoCamposException>(
            () => GuardarAsync(cadena, r, Nueva(r, p1, "GRANDE", 12m)));
        Assert.Equal(["Ya existe una variante con ese nombre en este platillo"], porNombre.Errores["nombre"]);
        Assert.False(porNombre.Errores.ContainsKey("sku"));

        await GuardarAsync(cadena, r, Nueva(r, p2, "Grande", 10m));

        var porSku = await Assert.ThrowsAsync<ConflictoCamposException>(
            () => GuardarAsync(cadena, r, Nueva(r, p2, "Chica", 8m, "ABC-1")));
        Assert.Equal(["Ya existe una variante con ese SKU"], porSku.Errores["sku"]);
        Assert.False(porSku.Errores.ContainsKey("nombre"));

        await GuardarAsync(cadena, r, Nueva(r, p2, "Mediana", 9m));
        await GuardarAsync(cadena, r, Nueva(r, p2, "Mini", 5m));
    }

    [Fact(DisplayName = "007/RF-09: una variante eliminada no se ve, no cuenta y libera nombre y SKU")]
    public async Task Eliminada_no_se_ve_no_cuenta_y_libera_nombre_y_sku()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var c = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var p = await SembrarPlatilloAsync(cadena, r, c, "Pozole");
        var otra = await SembrarPlatilloAsync(cadena, r, c, "Menudo");
        var variante = Nueva(r, p, "Grande", 10m, "sku-1");
        await GuardarAsync(cadena, r, variante);
        await GuardarAsync(cadena, r, Nueva(r, p, "Chica", 5m));

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new VarianteRepository(ctx);
            var cargada = await repo.ObtenerPorIdAsync(variante.Id, CancellationToken.None);
            cargada!.Eliminar(Ahora.AddDays(1));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new VarianteRepository(ctx);
            Assert.Null(await repo.ObtenerPorIdAsync(variante.Id, CancellationToken.None));
            Assert.Equal(["Chica"], (await repo.ListarPorPlatilloAsync(p, CancellationToken.None)).Select(v => v.Nombre));
            Assert.Equal(1, await repo.ContarPorPlatilloAsync(p, CancellationToken.None));
            Assert.False(await repo.ExisteNombreAsync(p, "grande", null, CancellationToken.None));
            Assert.False(await repo.ExisteSkuAsync("SKU-1", null, CancellationToken.None));
            Assert.True(await repo.ExisteNombreAsync(p, "chica", null, CancellationToken.None));
            Assert.False(await repo.ExisteNombreAsync(p, "chica", (await repo.ListarPorPlatilloAsync(p, CancellationToken.None))[0].Id, CancellationToken.None));
        }

        await GuardarAsync(cadena, r, Nueva(r, p, "Grande", 11m, "SKU-1"));
        await GuardarAsync(cadena, r, Nueva(r, otra, "Otra", 11m));
    }

    [Fact(DisplayName = "007/RF-11: las variantes de otro restaurante no se ven")]
    public async Task Variantes_de_otro_restaurante_no_se_ven()
    {
        var cadena = await BaseMigradaAsync();
        var a = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var b = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var ca = await SembrarCategoriaAsync(cadena, a, "Sopas");
        var pa = await SembrarPlatilloAsync(cadena, a, ca, "Pozole");
        var variante = Nueva(a, pa, "Grande", 10m, "SKU-1");
        await GuardarAsync(cadena, a, variante);

        await using var ctx = PostgresFixture.CrearContexto(cadena, b);
        var repo = new VarianteRepository(ctx);
        Assert.Null(await repo.ObtenerPorIdAsync(variante.Id, CancellationToken.None));
        Assert.Empty(await repo.ListarPorPlatilloAsync(pa, CancellationToken.None));
        Assert.Equal(0, await repo.ContarPorPlatilloAsync(pa, CancellationToken.None));
        Assert.False(await repo.ExisteNombreAsync(pa, "grande", null, CancellationToken.None));
        Assert.False(await repo.ExisteSkuAsync("SKU-1", null, CancellationToken.None));
    }

    [Theory(DisplayName = "007/RF-05: la base rechaza precios fuera de rango")]
    [InlineData("-1")]
    [InlineData("100000")]
    public async Task Base_rechaza_precios_fuera_de_rango(string precio)
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var c = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var p = await SembrarPlatilloAsync(cadena, r, c, "Pozole");

        var ex = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(cadena,
            "insert into variantes (id, restaurante_id, platillo_id, nombre, nombre_normalizado, precio, activa, creada_en) " +
            $"values (gen_random_uuid(), '{r}', '{p}', 'X', 'x', {precio}, true, now())"));
        Assert.Equal("ck_variantes_precio", ex.ConstraintName);
    }

    [Fact(DisplayName = "007/RF-01: la migración crea una Regular inactiva por platillo existente")]
    public async Task Migracion_crea_regular_inactiva_por_platillo_existente()
    {
        var cadena = await postgres.CrearBaseAsync();
        await using (var ctx = PostgresFixture.CrearContexto(cadena))
        {
            await ctx.GetService<IMigrator>().MigrateAsync("Platillos");
        }

        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        Guid c;
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var categoria = Categoria.Crear(r, new DatosCategoria("Sopas", null, 1), Ahora);
            ctx.Categorias.Add(categoria);
            await ctx.SaveChangesAsync();
            c = categoria.Id;
        }

        var vivo = Guid.NewGuid();
        var eliminado = Guid.NewGuid();
        await EjecutarAsync(cadena,
            "insert into platillos (id, restaurante_id, categoria_id, nombre, nombre_normalizado, orden, activo, creado_en, eliminada_en) values " +
            $"('{vivo}', '{r}', '{c}', 'Pozole', 'pozole', 1, true, now(), null), " +
            $"('{eliminado}', '{r}', '{c}', 'Menudo', 'menudo', 2, true, now(), now())");

        await using (var ctx = PostgresFixture.CrearContexto(cadena))
        {
            await ctx.GetService<IMigrator>().MigrateAsync();
        }

        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync();
        await using var cmd = conexion.CreateCommand();
        cmd.CommandText =
            "select platillo_id, restaurante_id, nombre, nombre_normalizado, precio, sku, activa, eliminada_en from variantes";
        await using var lector = await cmd.ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync());
        Assert.Equal(vivo, lector.GetGuid(0));
        Assert.Equal(r, lector.GetGuid(1));
        Assert.Equal("Regular", lector.GetString(2));
        Assert.Equal("regular", lector.GetString(3));
        Assert.Equal(0.00m, lector.GetDecimal(4));
        Assert.True(lector.IsDBNull(5));
        Assert.False(lector.GetBoolean(6));
        Assert.True(lector.IsDBNull(7));
        Assert.False(await lector.ReadAsync());
    }

    private sealed class RelojDePrueba(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset Ahora { get; } = ahora;
    }

    private static async Task EliminarPlatilloRealAsync(string cadena, Guid restauranteId, Guid platilloId, DateTimeOffset hora)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var handler = new EliminarPlatilloHandler(
            new PlatilloRepository(ctx), new VarianteRepository(ctx), new GrupoModificadoresRepository(ctx),
            new DisponibilidadRepository(ctx, new ContextoRestauranteFijo(restauranteId)), new RelojDePrueba(hora));
        await handler.Handle(new EliminarPlatilloCommand(platilloId), CancellationToken.None);
    }

    [Fact(DisplayName = "007/RF-13: eliminar un platillo elimina sus variantes en la base")]
    public async Task Eliminar_platillo_elimina_sus_variantes_en_la_base()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var c = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var p = await SembrarPlatilloAsync(cadena, r, c, "Pozole");
        var otro = await SembrarPlatilloAsync(cadena, r, c, "Menudo");
        await GuardarAsync(cadena, r, Nueva(r, p, "Grande", 10m, "sku-1"));
        await GuardarAsync(cadena, r, Nueva(r, p, "Chica", 5m));
        await GuardarAsync(cadena, r, Nueva(r, otro, "Regular", 5m));
        var hora = Ahora.AddDays(3);

        await EliminarPlatilloRealAsync(cadena, r, p, hora);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var repo = new VarianteRepository(ctx);
        Assert.Empty(await repo.ListarPorPlatilloAsync(p, CancellationToken.None));
        Assert.Single(await repo.ListarPorPlatilloAsync(otro, CancellationToken.None));
        await using var sinFiltro = PostgresFixture.CrearContexto(cadena, r);
        var eliminadas = await sinFiltro.Variantes.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.PlatilloId == p).ToListAsync();
        Assert.Equal(2, eliminadas.Count);
        Assert.All(eliminadas, v => Assert.Equal(hora, v.EliminadaEn));
    }

    [Fact(DisplayName = "007/RF-13: tras eliminar el platillo su SKU se puede usar en otro")]
    public async Task Tras_eliminar_platillo_su_sku_se_puede_usar_en_otro()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var c = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var p = await SembrarPlatilloAsync(cadena, r, c, "Pozole");
        var otro = await SembrarPlatilloAsync(cadena, r, c, "Menudo");
        await GuardarAsync(cadena, r, Nueva(r, p, "Grande", 10m, "sku-1"));

        await EliminarPlatilloRealAsync(cadena, r, p, Ahora.AddDays(3));

        await GuardarAsync(cadena, r, Nueva(r, otro, "Grande", 10m, "SKU-1"));
    }

    [Fact(DisplayName = "007/RF-07: editar y eliminar una variante con los manejadores reales se persiste")]
    public async Task Editar_y_eliminar_variante_con_manejadores_reales_se_persiste()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var c = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var p = await SembrarPlatilloAsync(cadena, r, c, "Pozole");
        var grande = Nueva(r, p, "Grande", 10m);
        await GuardarAsync(cadena, r, grande);
        await GuardarAsync(cadena, r, Nueva(r, p, "Chica", 5m));

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var variantes = new VarianteRepository(ctx);
            var editar = new EditarVarianteHandler(new PlatilloRepository(ctx), variantes, new ComprobadorUnicidadVariante(variantes));
            await editar.Handle(
                new EditarVarianteCommand(grande.Id, new DatosVarianteDto("Gigante", 12.5m, null)), CancellationToken.None);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var recargada = await new VarianteRepository(ctx).ObtenerPorIdAsync(grande.Id, CancellationToken.None);
            Assert.Equal("Gigante", recargada!.Nombre);
            Assert.Equal(12.5m, recargada.Precio);
            var eliminar = new EliminarVarianteHandler(
                new PlatilloRepository(ctx), new VarianteRepository(ctx), new GrupoModificadoresRepository(ctx),
                new DisponibilidadRepository(ctx, new ContextoRestauranteFijo(r)), new RelojDePrueba(Ahora.AddDays(1)));
            await eliminar.Handle(new EliminarVarianteCommand(grande.Id), CancellationToken.None);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            Assert.Null(await new VarianteRepository(ctx).ObtenerPorIdAsync(grande.Id, CancellationToken.None));
        }
    }

    [Fact(DisplayName = "007/RF-01: platillo y Regular se guardan en el mismo guardado")]
    public async Task Platillo_y_Regular_se_guardan_en_el_mismo_guardado()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var c = await SembrarCategoriaAsync(cadena, r, "Sopas");

        Guid platilloId;
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var platillos = new PlatilloRepository(ctx);
            var handler = new CrearPlatilloHandler(
                new CategoriaRepository(ctx), platillos, new VarianteRepository(ctx),
                new ComprobadorUnicidadPlatillo(platillos), new RelojDePrueba(Ahora), new ContextoRestauranteFijo(r));
            var dto = await handler.Handle(
                new CrearPlatilloCommand(c, new DatosPlatilloDto("Pozole", null, null, 1, null), 45.5m),
                CancellationToken.None);
            platilloId = dto.Id;
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            Assert.NotNull(await new PlatilloRepository(ctx).ObtenerPorIdAsync(platilloId, CancellationToken.None));
            var lista = await new VarianteRepository(ctx).ListarPorPlatilloAsync(platilloId, CancellationToken.None);
            var regular = Assert.Single(lista);
            Assert.Equal("Regular", regular.Nombre);
            Assert.Equal(45.50m, regular.Precio);
            Assert.True(regular.Activa);
            Assert.Equal(Ahora, regular.CreadaEn);
        }
    }
}
