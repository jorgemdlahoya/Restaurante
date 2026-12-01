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
