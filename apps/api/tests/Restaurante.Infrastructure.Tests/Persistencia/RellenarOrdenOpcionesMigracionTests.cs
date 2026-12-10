using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Restaurante.Infrastructure.Tests.Persistencia;

[Trait("Category", "Integracion")]
[Collection(PostgresCollection.Nombre)]
public sealed class RellenarOrdenOpcionesMigracionTests(PostgresFixture postgres)
{
    private const string MigracionAnterior = "20261210074023_OrdenOpcionLineaPedido";

    [Fact(DisplayName = "017/RF-01: la migración numera por línea las opciones previas con orden 0 y respeta las ya ordenadas")]
    public async Task Rellena_el_orden_de_las_opciones_existentes()
    {
        var cadena = new NpgsqlConnectionStringBuilder(await postgres.CrearBaseAsync()) { Pooling = false }.ConnectionString;
        await using (var ctx = PostgresFixture.CrearContexto(cadena))
            await ctx.GetService<IMigrator>().MigrateAsync(MigracionAnterior);

        var lineaVieja = Guid.NewGuid();
        var lineaNueva = Guid.NewGuid();
        var viejas = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var nuevas = new[] { Guid.NewGuid(), Guid.NewGuid() };
        await using (var conexion = new NpgsqlConnection(cadena))
        {
            await conexion.OpenAsync();
            // Sólo se prueban las opciones: se omiten las claves foráneas hacia líneas y pedidos.
            await Ejecutar(conexion, "SET session_replication_role = replica");
            foreach (var id in viejas) await Insertar(conexion, id, lineaVieja, 0);
            await Insertar(conexion, nuevas[0], lineaNueva, 1);
            await Insertar(conexion, nuevas[1], lineaNueva, 0);
        }

        await using (var ctx = PostgresFixture.CrearContexto(cadena))
            await ctx.GetService<IMigrator>().MigrateAsync();

        await using var lectura = new NpgsqlConnection(cadena);
        await lectura.OpenAsync();
        var ordenViejas = await Ordenes(lectura, lineaVieja);
        Assert.Equal(new[] { 0, 1, 2 }, ordenViejas.Select(o => o.Orden).ToArray());
        Assert.Equal(viejas.OrderBy(i => i).ToArray(), ordenViejas.Select(o => o.Id).ToArray());
        // Una línea que ya tiene algún orden asignado no se toca.
        var ordenNuevas = (await Ordenes(lectura, lineaNueva)).ToDictionary(o => o.Id, o => o.Orden);
        Assert.Equal(1, ordenNuevas[nuevas[0]]);
        Assert.Equal(0, ordenNuevas[nuevas[1]]);
    }

    private static async Task Ejecutar(NpgsqlConnection conexion, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conexion);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task Insertar(NpgsqlConnection conexion, Guid id, Guid lineaId, int orden)
    {
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO opciones_linea_pedido (id, opcion_id, nombre_grupo, nombre_opcion, precio_extra, linea_id, orden) " +
            "VALUES (@id, @op, 'Grupo', 'Opción', 0, @linea, @orden)", conexion);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("op", Guid.NewGuid());
        cmd.Parameters.AddWithValue("linea", lineaId);
        cmd.Parameters.AddWithValue("orden", orden);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<List<(Guid Id, int Orden)>> Ordenes(NpgsqlConnection conexion, Guid lineaId)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT id, orden FROM opciones_linea_pedido WHERE linea_id = @l ORDER BY orden, id", conexion);
        cmd.Parameters.AddWithValue("l", lineaId);
        var lista = new List<(Guid, int)>();
        await using var lector = await cmd.ExecuteReaderAsync();
        while (await lector.ReadAsync()) lista.Add((lector.GetGuid(0), lector.GetInt32(1)));
        return lista;
    }
}
