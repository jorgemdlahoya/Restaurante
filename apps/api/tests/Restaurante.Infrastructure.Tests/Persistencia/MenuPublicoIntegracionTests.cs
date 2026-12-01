using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Restaurante.Application.Features.MenuPublico;
using Restaurante.Application.Features.MenuPublico.ObtenerMenuPublico;
using Restaurante.Domain.Menu;
using Restaurante.Domain.Usuarios;
using Restaurante.Infrastructure.Persistencia;

namespace Restaurante.Infrastructure.Tests.Persistencia;

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class MenuPublicoIntegracionTests(PostgresFixture postgres)
{
    private static readonly DateTimeOffset Ahora = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class ContadorDeComandos : DbCommandInterceptor
    {
        public int Total { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Total++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Total++;
            return base.ReaderExecuting(command, eventData, result);
        }
    }

    /// <summary>Siembra un menú con <paramref name="platillos"/> platillos de dos variantes (uno agotado, uno con grupo) y cuenta los comandos del handler.</summary>
    private async Task<(int Comandos, MenuPublicoDto Menu)> ComandosDelMenuAsync(int platillos)
    {
        var cadena = await postgres.CrearBaseAsync();
        await using (var migracion = PostgresFixture.CrearContexto(cadena))
        {
            await new AplicadorMigraciones(migracion).AplicarAsync(true, CancellationToken.None);
        }

        var restauranteId = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var sucursalId = await PostgresFixture.SembrarSucursalAsync(cadena, restauranteId);

        await using (var siembra = PostgresFixture.CrearContexto(cadena, restauranteId, sucursalId))
        {
            var categoria = Categoria.Crear(restauranteId, new DatosCategoria("Antojitos", null, 1), Ahora);
            siembra.Categorias.Add(categoria);
            var usuario = Usuario.Crear(restauranteId, "cocina", "h", Rol.Cocinero, [sucursalId], Ahora);
            siembra.Usuarios.Add(usuario);
            var grupo = GrupoModificadores.Crear(restauranteId, new DatosGrupoModificadores("Extras", 0, 2), Ahora);
            siembra.GruposModificadores.Add(grupo);
            siembra.OpcionesModificador.Add(
                OpcionModificador.Crear(restauranteId, grupo.Id, new DatosOpcionModificador("Queso", 5m, 1), Ahora));
            for (var i = 0; i < platillos; i++)
            {
                var platillo = Platillo.Crear(restauranteId, categoria.Id, new DatosPlatillo("Platillo " + i, null, null, i + 1, []), Ahora);
                siembra.Platillos.Add(platillo);
                siembra.Variantes.Add(Variante.Crear(restauranteId, platillo.Id, new DatosVariante("Chica", 10m + i, null), Ahora));
                var grande = Variante.Crear(restauranteId, platillo.Id, new DatosVariante("Grande", 20m + i, null), Ahora);
                siembra.Variantes.Add(grande);
                if (i % 2 == 0)
                {
                    siembra.GruposPlatillo.Add(GrupoPlatillo.Crear(restauranteId, grupo.Id, platillo.Id, Ahora));
                }

                if (i % 3 == 0)
                {
                    siembra.VariantesAgotadas.Add(VarianteAgotada.Crear(restauranteId, sucursalId, grande.Id, usuario.Id, Ahora));
                }
            }

            await siembra.SaveChangesAsync();
        }

        var contador = new ContadorDeComandos();
        var opciones = new DbContextOptionsBuilder<RestauranteDbContext>()
            .UseNpgsql(cadena).AddInterceptors(contador).Options;
        await using var ctx = new RestauranteDbContext(
            opciones, new ContextoRestauranteFijo(restauranteId), new ContextoSucursalFijo(sucursalId));
        var handler = new ObtenerMenuPublicoHandler(
            new DisponibilidadRepository(ctx, new ContextoRestauranteFijo(restauranteId)),
            new GrupoModificadoresRepository(ctx),
            new SucursalRepository(ctx),
            new ContextoSucursalFijo(sucursalId));

        var menu = await handler.Handle(new ObtenerMenuPublicoQuery(), CancellationToken.None);
        return (contador.Total, menu);
    }

    [Fact(DisplayName = "012/RNF-01: el menú público de A no incluye datos del restaurante B")]
    public async Task El_menu_de_A_no_incluye_datos_de_B()
    {
        var cadena = await postgres.CrearBaseAsync();
        await using (var migracion = PostgresFixture.CrearContexto(cadena))
        {
            await new AplicadorMigraciones(migracion).AplicarAsync(true, CancellationToken.None);
        }

        var restauranteA = await PostgresFixture.SembrarRestauranteAsync(cadena, "alfa");
        var sucursalA = await PostgresFixture.SembrarSucursalAsync(cadena, restauranteA);
        var restauranteB = await PostgresFixture.SembrarRestauranteAsync(cadena, "beta");
        var sucursalB = await PostgresFixture.SembrarSucursalAsync(cadena, restauranteB, "+525500008888");

        await using (var siembra = PostgresFixture.CrearContexto(cadena, restauranteA, sucursalA))
        {
            // A: Tacos (una variante) y Pozole (una variante viva y otra eliminada vinculada a un grupo completo).
            var categoriaA = Categoria.Crear(restauranteA, new DatosCategoria("Antojitos A", null, 1), Ahora);
            siembra.Categorias.Add(categoriaA);
            var tacos = Platillo.Crear(restauranteA, categoriaA.Id, new DatosPlatillo("Tacos", null, null, 1, []), Ahora);
            var pozole = Platillo.Crear(restauranteA, categoriaA.Id, new DatosPlatillo("Pozole", null, null, 2, []), Ahora);
            siembra.Platillos.AddRange(tacos, pozole);
            var variantePozole = Variante.Crear(restauranteA, pozole.Id, new DatosVariante("Chico", 95m, null), Ahora);
            var varianteEliminada = Variante.Crear(restauranteA, pozole.Id, new DatosVariante("Grande", 120m, null), Ahora);
            varianteEliminada.Eliminar(Ahora);
            siembra.Variantes.Add(Variante.Crear(restauranteA, tacos.Id, new DatosVariante("Regular", 10m, null), Ahora));
            siembra.Variantes.AddRange(variantePozole, varianteEliminada);

            var grupoVivo = GrupoModificadores.Crear(restauranteA, new DatosGrupoModificadores("Salsas", 0, 2), Ahora);
            siembra.GruposModificadores.Add(grupoVivo);
            siembra.OpcionesModificador.Add(
                OpcionModificador.Crear(restauranteA, grupoVivo.Id, new DatosOpcionModificador("Verde", 0m, 1), Ahora));
            siembra.GruposVariante.Add(GrupoVariante.Crear(restauranteA, grupoVivo.Id, varianteEliminada.Id, Ahora));

            var grupoEliminado = GrupoModificadores.Crear(restauranteA, new DatosGrupoModificadores("Extras", 0, 2), Ahora);
            grupoEliminado.Eliminar(Ahora);
            siembra.GruposModificadores.Add(grupoEliminado);
            siembra.OpcionesModificador.Add(
                OpcionModificador.Crear(restauranteA, grupoEliminado.Id, new DatosOpcionModificador("Queso", 5m, 1), Ahora));
            siembra.GruposPlatillo.Add(GrupoPlatillo.Crear(restauranteA, grupoEliminado.Id, tacos.Id, Ahora));
            await siembra.SaveChangesAsync();
        }

        await using (var siembra = PostgresFixture.CrearContexto(cadena, restauranteB, sucursalB))
        {
            // B: categoría, platillo, variante, grupo completo vinculado y una marca de agotado.
            var categoriaB = Categoria.Crear(restauranteB, new DatosCategoria("Antojitos B", null, 1), Ahora);
            siembra.Categorias.Add(categoriaB);
            var platilloB = Platillo.Crear(restauranteB, categoriaB.Id, new DatosPlatillo("Enchiladas B", null, null, 1, []), Ahora);
            siembra.Platillos.Add(platilloB);
            var varianteB = Variante.Crear(restauranteB, platilloB.Id, new DatosVariante("Regular", 77m, null), Ahora);
            siembra.Variantes.Add(varianteB);
            var grupoB = GrupoModificadores.Crear(restauranteB, new DatosGrupoModificadores("Extras B", 0, 2), Ahora);
            siembra.GruposModificadores.Add(grupoB);
            siembra.OpcionesModificador.Add(
                OpcionModificador.Crear(restauranteB, grupoB.Id, new DatosOpcionModificador("Crema", 3m, 1), Ahora));
            siembra.GruposPlatillo.Add(GrupoPlatillo.Crear(restauranteB, grupoB.Id, platilloB.Id, Ahora));
            siembra.GruposVariante.Add(GrupoVariante.Crear(restauranteB, grupoB.Id, varianteB.Id, Ahora));
            var usuarioB = Usuario.Crear(restauranteB, "cocina-b", "h", Rol.Cocinero, [sucursalB], Ahora);
            siembra.Usuarios.Add(usuarioB);
            siembra.VariantesAgotadas.Add(VarianteAgotada.Crear(restauranteB, sucursalB, varianteB.Id, usuarioB.Id, Ahora));
            await siembra.SaveChangesAsync();
        }

        await using var ctx = PostgresFixture.CrearContexto(cadena, restauranteA, sucursalA);
        var handler = new ObtenerMenuPublicoHandler(
            new DisponibilidadRepository(ctx, new ContextoRestauranteFijo(restauranteA)),
            new GrupoModificadoresRepository(ctx),
            new SucursalRepository(ctx),
            new ContextoSucursalFijo(sucursalA));

        var menu = await handler.Handle(new ObtenerMenuPublicoQuery(), CancellationToken.None);

        var categoria = Assert.Single(menu.Categorias);
        Assert.Equal("Antojitos A", categoria.Nombre);
        Assert.Equal(["Tacos", "Pozole"], categoria.Platillos.Select(p => p.Nombre).ToArray());
        // El grupo eliminado y la variante eliminada con grupo no vuelven configurable a ningún platillo de A.
        Assert.All(categoria.Platillos, p => Assert.Equal("simple", p.Tipo));
        Assert.Equal(10m, categoria.Platillos[0].Precio);
        Assert.Equal(95m, categoria.Platillos[1].Precio);
    }

    [Fact(DisplayName = "012/RNF-04: el menú público se arma con un número fijo de consultas")]
    public async Task El_menu_se_arma_con_un_numero_fijo_de_consultas()
    {
        var (conUno, menuUno) = await ComandosDelMenuAsync(1);
        var (conDiez, menuDiez) = await ComandosDelMenuAsync(10);

        Assert.Single(menuUno.Categorias[0].Platillos);
        Assert.Equal(10, menuDiez.Categorias[0].Platillos.Count);
        Assert.True(conUno > 0);
        Assert.Equal(conUno, conDiez);
    }
}
