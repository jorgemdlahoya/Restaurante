using Microsoft.EntityFrameworkCore;
using Npgsql;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Sucursales;
using Restaurante.Domain.Usuarios;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class DisponibilidadIntegracionTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await postgres.CrearBaseAsync();
        await using var ctx = PostgresFixture.CrearContexto(cadena);
        await new AplicadorMigraciones(ctx).AplicarAsync(true, CancellationToken.None);
        return cadena;
    }

    private static DisponibilidadRepository Repo(RestauranteDbContext ctx, Guid restauranteId) =>
        new(ctx, new ContextoRestauranteFijo(restauranteId));

    private static async Task<Guid> SembrarSucursalAsync(string cadena, Guid restauranteId, string slug, string whatsApp)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var sucursal = Sucursal.Crear(
            restauranteId,
            slug,
            new DatosSucursal(slug, "Calle 1", "+525511111111", whatsApp, null, slug[..2].ToUpperInvariant(), ZonasHorarias.PorDefecto),
            Ahora);
        var repo = new SucursalRepository(ctx);
        repo.Agregar(sucursal, HorarioDia.SemanaCerrada(restauranteId, sucursal.Id));
        await repo.GuardarCambiosAsync(CancellationToken.None);
        return sucursal.Id;
    }

    private static async Task<Guid> SembrarUsuarioAsync(string cadena, Guid restauranteId, Guid sucursalId, string nombre)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var usuario = Usuario.Crear(restauranteId, nombre, "h", Rol.Cocinero, [sucursalId], Ahora);
        ctx.Usuarios.Add(usuario);
        await ctx.SaveChangesAsync();
        return usuario.Id;
    }

    private static async Task<Categoria> SembrarCategoriaAsync(
        string cadena, Guid restauranteId, string nombre, bool activa = true, bool eliminada = false)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var categoria = Categoria.Crear(restauranteId, new DatosCategoria(nombre, null, 1), Ahora);
        if (!activa)
        {
            categoria.Desactivar();
        }

        if (eliminada)
        {
            categoria.Eliminar(Ahora);
        }

        ctx.Categorias.Add(categoria);
        await ctx.SaveChangesAsync();
        return categoria;
    }

    private static async Task<Platillo> SembrarPlatilloAsync(
        string cadena, Guid restauranteId, Guid categoriaId, string nombre, bool activo = true, bool eliminado = false)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var platillo = Platillo.Crear(restauranteId, categoriaId, new DatosPlatillo(nombre, null, null, 1, []), Ahora);
        if (!activo)
        {
            platillo.Desactivar();
        }

        if (eliminado)
        {
            platillo.Eliminar(Ahora);
        }

        ctx.Platillos.Add(platillo);
        await ctx.SaveChangesAsync();
        return platillo;
    }

    private static async Task<Variante> SembrarVarianteAsync(
        string cadena, Guid restauranteId, Guid platilloId, string nombre, bool activa = true, bool eliminada = false)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId);
        var variante = Variante.Crear(restauranteId, platilloId, new DatosVariante(nombre, 10m, null), Ahora);
        if (!activa)
        {
            variante.Desactivar();
        }

        if (eliminada)
        {
            variante.Eliminar(Ahora);
        }

        ctx.Variantes.Add(variante);
        await ctx.SaveChangesAsync();
        return variante;
    }

    private static async Task MarcarPlatilloAsync(
        string cadena, Guid restauranteId, Guid sucursalId, Guid platilloId, Guid usuarioId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var repo = Repo(ctx, restauranteId);
        repo.Agregar(PlatilloAgotado.Crear(restauranteId, sucursalId, platilloId, usuarioId, Ahora));
        await repo.GuardarCambiosAsync(CancellationToken.None);
    }

    private static async Task MarcarVarianteAsync(
        string cadena, Guid restauranteId, Guid sucursalId, Guid varianteId, Guid usuarioId)
    {
        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId);
        var repo = Repo(ctx, restauranteId);
        repo.Agregar(VarianteAgotada.Crear(restauranteId, sucursalId, varianteId, usuarioId, Ahora));
        await repo.GuardarCambiosAsync(CancellationToken.None);
    }

    [Fact(DisplayName = "010/RF-01: el menú a la venta excluye inactivos y eliminados")]
    public async Task Menu_a_la_venta_excluye_inactivos_y_eliminados()
    {
        var cadena = await BaseMigradaAsync();
        var a = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var b = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");

        var activa = await SembrarCategoriaAsync(cadena, a, "Sopas");
        var inactiva = await SembrarCategoriaAsync(cadena, a, "Postres", activa: false);
        var eliminada = await SembrarCategoriaAsync(cadena, a, "Bebidas", eliminada: true);
        var deOtro = await SembrarCategoriaAsync(cadena, b, "Ajena");

        var pozole = await SembrarPlatilloAsync(cadena, a, activa.Id, "Pozole");
        var platilloInactivo = await SembrarPlatilloAsync(cadena, a, activa.Id, "Menudo", activo: false);
        var platilloEliminado = await SembrarPlatilloAsync(cadena, a, activa.Id, "Caldo", eliminado: true);
        var enCategoriaInactiva = await SembrarPlatilloAsync(cadena, a, inactiva.Id, "Flan");
        await SembrarPlatilloAsync(cadena, b, deOtro.Id, "Ajeno");

        var grande = await SembrarVarianteAsync(cadena, a, pozole.Id, "Grande");
        await SembrarVarianteAsync(cadena, a, pozole.Id, "Chico", activa: false);
        await SembrarVarianteAsync(cadena, a, pozole.Id, "Mediano", eliminada: true);
        await SembrarVarianteAsync(cadena, a, platilloInactivo.Id, "De inactivo");
        await SembrarVarianteAsync(cadena, a, platilloEliminado.Id, "De eliminado");
        await SembrarVarianteAsync(cadena, a, enCategoriaInactiva.Id, "De categoría inactiva");

        await using var ctx = PostgresFixture.CrearContexto(cadena, a);
        var menu = await Repo(ctx, a).CargarMenuALaVentaAsync(CancellationToken.None);

        Assert.Equal([activa.Id], menu.Categorias.Select(c => c.Id));
        Assert.Equal([pozole.Id], menu.Platillos.Select(p => p.Id));
        Assert.Equal([grande.Id], menu.Variantes.Select(v => v.Id));
        Assert.Empty(ctx.ChangeTracker.Entries());
        Assert.DoesNotContain(eliminada.Id, menu.Categorias.Select(c => c.Id));
    }

    [Fact(DisplayName = "010/RF-01: las marcas se aíslan por sucursal")]
    public async Task Las_marcas_se_aislan_por_sucursal()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var norte = await SembrarSucursalAsync(cadena, r, "norte", "+525500000002");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        var variante = await SembrarVarianteAsync(cadena, r, platillo.Id, "Grande");

        await MarcarPlatilloAsync(cadena, r, centro, platillo.Id, usuario);
        await MarcarVarianteAsync(cadena, r, centro, variante.Id, usuario);

        await using (var enNorte = PostgresFixture.CrearContexto(cadena, r, norte))
        {
            var repo = Repo(enNorte, r);
            Assert.Empty(await repo.ListarPlatillosAgotadosAsync(CancellationToken.None));
            Assert.Empty(await repo.ListarVariantesAgotadasAsync(CancellationToken.None));
            Assert.Null(await repo.ObtenerPlatilloAgotadoAsync(platillo.Id, CancellationToken.None));
            Assert.Null(await repo.ObtenerVarianteAgotadaAsync(variante.Id, CancellationToken.None));
        }

        await using var enCentro = PostgresFixture.CrearContexto(cadena, r, centro);
        var repoCentro = Repo(enCentro, r);
        Assert.Equal([platillo.Id], await repoCentro.ListarPlatillosAgotadosAsync(CancellationToken.None));
        Assert.Equal([variante.Id], await repoCentro.ListarVariantesAgotadasAsync(CancellationToken.None));
        var marca = await repoCentro.ObtenerPlatilloAgotadoAsync(platillo.Id, CancellationToken.None);
        Assert.NotNull(marca);
        Assert.Equal(EntityState.Unchanged, enCentro.Entry(marca).State);
    }

    [Fact(DisplayName = "010/RF-07: las marcas para modificar incluyen todas las sucursales del restaurante y no otras")]
    public async Task Marcas_para_modificar_incluyen_todas_las_sucursales_del_restaurante_y_no_otras()
    {
        var cadena = await BaseMigradaAsync();
        var a = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var b = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var centroA = await SembrarSucursalAsync(cadena, a, "centro", "+525500000001");
        var norteA = await SembrarSucursalAsync(cadena, a, "norte", "+525500000002");
        var centroB = await SembrarSucursalAsync(cadena, b, "centro", "+525500000003");
        var usuarioA = await SembrarUsuarioAsync(cadena, a, centroA, "ana");
        var usuarioB = await SembrarUsuarioAsync(cadena, b, centroB, "beto");

        var categoriaA = await SembrarCategoriaAsync(cadena, a, "Sopas");
        var platilloA = await SembrarPlatilloAsync(cadena, a, categoriaA.Id, "Pozole");
        var otroA = await SembrarPlatilloAsync(cadena, a, categoriaA.Id, "Menudo");
        var varianteA1 = await SembrarVarianteAsync(cadena, a, platilloA.Id, "Grande");
        var varianteA2 = await SembrarVarianteAsync(cadena, a, platilloA.Id, "Chico");
        var categoriaB = await SembrarCategoriaAsync(cadena, b, "Sopas");
        var platilloB = await SembrarPlatilloAsync(cadena, b, categoriaB.Id, "Pozole");
        var varianteB = await SembrarVarianteAsync(cadena, b, platilloB.Id, "Grande");

        await MarcarPlatilloAsync(cadena, a, centroA, platilloA.Id, usuarioA);
        await MarcarPlatilloAsync(cadena, a, norteA, platilloA.Id, usuarioA);
        await MarcarPlatilloAsync(cadena, a, centroA, otroA.Id, usuarioA);
        await MarcarPlatilloAsync(cadena, b, centroB, platilloB.Id, usuarioB);
        await MarcarVarianteAsync(cadena, a, centroA, varianteA1.Id, usuarioA);
        await MarcarVarianteAsync(cadena, a, norteA, varianteA1.Id, usuarioA);
        await MarcarVarianteAsync(cadena, a, norteA, varianteA2.Id, usuarioA);
        await MarcarVarianteAsync(cadena, b, centroB, varianteB.Id, usuarioB);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, a, centroA))
        {
            var repo = Repo(ctx, a);
            var marcasPlatillo = await repo.ListarMarcasDePlatilloParaModificarAsync(platilloA.Id, CancellationToken.None);
            Assert.Equal(2, marcasPlatillo.Count);
            Assert.Equal(new[] { centroA, norteA }.Order(), marcasPlatillo.Select(m => m.SucursalId).Order());
            Assert.All(marcasPlatillo, m => Assert.Equal(EntityState.Unchanged, ctx.Entry(m).State));

            var marcasVariante = await repo.ListarMarcasDeVariantesParaModificarAsync(
                [varianteA1.Id, varianteA2.Id, varianteB.Id], CancellationToken.None);
            Assert.Equal(3, marcasVariante.Count);
            Assert.DoesNotContain(marcasVariante, m => m.RestauranteId == b);

            foreach (var marca in marcasPlatillo)
            {
                repo.Quitar(marca);
            }

            foreach (var marca in marcasVariante)
            {
                repo.Quitar(marca);
            }

            await repo.GuardarCambiosAsync(CancellationToken.None);
        }

        // Comprobado con un contexto nuevo y sin filtro de sucursal: sólo quedan las del otro platillo y las del otro restaurante.
        await using var verificacion = PostgresFixture.CrearContexto(cadena, a, centroA);
        var platillosRestantes = await verificacion.Set<PlatilloAgotado>().IgnoreQueryFilters()
            .Select(m => m.PlatilloId).ToListAsync();
        Assert.Equal(new[] { otroA.Id, platilloB.Id }.Order(), platillosRestantes.Order());
        var variantesRestantes = await verificacion.Set<VarianteAgotada>().IgnoreQueryFilters()
            .Select(m => m.VarianteId).ToListAsync();
        Assert.Equal([varianteB.Id], variantesRestantes);
    }

    private sealed class RelojDePrueba(DateTimeOffset ahora) : Restaurante.Application.Abstracciones.IReloj
    {
        public DateTimeOffset Ahora { get; } = ahora;
    }

    [Fact(DisplayName = "010/RF-07: eliminar un platillo agotado en dos sucursales borra las marcas en la base")]
    public async Task Eliminar_platillo_agotado_en_dos_sucursales_borra_las_marcas_en_la_base()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var norte = await SembrarSucursalAsync(cadena, r, "norte", "+525500000002");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        var otro = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Menudo");
        var grande = await SembrarVarianteAsync(cadena, r, platillo.Id, "Grande");
        var chica = await SembrarVarianteAsync(cadena, r, platillo.Id, "Chica");
        var deOtro = await SembrarVarianteAsync(cadena, r, otro.Id, "Regular");
        await MarcarPlatilloAsync(cadena, r, centro, platillo.Id, usuario);
        await MarcarPlatilloAsync(cadena, r, norte, platillo.Id, usuario);
        await MarcarPlatilloAsync(cadena, r, norte, otro.Id, usuario);
        await MarcarVarianteAsync(cadena, r, centro, grande.Id, usuario);
        await MarcarVarianteAsync(cadena, r, norte, grande.Id, usuario);
        await MarcarVarianteAsync(cadena, r, norte, chica.Id, usuario);
        await MarcarVarianteAsync(cadena, r, centro, deOtro.Id, usuario);

        // Handler real con repositorios reales sobre un contexto de la sucursal Centro: las de Norte también se borran.
        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, centro))
        {
            var handler = new Restaurante.Application.Features.Platillos.EliminarPlatillo.EliminarPlatilloHandler(
                new PlatilloRepository(ctx), new VarianteRepository(ctx), new GrupoModificadoresRepository(ctx),
                Repo(ctx, r), new RelojDePrueba(Ahora.AddDays(1)));
            await handler.Handle(
                new Restaurante.Application.Features.Platillos.EliminarPlatillo.EliminarPlatilloCommand(platillo.Id),
                CancellationToken.None);
        }

        await using var nuevo = PostgresFixture.CrearContexto(cadena, r, centro);
        var platillos = await nuevo.Set<PlatilloAgotado>().IgnoreQueryFilters().AsNoTracking().ToListAsync();
        var marcaRestante = Assert.Single(platillos);
        Assert.Equal(otro.Id, marcaRestante.PlatilloId);
        Assert.Equal(norte, marcaRestante.SucursalId);
        var variantes = await nuevo.Set<VarianteAgotada>().IgnoreQueryFilters().AsNoTracking().ToListAsync();
        var varianteRestante = Assert.Single(variantes);
        Assert.Equal(deOtro.Id, varianteRestante.VarianteId);
        Assert.Equal(centro, varianteRestante.SucursalId);
    }

    [Fact(DisplayName = "010/RF-07: eliminar una variante borra sus marcas en la base")]
    public async Task Eliminar_variante_borra_sus_marcas_en_la_base()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var norte = await SembrarSucursalAsync(cadena, r, "norte", "+525500000002");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        var grande = await SembrarVarianteAsync(cadena, r, platillo.Id, "Grande");
        var chica = await SembrarVarianteAsync(cadena, r, platillo.Id, "Chica");
        await MarcarVarianteAsync(cadena, r, centro, grande.Id, usuario);
        await MarcarVarianteAsync(cadena, r, norte, grande.Id, usuario);
        await MarcarVarianteAsync(cadena, r, norte, chica.Id, usuario);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, centro))
        {
            var handler = new Restaurante.Application.Features.Variantes.EliminarVariante.EliminarVarianteHandler(
                new PlatilloRepository(ctx), new VarianteRepository(ctx), new GrupoModificadoresRepository(ctx),
                Repo(ctx, r), new RelojDePrueba(Ahora.AddDays(1)));
            await handler.Handle(
                new Restaurante.Application.Features.Variantes.EliminarVariante.EliminarVarianteCommand(grande.Id),
                CancellationToken.None);
        }

        await using var nuevo = PostgresFixture.CrearContexto(cadena, r, centro);
        var restante = Assert.Single(await nuevo.Set<VarianteAgotada>().IgnoreQueryFilters().AsNoTracking().ToListAsync());
        Assert.Equal(chica.Id, restante.VarianteId);
    }

    [Fact(DisplayName = "010/RF-02: una marca repetida se absorbe y queda una sola fila; el usuario se exige")]
    public async Task Marca_repetida_se_absorbe_y_queda_una_sola_fila_y_el_usuario_se_exige()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        var variante = await SembrarVarianteAsync(cadena, r, platillo.Id, "Grande");

        await MarcarPlatilloAsync(cadena, r, centro, platillo.Id, usuario);
        await MarcarVarianteAsync(cadena, r, centro, variante.Id, usuario);

        // Repetir la marca ya no es un error (idempotencia): el repositorio absorbe la violación de la clave primaria.
        await MarcarPlatilloAsync(cadena, r, centro, platillo.Id, usuario);
        await MarcarVarianteAsync(cadena, r, centro, variante.Id, usuario);
        await using (var lectura = PostgresFixture.CrearContexto(cadena, r, centro))
        {
            Assert.Single(await Repo(lectura, r).ListarPlatillosAgotadosAsync(CancellationToken.None));
            Assert.Single(await Repo(lectura, r).ListarVariantesAgotadasAsync(CancellationToken.None));
        }

        var otroPlatillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Menudo");
        var sinUsuario = await Assert.ThrowsAsync<DbUpdateException>(
            () => MarcarPlatilloAsync(cadena, r, centro, otroPlatillo.Id, Guid.NewGuid()));
        Assert.Equal(
            PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(sinUsuario.InnerException).SqlState);
    }

    [Fact(DisplayName = "010/RF-02: dos marcas simultáneas del mismo platillo dejan una sola fila sin error")]
    public async Task Dos_marcas_simultaneas_del_mismo_platillo_dejan_una_sola_fila()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");

        await using var ctx1 = PostgresFixture.CrearContexto(cadena, r, centro);
        await using var ctx2 = PostgresFixture.CrearContexto(cadena, r, centro);
        var repo1 = Repo(ctx1, r);
        var repo2 = Repo(ctx2, r);
        repo1.Agregar(PlatilloAgotado.Crear(r, centro, platillo.Id, usuario, Ahora));
        repo2.Agregar(PlatilloAgotado.Crear(r, centro, platillo.Id, usuario, Ahora));

        await repo1.GuardarCambiosAsync(CancellationToken.None);
        await repo2.GuardarCambiosAsync(CancellationToken.None);

        Assert.DoesNotContain(ctx2.ChangeTracker.Entries<PlatilloAgotado>(), e => e.State == EntityState.Added);
        await using var lectura = PostgresFixture.CrearContexto(cadena, r, centro);
        Assert.Equal([platillo.Id], await Repo(lectura, r).ListarPlatillosAgotadosAsync(CancellationToken.None));
    }

    [Fact(DisplayName = "010/RF-02: una marca duplicada junto con otro cambio no se absorbe")]
    public async Task Marca_duplicada_junto_con_otro_cambio_no_se_absorbe()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        await MarcarPlatilloAsync(cadena, r, centro, platillo.Id, usuario);

        await using (var ctx = PostgresFixture.CrearContexto(cadena, r, centro))
        {
            var repo = Repo(ctx, r);
            var cargada = await ctx.Categorias.SingleAsync(c => c.Id == categoria.Id);
            cargada.Desactivar();
            repo.Agregar(PlatilloAgotado.Crear(r, centro, platillo.Id, usuario, Ahora));

            await Assert.ThrowsAsync<DbUpdateException>(() => repo.GuardarCambiosAsync(CancellationToken.None));
        }

        await using var verificacion = PostgresFixture.CrearContexto(cadena, r, centro);
        Assert.True((await verificacion.Categorias.SingleAsync(c => c.Id == categoria.Id)).Activa);
    }

    [Fact(DisplayName = "010/RF-02: quitar la misma marca dos veces a la vez no falla")]
    public async Task Quitar_la_misma_marca_de_platillo_dos_veces_a_la_vez_no_falla()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        await MarcarPlatilloAsync(cadena, r, centro, platillo.Id, usuario);

        await using var ctx1 = PostgresFixture.CrearContexto(cadena, r, centro);
        await using var ctx2 = PostgresFixture.CrearContexto(cadena, r, centro);
        var repo1 = Repo(ctx1, r);
        var repo2 = Repo(ctx2, r);
        repo1.Quitar((await repo1.ObtenerPlatilloAgotadoAsync(platillo.Id, CancellationToken.None))!);
        repo2.Quitar((await repo2.ObtenerPlatilloAgotadoAsync(platillo.Id, CancellationToken.None))!);

        await repo1.GuardarCambiosAsync(CancellationToken.None);
        await repo2.GuardarCambiosAsync(CancellationToken.None);

        Assert.Empty(ctx2.ChangeTracker.Entries<PlatilloAgotado>());
        await using var lectura = PostgresFixture.CrearContexto(cadena, r, centro);
        Assert.Empty(await Repo(lectura, r).ListarPlatillosAgotadosAsync(CancellationToken.None));
    }

    [Fact(DisplayName = "010/RF-03: quitar la misma marca de variante dos veces a la vez no falla")]
    public async Task Quitar_la_misma_marca_de_variante_dos_veces_a_la_vez_no_falla()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        var variante = await SembrarVarianteAsync(cadena, r, platillo.Id, "Grande");
        await MarcarVarianteAsync(cadena, r, centro, variante.Id, usuario);

        await using var ctx1 = PostgresFixture.CrearContexto(cadena, r, centro);
        await using var ctx2 = PostgresFixture.CrearContexto(cadena, r, centro);
        var repo1 = Repo(ctx1, r);
        var repo2 = Repo(ctx2, r);
        repo1.Quitar((await repo1.ObtenerVarianteAgotadaAsync(variante.Id, CancellationToken.None))!);
        repo2.Quitar((await repo2.ObtenerVarianteAgotadaAsync(variante.Id, CancellationToken.None))!);

        await repo1.GuardarCambiosAsync(CancellationToken.None);
        await repo2.GuardarCambiosAsync(CancellationToken.None);

        Assert.Empty(ctx2.ChangeTracker.Entries<VarianteAgotada>());
        await using var lectura = PostgresFixture.CrearContexto(cadena, r, centro);
        Assert.Empty(await Repo(lectura, r).ListarVariantesAgotadasAsync(CancellationToken.None));
    }

    [Fact(DisplayName = "010/RF-02: un borrado concurrente de marca junto con otro cambio no se absorbe")]
    public async Task Borrado_concurrente_de_marca_junto_con_otro_cambio_no_se_absorbe()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        await MarcarPlatilloAsync(cadena, r, centro, platillo.Id, usuario);

        await using var ctx1 = PostgresFixture.CrearContexto(cadena, r, centro);
        await using var ctx2 = PostgresFixture.CrearContexto(cadena, r, centro);
        var repo1 = Repo(ctx1, r);
        var repo2 = Repo(ctx2, r);
        repo1.Quitar((await repo1.ObtenerPlatilloAgotadoAsync(platillo.Id, CancellationToken.None))!);
        repo2.Quitar((await repo2.ObtenerPlatilloAgotadoAsync(platillo.Id, CancellationToken.None))!);
        (await ctx2.Categorias.SingleAsync(c => c.Id == categoria.Id)).Desactivar();

        await repo1.GuardarCambiosAsync(CancellationToken.None);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => repo2.GuardarCambiosAsync(CancellationToken.None));

        await using var verificacion = PostgresFixture.CrearContexto(cadena, r, centro);
        Assert.True((await verificacion.Categorias.SingleAsync(c => c.Id == categoria.Id)).Activa);
    }

    private sealed class ContadorDeComandos : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        public int Total { get; private set; }

        public override System.Data.Common.DbDataReader ReaderExecuted(
            System.Data.Common.DbCommand comando,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandExecutedEventData datos,
            System.Data.Common.DbDataReader resultado)
        {
            Total++;
            return resultado;
        }

        public override ValueTask<System.Data.Common.DbDataReader> ReaderExecutedAsync(
            System.Data.Common.DbCommand comando,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandExecutedEventData datos,
            System.Data.Common.DbDataReader resultado,
            CancellationToken ct = default)
        {
            Total++;
            return ValueTask.FromResult(resultado);
        }
    }

    private static async Task<int> ContarConsultasDelGetAsync(string cadena, Guid r, Guid sucursal)
    {
        var contador = new ContadorDeComandos();
        var opciones = new DbContextOptionsBuilder<RestauranteDbContext>().UseNpgsql(cadena).AddInterceptors(contador).Options;
        await using var ctx = new RestauranteDbContext(opciones, new ContextoRestauranteFijo(r), new ContextoSucursalFijo(sucursal));
        var repo = Repo(ctx, r);
        await repo.CargarMenuALaVentaAsync(CancellationToken.None);
        await repo.ListarPlatillosAgotadosAsync(CancellationToken.None);
        await repo.ListarVariantesAgotadasAsync(CancellationToken.None);
        return contador.Total;
    }

    [Fact(DisplayName = "010/RNF-02: GET de disponibilidad hace un número fijo de consultas")]
    public async Task Get_de_disponibilidad_hace_un_numero_fijo_de_consultas()
    {
        var cadenaUno = await BaseMigradaAsync();
        var cadenaCinco = await BaseMigradaAsync();
        var conteos = new List<int>();
        foreach (var (cadena, n) in new[] { (cadenaUno, 1), (cadenaCinco, 5) })
        {
            var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
            var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
            var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
            var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
            for (var i = 0; i < n; i++)
            {
                var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, $"Platillo {i}");
                var variante = await SembrarVarianteAsync(cadena, r, platillo.Id, "Grande");
                await SembrarVarianteAsync(cadena, r, platillo.Id, "Chica");
                await MarcarPlatilloAsync(cadena, r, centro, platillo.Id, usuario);
                await MarcarVarianteAsync(cadena, r, centro, variante.Id, usuario);
            }

            conteos.Add(await ContarConsultasDelGetAsync(cadena, r, centro));
        }

        Assert.True(conteos[0] > 0);
        Assert.Equal(conteos[0], conteos[1]);
    }

    [Fact(DisplayName = "010/RF-03: dos marcas simultáneas de la misma variante dejan una sola fila sin error")]
    public async Task Dos_marcas_simultaneas_de_la_misma_variante_dejan_una_sola_fila()
    {
        var cadena = await BaseMigradaAsync();
        var r = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var centro = await SembrarSucursalAsync(cadena, r, "centro", "+525500000001");
        var usuario = await SembrarUsuarioAsync(cadena, r, centro, "ana");
        var categoria = await SembrarCategoriaAsync(cadena, r, "Sopas");
        var platillo = await SembrarPlatilloAsync(cadena, r, categoria.Id, "Pozole");
        var variante = await SembrarVarianteAsync(cadena, r, platillo.Id, "Grande");

        await using var ctx1 = PostgresFixture.CrearContexto(cadena, r, centro);
        await using var ctx2 = PostgresFixture.CrearContexto(cadena, r, centro);
        var repo1 = Repo(ctx1, r);
        var repo2 = Repo(ctx2, r);
        repo1.Agregar(VarianteAgotada.Crear(r, centro, variante.Id, usuario, Ahora));
        repo2.Agregar(VarianteAgotada.Crear(r, centro, variante.Id, usuario, Ahora));

        await repo1.GuardarCambiosAsync(CancellationToken.None);
        await repo2.GuardarCambiosAsync(CancellationToken.None);

        Assert.DoesNotContain(ctx2.ChangeTracker.Entries<VarianteAgotada>(), e => e.State == EntityState.Added);
        await using var lectura = PostgresFixture.CrearContexto(cadena, r, centro);
        Assert.Equal([variante.Id], await Repo(lectura, r).ListarVariantesAgotadasAsync(CancellationToken.None));
    }
}
