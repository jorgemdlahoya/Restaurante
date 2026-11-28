using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Variantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "variantes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    platillo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    nombre_normalizado = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    precio = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    sku = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    sku_normalizado = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    eliminada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_variantes", x => x.id);
                    table.CheckConstraint("ck_variantes_precio", "precio >= 0 and precio <= 99999.99");
                    table.ForeignKey(
                        name: "FK_variantes_platillos_platillo_id",
                        column: x => x.platillo_id,
                        principalTable: "platillos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_variantes_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_variantes_platillo_nombre",
                table: "variantes",
                columns: new[] { "platillo_id", "nombre_normalizado" },
                unique: true,
                filter: "eliminada_en IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_variantes_platillo_precio_nombre",
                table: "variantes",
                columns: new[] { "platillo_id", "precio", "nombre" });

            migrationBuilder.CreateIndex(
                name: "ix_variantes_restaurante_sku",
                table: "variantes",
                columns: new[] { "restaurante_id", "sku_normalizado" },
                unique: true,
                filter: "eliminada_en IS NULL AND sku IS NOT NULL");

            // 007/RF-01: cada platillo existente no eliminado recibe una variante "Regular" inactiva a 0.00.
            migrationBuilder.Sql(
                "insert into variantes (id, restaurante_id, platillo_id, nombre, nombre_normalizado, precio, sku, sku_normalizado, activa, creada_en, eliminada_en) " +
                "select gen_random_uuid(), p.restaurante_id, p.id, 'Regular', 'regular', 0.00, null, null, false, now(), null " +
                "from platillos p where p.eliminada_en is null");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "variantes");
        }
    }
}
