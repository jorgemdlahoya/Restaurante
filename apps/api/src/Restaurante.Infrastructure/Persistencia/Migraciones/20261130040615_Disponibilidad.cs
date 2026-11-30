using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Disponibilidad : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "platillos_agotados",
                columns: table => new
                {
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    platillo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marcado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    marcado_por = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platillos_agotados", x => new { x.sucursal_id, x.platillo_id });
                    table.ForeignKey(
                        name: "FK_platillos_agotados_platillos_platillo_id",
                        column: x => x.platillo_id,
                        principalTable: "platillos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_platillos_agotados_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_platillos_agotados_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_platillos_agotados_usuarios_marcado_por",
                        column: x => x.marcado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "variantes_agotadas",
                columns: table => new
                {
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marcado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    marcado_por = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_variantes_agotadas", x => new { x.sucursal_id, x.variante_id });
                    table.ForeignKey(
                        name: "FK_variantes_agotadas_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_variantes_agotadas_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_variantes_agotadas_usuarios_marcado_por",
                        column: x => x.marcado_por,
                        principalTable: "usuarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_variantes_agotadas_variantes_variante_id",
                        column: x => x.variante_id,
                        principalTable: "variantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_platillos_agotados_marcado_por",
                table: "platillos_agotados",
                column: "marcado_por");

            migrationBuilder.CreateIndex(
                name: "ix_platillos_agotados_platillo",
                table: "platillos_agotados",
                column: "platillo_id");

            migrationBuilder.CreateIndex(
                name: "IX_platillos_agotados_restaurante_id",
                table: "platillos_agotados",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "IX_variantes_agotadas_marcado_por",
                table: "variantes_agotadas",
                column: "marcado_por");

            migrationBuilder.CreateIndex(
                name: "IX_variantes_agotadas_restaurante_id",
                table: "variantes_agotadas",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "ix_variantes_agotadas_variante",
                table: "variantes_agotadas",
                column: "variante_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "platillos_agotados");

            migrationBuilder.DropTable(
                name: "variantes_agotadas");
        }
    }
}
