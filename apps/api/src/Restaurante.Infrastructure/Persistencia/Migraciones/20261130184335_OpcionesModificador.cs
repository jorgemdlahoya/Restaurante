using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class OpcionesModificador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "opciones_modificador",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    nombre_normalizado = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    precio_extra = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    eliminada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opciones_modificador", x => x.id);
                    table.CheckConstraint("ck_opciones_modificador_orden", "orden >= 1");
                    table.CheckConstraint("ck_opciones_modificador_precio_extra", "precio_extra >= 0 and precio_extra <= 99999.99");
                    table.ForeignKey(
                        name: "FK_opciones_modificador_grupos_modificadores_grupo_id",
                        column: x => x.grupo_id,
                        principalTable: "grupos_modificadores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opciones_modificador_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_opciones_modificador_grupo_nombre",
                table: "opciones_modificador",
                columns: new[] { "grupo_id", "nombre_normalizado" },
                unique: true,
                filter: "eliminada_en IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_opciones_modificador_grupo_orden_nombre",
                table: "opciones_modificador",
                columns: new[] { "grupo_id", "orden", "nombre" });

            migrationBuilder.CreateIndex(
                name: "IX_opciones_modificador_restaurante_id",
                table: "opciones_modificador",
                column: "restaurante_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "opciones_modificador");
        }
    }
}
