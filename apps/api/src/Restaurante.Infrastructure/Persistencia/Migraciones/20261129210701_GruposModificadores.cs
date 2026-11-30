using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class GruposModificadores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "grupos_modificadores",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    nombre_normalizado = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    minimo = table.Column<int>(type: "integer", nullable: false),
                    maximo = table.Column<int>(type: "integer", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    eliminada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grupos_modificadores", x => x.id);
                    table.CheckConstraint("ck_grupos_modificadores_regla", "minimo >= 0 and maximo between 1 and 10 and minimo <= maximo");
                    table.ForeignKey(
                        name: "FK_grupos_modificadores_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "grupos_platillo",
                columns: table => new
                {
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    platillo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vinculado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_grupos_platillo", x => new { x.grupo_id, x.platillo_id });
                    table.ForeignKey(
                        name: "FK_grupos_platillo_grupos_modificadores_grupo_id",
                        column: x => x.grupo_id,
                        principalTable: "grupos_modificadores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_grupos_platillo_platillos_platillo_id",
                        column: x => x.platillo_id,
                        principalTable: "platillos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_grupos_platillo_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "grupos_variante",
                columns: table => new
                {
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vinculado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_grupos_variante", x => new { x.grupo_id, x.variante_id });
                    table.ForeignKey(
                        name: "FK_grupos_variante_grupos_modificadores_grupo_id",
                        column: x => x.grupo_id,
                        principalTable: "grupos_modificadores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_grupos_variante_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_grupos_variante_variantes_variante_id",
                        column: x => x.variante_id,
                        principalTable: "variantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_grupos_modificadores_restaurante_nombre",
                table: "grupos_modificadores",
                columns: new[] { "restaurante_id", "nombre_normalizado" },
                unique: true,
                filter: "eliminada_en IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_grupos_platillo_platillo",
                table: "grupos_platillo",
                columns: new[] { "platillo_id", "vinculado_en" });

            migrationBuilder.CreateIndex(
                name: "IX_grupos_platillo_restaurante_id",
                table: "grupos_platillo",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "IX_grupos_variante_restaurante_id",
                table: "grupos_variante",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "ix_grupos_variante_variante",
                table: "grupos_variante",
                columns: new[] { "variante_id", "vinculado_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "grupos_platillo");

            migrationBuilder.DropTable(
                name: "grupos_variante");

            migrationBuilder.DropTable(
                name: "grupos_modificadores");
        }
    }
}
