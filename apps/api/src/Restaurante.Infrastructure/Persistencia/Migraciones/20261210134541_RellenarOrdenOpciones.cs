using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RellenarOrdenOpciones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Las opciones guardadas antes de la columna `orden` quedaron todas en 0. Se numeran por línea (desde 0)
            // según su id, el único criterio estable disponible; sólo se tocan las líneas sin ningún orden asignado.
            migrationBuilder.Sql(
                """
                UPDATE opciones_linea_pedido AS o
                SET orden = n.orden
                FROM (
                    SELECT id, ROW_NUMBER() OVER (PARTITION BY linea_id ORDER BY id) - 1 AS orden
                    FROM opciones_linea_pedido
                    WHERE linea_id IN (
                        SELECT linea_id FROM opciones_linea_pedido GROUP BY linea_id HAVING MAX(orden) = 0)
                ) AS n
                WHERE o.id = n.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Datos de relleno: no hay nada que revertir (la columna la quita la migración anterior).
        }
    }
}
