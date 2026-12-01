using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Application.Comun.Excepciones;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Domain.Menu;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class GruposModificadoresIntegracionTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await postgres.CrearBaseAsync();
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        await new AplicadorMigraciones(ctx).AplicarAsync(true, CancellationToken.None);
        return cadena;
    }

    private static async Task<Guid> SembrarPlatilloAsync(string cadena, Guid restauranteId, string nombre)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var categoria = Categoria.Crear(restauranteId, new DatosCategoria("Cat " + nombre, null, 1), Ahora);
        ctx.Categorias.Add(categoria);
        var platillo = Platillo.Crear(restauranteId, categoria.Id, new DatosPlatillo(nombre, null, null, 1, []), Ahora);
        ctx.Platillos.Add(platillo);
        await ctx.SaveChangesAsync();
        return platillo.Id;
    }

    private static async Task<Guid> SembrarVarianteAsync(string cadena, Guid restauranteId, Guid platilloId, string nombre)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var variante = Variante.Crear(restauranteId, platilloId, new DatosVariante(nombre, 10m, null), Ahora);
        ctx.Variantes.Add(variante);
        await ctx.SaveChangesAsync();
        return variante.Id;
    }

    private static GrupoModificadores NuevoGrupo(Guid restauranteId, string nombre, int minimo = 0, int maximo = 1) =>
        GrupoModificadores.Crear(restauranteId, new DatosGrupoModificadores(nombre, minimo, maximo), Ahora);

    private static async Task<GrupoModificadores> GuardarGrupoAsync(string cadena, Guid restauranteId, string nombre)
    {
        var grupo = NuevoGrupo(restauranteId, nombre);
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var repo = new GrupoModificadoresRepository(ctx);
        repo.Agregar(grupo);
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return grupo;
    }

    private static async Task VincularPlatilloAsync(
        string cadena, Guid restauranteId, Guid grupoId, Guid platilloId, DateTimeOffset cuando)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var repo = new GrupoModificadoresRepository(ctx);
        repo.AgregarVinculo(GrupoPlatillo.Crear(restauranteId, grupoId, platilloId, cuando));
        await repo.GuardarCambiosAsync(CancellationToken.None);
    }

    private static async Task VincularVarianteAsync(
        string cadena, Guid restauranteId, Guid grupoId, Guid varianteId, DateTimeOffset cuando)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var repo = new GrupoModificadoresRepository(ctx);
        repo.AgregarVinculo(GrupoVariante.Crear(restauranteId, grupoId, varianteId, cuando));
        await repo.GuardarCambiosAsync(CancellationToken.None);
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new NpgsqlConnection(cadena);
        await conexion.OpenAsync();
        await using var cmd = conexion.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact(DisplayName = "009/RF-03: el índice único traduce a ConflictoCamposException en nombre")]
    public async Task Indice_unico_traduce_a_conflicto_en_nombre()
    {
        var cadena = await BaseMigradaAsync();
        var a = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var b = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var primero = await GuardarGrupoAsync(cadena, a, "Picoso");

        var ex = await Assert.ThrowsAsync<ConflictoCamposException>(() => GuardarGrupoAsync(cadena, a, "PICOSO "));
        Assert.Equal([MensajesGrupo.NombreRepetido], ex.Errores["nombre"]);

        await GuardarGrupoAsync(cadena, b, "Picoso");

        await using (var ctx = PostgresFixture.CrearContexto(cadena, a))
        {
            var repo = new GrupoModificadoresRepository(ctx);
            var cargado = await repo.ObtenerPorIdAsync(primero.Id, CancellationToken.None);
            cargado!.Eliminar(Ahora.AddDays(1));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await GuardarGrupoAsync(cadena, a, "picoso");
    }

    [Fact(DisplayName = "009/RF-03: ExisteNombre ignora eliminados y excluye el propio grupo")]
    public async Task ExisteNombre_ignora_eliminados_y_excluye_propio()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var grupo = await GuardarGrupoAsync(cadena, r, "Picoso");
        var eliminado = await GuardarGrupoAsync(cadena, r, "Salsas");
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new GrupoModificadoresRepository(ctx);
            (await repo.ObtenerPorIdAsync(eliminado.Id, CancellationToken.None))!.Eliminar(Ahora.AddDays(1));
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r);
        var lector = new GrupoModificadoresRepository(lectura);
        Assert.True(await lector.ExisteNombreAsync("picoso", null, CancellationToken.None));
        Assert.False(await lector.ExisteNombreAsync("picoso", grupo.Id, CancellationToken.None));
        Assert.False(await lector.ExisteNombreAsync("salsas", null, CancellationToken.None));
    }

    [Fact(DisplayName = "009/RF-04: el conteo de uso no cuenta dos veces el mismo platillo")]
    public async Task Conteo_de_uso_no_cuenta_dos_veces_el_mismo_platillo()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p1 = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var p2 = await SembrarPlatilloAsync(cadena, r, "Menudo");
        var v1 = await SembrarVarianteAsync(cadena, r, p1, "Grande");
        var v2 = await SembrarVarianteAsync(cadena, r, p2, "Chica");
        var g = await GuardarGrupoAsync(cadena, r, "Picoso");
        var vacio = await GuardarGrupoAsync(cadena, r, "Sin uso");
        await VincularPlatilloAsync(cadena, r, g.Id, p1, Ahora);
        await VincularVarianteAsync(cadena, r, g.Id, v1, Ahora.AddMinutes(1));
        await VincularVarianteAsync(cadena, r, g.Id, v2, Ahora.AddMinutes(2));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var repo = new GrupoModificadoresRepository(ctx);
        var lista = await repo.ListarConUsoAsync(CancellationToken.None);
        Assert.Equal(["Picoso", "Sin uso"], lista.Select(x => x.Grupo.Nombre));
        Assert.Equal(2, lista.Single(x => x.Grupo.Id == g.Id).PlatillosQueLoUsan);
        Assert.Equal(0, lista.Single(x => x.Grupo.Id == vacio.Id).PlatillosQueLoUsan);
        Assert.Equal(2, await repo.ContarPlatillosQueLoUsanAsync(g.Id, CancellationToken.None));
        Assert.Equal(0, await repo.ContarPlatillosQueLoUsanAsync(vacio.Id, CancellationToken.None));
    }

    [Fact(DisplayName = "011/RF-13: el conteo de opciones activas sale en la consulta del catálogo")]
    public async Task Conteo_de_opciones_activas_sale_en_la_consulta_del_catalogo()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var v = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var uno = await GuardarGrupoAsync(cadena, r, "Guisos");
        var dos = await GuardarGrupoAsync(cadena, r, "Salsas");
        var sin = await GuardarGrupoAsync(cadena, r, "Sin opciones");
        await VincularPlatilloAsync(cadena, r, uno.Id, p, Ahora);
        await VincularVarianteAsync(cadena, r, dos.Id, v, Ahora);
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new OpcionModificadorRepository(ctx);
            var opciones = new[]
            {
                OpcionModificador.Crear(r, uno.Id, new DatosOpcionModificador("Pollo", 0m, 1), Ahora),
                OpcionModificador.Crear(r, uno.Id, new DatosOpcionModificador("Res", 0m, 2), Ahora),
                OpcionModificador.Crear(r, uno.Id, new DatosOpcionModificador("Inactiva", 0m, 3), Ahora),
                OpcionModificador.Crear(r, uno.Id, new DatosOpcionModificador("Eliminada", 0m, 4), Ahora),
                OpcionModificador.Crear(r, dos.Id, new DatosOpcionModificador("Verde", 0m, 1), Ahora),
            };
            opciones[2].Desactivar();
            opciones[3].Eliminar(Ahora);
            foreach (var opcion in opciones)
            {
                repo.Agregar(opcion);
            }

            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var lectura = PostgresFixture.CrearContexto(cadena, r);
        var grupos = new GrupoModificadoresRepository(lectura);
        var lista = await grupos.ListarConUsoAsync(CancellationToken.None);
        Assert.Equal(2, lista.Single(x => x.Grupo.Id == uno.Id).OpcionesActivas);
        Assert.Equal(1, lista.Single(x => x.Grupo.Id == dos.Id).OpcionesActivas);
        Assert.Equal(0, lista.Single(x => x.Grupo.Id == sin.Id).OpcionesActivas);
        Assert.Equal(2, await grupos.ContarOpcionesActivasAsync(uno.Id, CancellationToken.None));
        Assert.Equal(0, await grupos.ContarOpcionesActivasAsync(sin.Id, CancellationToken.None));
        Assert.Equal(2, Assert.Single(await grupos.ListarDePlatilloAsync(p, CancellationToken.None)).OpcionesActivas);
        Assert.Equal(1, Assert.Single(await grupos.ListarDeVariantesAsync([v], CancellationToken.None)).Grupo.OpcionesActivas);
    }

    [Fact(DisplayName = "009/RF-04: el conteo de uso ignora platillos y variantes eliminados")]
    public async Task Conteo_de_uso_ignora_platillos_y_variantes_eliminados()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var vivo = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var muerto = await SembrarPlatilloAsync(cadena, r, "Menudo");
        var otro = await SembrarPlatilloAsync(cadena, r, "Birria");
        var vMuerta = await SembrarVarianteAsync(cadena, r, otro, "Grande");
        var g = await GuardarGrupoAsync(cadena, r, "Picoso");
        await VincularPlatilloAsync(cadena, r, g.Id, vivo, Ahora);
        await VincularPlatilloAsync(cadena, r, g.Id, muerto, Ahora);
        await VincularVarianteAsync(cadena, r, g.Id, vMuerta, Ahora);
        await EjecutarAsync(cadena, $"update platillos set eliminada_en = now() where id = '{muerto}'");
        await EjecutarAsync(cadena, $"update variantes set eliminada_en = now() where id = '{vMuerta}'");

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var repo = new GrupoModificadoresRepository(ctx);
        Assert.Equal(1, (await repo.ListarConUsoAsync(CancellationToken.None)).Single().PlatillosQueLoUsan);
        Assert.Equal(1, await repo.ContarPlatillosQueLoUsanAsync(g.Id, CancellationToken.None));
    }

    [Theory(DisplayName = "009/RF-02: la base rechaza reglas inválidas")]
    [InlineData(3, 2)]
    [InlineData(0, 11)]
    public async Task Base_rechaza_reglas_invalidas(int minimo, int maximo)
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");

        var ex = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(cadena,
            "insert into grupos_modificadores (id, restaurante_id, nombre, nombre_normalizado, minimo, maximo, activo, creado_en) " +
            $"values (gen_random_uuid(), '{r}', 'X', 'x', {minimo}, {maximo}, true, now())"));
        Assert.Equal("ck_grupos_modificadores_regla", ex.ConstraintName);
    }

    [Fact(DisplayName = "009/RF-08: TieneVinculos detecta vínculos de platillo y de variante")]
    public async Task TieneVinculos_detecta_vinculos_de_platillo_y_de_variante()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var v = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var conPlatillo = await GuardarGrupoAsync(cadena, r, "A");
        var conVariante = await GuardarGrupoAsync(cadena, r, "B");
        var sinVinculos = await GuardarGrupoAsync(cadena, r, "C");
        await VincularPlatilloAsync(cadena, r, conPlatillo.Id, p, Ahora);
        await VincularVarianteAsync(cadena, r, conVariante.Id, v, Ahora);

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var repo = new GrupoModificadoresRepository(ctx);
        Assert.True(await repo.TieneVinculosAsync(conPlatillo.Id, CancellationToken.None));
        Assert.True(await repo.TieneVinculosAsync(conVariante.Id, CancellationToken.None));
        Assert.False(await repo.TieneVinculosAsync(sinVinculos.Id, CancellationToken.None));
    }

    [Fact(DisplayName = "009/RF-12: vincular dos veces lo mismo traduce a ConflictoException")]
    public async Task Vincular_dos_veces_traduce_a_conflicto()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var v = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var g = await GuardarGrupoAsync(cadena, r, "Picoso");
        await VincularPlatilloAsync(cadena, r, g.Id, p, Ahora);
        await VincularVarianteAsync(cadena, r, g.Id, v, Ahora);

        var porPlatillo = await Assert.ThrowsAsync<ConflictoException>(
            () => VincularPlatilloAsync(cadena, r, g.Id, p, Ahora.AddMinutes(1)));
        Assert.Equal(MensajesGrupo.YaVinculado, porPlatillo.Message);
        var porVariante = await Assert.ThrowsAsync<ConflictoException>(
            () => VincularVarianteAsync(cadena, r, g.Id, v, Ahora.AddMinutes(1)));
        Assert.Equal(MensajesGrupo.YaVinculado, porVariante.Message);
    }

    [Fact(DisplayName = "009/RF-15: quitar vínculos con seguimiento los borra de la base")]
    public async Task Quitar_vinculos_con_seguimiento_los_borra_de_la_base()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var v1 = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var v2 = await SembrarVarianteAsync(cadena, r, p, "Chica");
        var g = await GuardarGrupoAsync(cadena, r, "Picoso");
        await VincularPlatilloAsync(cadena, r, g.Id, p, Ahora);
        await VincularVarianteAsync(cadena, r, g.Id, v1, Ahora);
        await VincularVarianteAsync(cadena, r, g.Id, v2, Ahora);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new GrupoModificadoresRepository(ctx);
            foreach (var vinculo in await repo.ListarVinculosDeVariantesParaModificarAsync([v1, v2], CancellationToken.None))
            {
                repo.QuitarVinculo(vinculo);
            }

            foreach (var vinculo in await repo.ListarVinculosDePlatilloParaModificarAsync(p, CancellationToken.None))
            {
                repo.QuitarVinculo(vinculo);
            }

            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var nuevo = PostgresFixture.CrearContexto(cadena, r);
        var lector = new GrupoModificadoresRepository(nuevo);
        Assert.Empty(await lector.ListarDeVariantesAsync([v1, v2], CancellationToken.None));
        Assert.Empty(await lector.ListarDePlatilloAsync(p, CancellationToken.None));
        Assert.False(await lector.TieneVinculosAsync(g.Id, CancellationToken.None));
        Assert.Equal(0, await nuevo.Set<GrupoVariante>().IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await nuevo.Set<GrupoPlatillo>().IgnoreQueryFilters().CountAsync());
    }

    [Fact(DisplayName = "009/RF-15: los vínculos puntuales se obtienen con seguimiento y se quitan")]
    public async Task Vinculos_puntuales_con_seguimiento_se_quitan()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var v = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var g = await GuardarGrupoAsync(cadena, r, "Picoso");
        await VincularPlatilloAsync(cadena, r, g.Id, p, Ahora);
        await VincularVarianteAsync(cadena, r, g.Id, v, Ahora);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new GrupoModificadoresRepository(ctx);
            Assert.Null(await repo.ObtenerVinculoPlatilloAsync(Guid.NewGuid(), p, CancellationToken.None));
            repo.QuitarVinculo((await repo.ObtenerVinculoPlatilloAsync(g.Id, p, CancellationToken.None))!);
            repo.QuitarVinculo((await repo.ObtenerVinculoVarianteAsync(g.Id, v, CancellationToken.None))!);
            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await using var nuevo = PostgresFixture.CrearContexto(cadena, r);
        var lector = new GrupoModificadoresRepository(nuevo);
        Assert.Null(await lector.ObtenerVinculoPlatilloAsync(g.Id, p, CancellationToken.None));
        Assert.Null(await lector.ObtenerVinculoVarianteAsync(g.Id, v, CancellationToken.None));
    }

    [Fact(DisplayName = "009/RF-17: los vínculos se listan por fecha de vínculo")]
    public async Task Vinculos_se_listan_por_fecha_de_vinculo()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var v = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var a = await GuardarGrupoAsync(cadena, r, "A");
        var b = await GuardarGrupoAsync(cadena, r, "B");
        var c = await GuardarGrupoAsync(cadena, r, "C");
        // C se vincula primero; A y B empatan y se desempata por id de grupo.
        await VincularPlatilloAsync(cadena, r, c.Id, p, Ahora);
        await VincularPlatilloAsync(cadena, r, a.Id, p, Ahora.AddMinutes(5));
        await VincularPlatilloAsync(cadena, r, b.Id, p, Ahora.AddMinutes(5));
        await VincularVarianteAsync(cadena, r, b.Id, v, Ahora);
        await VincularVarianteAsync(cadena, r, a.Id, v, Ahora.AddMinutes(1));

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var repo = new GrupoModificadoresRepository(ctx);
        var empatados = new[] { a, b }.OrderBy(x => x.Id).Select(x => x.Id);
        var esperadoPlatillo = new[] { c.Id }.Concat(empatados);
        var delPlatillo = await repo.ListarDePlatilloAsync(p, CancellationToken.None);
        Assert.Equal(esperadoPlatillo, delPlatillo.Select(x => x.Grupo.Id));
        Assert.All(delPlatillo, x => Assert.Equal(1, x.PlatillosQueLoUsan));
        var deVariantes = await repo.ListarDeVariantesAsync([v], CancellationToken.None);
        Assert.Equal([b.Id, a.Id], deVariantes.Select(x => x.Grupo.Grupo.Id));
        Assert.All(deVariantes, x => Assert.Equal(v, x.VarianteId));
    }

    [Fact(DisplayName = "009/RNF-01: los grupos y vínculos de otro restaurante no se ven")]
    public async Task Grupos_y_vinculos_de_otro_restaurante_no_se_ven()
    {
        var cadena = await BaseMigradaAsync();
        var a = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var b = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var p = await SembrarPlatilloAsync(cadena, a, "Pozole");
        var v = await SembrarVarianteAsync(cadena, a, p, "Grande");
        var g = await GuardarGrupoAsync(cadena, a, "Picoso");
        await VincularPlatilloAsync(cadena, a, g.Id, p, Ahora);
        await VincularVarianteAsync(cadena, a, g.Id, v, Ahora);

        await using var ctx = PostgresFixture.CrearContexto(cadena, b);
        var repo = new GrupoModificadoresRepository(ctx);
        Assert.Null(await repo.ObtenerPorIdAsync(g.Id, CancellationToken.None));
        Assert.Empty(await repo.ListarConUsoAsync(CancellationToken.None));
        Assert.Equal(0, await repo.ContarPlatillosQueLoUsanAsync(g.Id, CancellationToken.None));
        Assert.False(await repo.ExisteNombreAsync("picoso", null, CancellationToken.None));
        Assert.False(await repo.TieneVinculosAsync(g.Id, CancellationToken.None));
        Assert.Empty(await repo.ListarDePlatilloAsync(p, CancellationToken.None));
        Assert.Empty(await repo.ListarDeVariantesAsync([v], CancellationToken.None));
        Assert.Null(await repo.ObtenerVinculoPlatilloAsync(g.Id, p, CancellationToken.None));
        Assert.Null(await repo.ObtenerVinculoVarianteAsync(g.Id, v, CancellationToken.None));
        Assert.Empty(await repo.ListarVinculosDePlatilloParaModificarAsync(p, CancellationToken.None));
        Assert.Empty(await repo.ListarVinculosDeVariantesParaModificarAsync([v], CancellationToken.None));
    }

    [Fact(DisplayName = "009/RNF-01: un grupo eliminado no se ve ni en las listas de vínculos")]
    public async Task Grupo_eliminado_no_se_ve()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var g = await GuardarGrupoAsync(cadena, r, "Picoso");
        await VincularPlatilloAsync(cadena, r, g.Id, p, Ahora);
        await EjecutarAsync(cadena, $"update grupos_modificadores set eliminada_en = now() where id = '{g.Id}'");

        await using var ctx = PostgresFixture.CrearContexto(cadena, r);
        var repo = new GrupoModificadoresRepository(ctx);
        Assert.Null(await repo.ObtenerPorIdAsync(g.Id, CancellationToken.None));
        Assert.Empty(await repo.ListarConUsoAsync(CancellationToken.None));
        Assert.Empty(await repo.ListarDePlatilloAsync(p, CancellationToken.None));
    }

    private sealed class RelojDePrueba(DateTimeOffset ahora) : Restaurante.Application.Abstracciones.IReloj
    {
        public DateTimeOffset Ahora { get; } = ahora;
    }

    [Fact(DisplayName = "009/RF-15: eliminar un platillo con variantes vinculadas borra los vínculos en la base")]
    public async Task Eliminar_platillo_con_variantes_vinculadas_borra_los_vinculos_en_la_base()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var otro = await SembrarPlatilloAsync(cadena, r, "Menudo");
        var v1 = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var v2 = await SembrarVarianteAsync(cadena, r, p, "Chica");
        var vOtro = await SembrarVarianteAsync(cadena, r, otro, "Unica");
        var g = await GuardarGrupoAsync(cadena, r, "Picoso");
        var h = await GuardarGrupoAsync(cadena, r, "Extras");
        await VincularPlatilloAsync(cadena, r, g.Id, p, Ahora);
        await VincularVarianteAsync(cadena, r, h.Id, v1, Ahora);
        await VincularVarianteAsync(cadena, r, h.Id, v2, Ahora);
        await VincularVarianteAsync(cadena, r, h.Id, vOtro, Ahora);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var handler = new Restaurante.Application.Features.Platillos.EliminarPlatillo.EliminarPlatilloHandler(
                new PlatilloRepository(ctx), new VarianteRepository(ctx), new GrupoModificadoresRepository(ctx),
                new DisponibilidadRepository(ctx, new ContextoRestauranteFijo(r)), new RelojDePrueba(Ahora.AddDays(1)));
            await handler.Handle(
                new Restaurante.Application.Features.Platillos.EliminarPlatillo.EliminarPlatilloCommand(p),
                CancellationToken.None);
        }

        await using var nuevo = PostgresFixture.CrearContexto(cadena, r);
        var lector = new GrupoModificadoresRepository(nuevo);
        Assert.Empty(await lector.ListarDePlatilloAsync(p, CancellationToken.None));
        Assert.Empty(await lector.ListarDeVariantesAsync([v1, v2], CancellationToken.None));
        Assert.False(await lector.TieneVinculosAsync(g.Id, CancellationToken.None));
        // El vínculo de otro platillo sigue y el grupo cuenta sólo ese platillo.
        Assert.Equal(vOtro, Assert.Single(await lector.ListarDeVariantesAsync([vOtro], CancellationToken.None)).VarianteId);
        Assert.Equal(1, await nuevo.Set<GrupoVariante>().IgnoreQueryFilters().CountAsync());
        Assert.Equal(0, await nuevo.Set<GrupoPlatillo>().IgnoreQueryFilters().CountAsync());
        Assert.Equal(1, await lector.ContarPlatillosQueLoUsanAsync(h.Id, CancellationToken.None));
    }

    [Fact(DisplayName = "009/RF-15: eliminar una variante borra sus vínculos en la base")]
    public async Task Eliminar_variante_borra_sus_vinculos_en_la_base()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var v1 = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var v2 = await SembrarVarianteAsync(cadena, r, p, "Chica");
        var g = await GuardarGrupoAsync(cadena, r, "Picoso");
        await VincularVarianteAsync(cadena, r, g.Id, v1, Ahora);
        await VincularVarianteAsync(cadena, r, g.Id, v2, Ahora);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var handler = new Restaurante.Application.Features.Variantes.EliminarVariante.EliminarVarianteHandler(
                new PlatilloRepository(ctx), new VarianteRepository(ctx), new GrupoModificadoresRepository(ctx),
                new DisponibilidadRepository(ctx, new ContextoRestauranteFijo(r)), new RelojDePrueba(Ahora.AddDays(1)));
            await handler.Handle(
                new Restaurante.Application.Features.Variantes.EliminarVariante.EliminarVarianteCommand(v1),
                CancellationToken.None);
        }

        await using var nuevo = PostgresFixture.CrearContexto(cadena, r);
        var lector = new GrupoModificadoresRepository(nuevo);
        Assert.Equal(v2, Assert.Single(await lector.ListarDeVariantesAsync([v1, v2], CancellationToken.None)).VarianteId);
        Assert.Equal(1, await nuevo.Set<GrupoVariante>().IgnoreQueryFilters().CountAsync());
    }

    [Fact(DisplayName = "012/RF-04: lista los vínculos de grupos activos con sus opciones activas")]
    public async Task Lista_los_vinculos_de_grupos_activos_con_sus_opciones_activas()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var ajeno = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var p = await SembrarPlatilloAsync(cadena, r, "Pozole");
        var v = await SembrarVarianteAsync(cadena, r, p, "Grande");
        var pAjeno = await SembrarPlatilloAsync(cadena, ajeno, "Birria");
        var vivo = await GuardarGrupoAsync(cadena, r, "Guisos");
        var deVariante = await GuardarGrupoAsync(cadena, r, "Salsas");
        var inactivo = await GuardarGrupoAsync(cadena, r, "Inactivo");
        var eliminado = await GuardarGrupoAsync(cadena, r, "Eliminado");
        var deOtro = await GuardarGrupoAsync(cadena, ajeno, "Ajeno");
        foreach (var g in new[] { vivo, inactivo, eliminado })
        {
            await VincularPlatilloAsync(cadena, r, g.Id, p, Ahora);
        }

        await VincularVarianteAsync(cadena, r, deVariante.Id, v, Ahora);
        await VincularPlatilloAsync(cadena, ajeno, deOtro.Id, pAjeno, Ahora);
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r))
        {
            var repo = new OpcionModificadorRepository(ctx);
            var opciones = new[]
            {
                OpcionModificador.Crear(r, vivo.Id, new DatosOpcionModificador("Pollo", 0m, 1), Ahora),
                OpcionModificador.Crear(r, vivo.Id, new DatosOpcionModificador("Res", 0m, 2), Ahora),
                OpcionModificador.Crear(r, vivo.Id, new DatosOpcionModificador("Inactiva", 0m, 3), Ahora),
                OpcionModificador.Crear(r, vivo.Id, new DatosOpcionModificador("Eliminada", 0m, 4), Ahora),
                OpcionModificador.Crear(r, deVariante.Id, new DatosOpcionModificador("Verde", 0m, 1), Ahora),
            };
            opciones[2].Desactivar();
            opciones[3].Eliminar(Ahora);
            foreach (var opcion in opciones)
            {
                repo.Agregar(opcion);
            }

            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        await EjecutarAsync(cadena, $"update grupos_modificadores set activo = false where id = '{inactivo.Id}'");
        await EjecutarAsync(cadena, $"update grupos_modificadores set eliminada_en = now() where id = '{eliminado.Id}'");

        await using var lectura = PostgresFixture.CrearContexto(cadena, r);
        var vinculos = await new GrupoModificadoresRepository(lectura)
            .ListarVinculosDeGruposActivosAsync(CancellationToken.None);

        Assert.Equal(2, vinculos.Count);
        var dePlatillo = vinculos.Single(x => x.PlatilloId == p);
        Assert.Null(dePlatillo.VarianteId);
        Assert.Equal(vivo.Id, dePlatillo.Grupo.Id);
        Assert.Equal(2, dePlatillo.OpcionesActivas);
        var porVariante = vinculos.Single(x => x.VarianteId == v);
        Assert.Null(porVariante.PlatilloId);
        Assert.Equal(deVariante.Id, porVariante.Grupo.Id);
        Assert.Equal(1, porVariante.OpcionesActivas);
    }
}
