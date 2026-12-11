using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AgregarColaImpresion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dispositivos_impresion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ancho = table.Column<short>(type: "smallint", nullable: false),
                    estaciones = table.Column<short>(type: "smallint", nullable: false),
                    huella_codigo = table.Column<string>(type: "char(64)", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    eliminada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dispositivos_impresion", x => x.id);
                    table.ForeignKey(
                        name: "FK_dispositivos_impresion_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dispositivos_impresion_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trabajos_impresion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pedido_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_orden = table.Column<int>(type: "integer", nullable: false),
                    estacion = table.Column<short>(type: "smallint", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    dispositivo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reclamado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trabajos_impresion", x => x.id);
                    table.ForeignKey(
                        name: "FK_trabajos_impresion_pedidos_pedido_id",
                        column: x => x.pedido_id,
                        principalTable: "pedidos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trabajos_impresion_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_trabajos_impresion_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dispositivos_impresion_huella_codigo",
                table: "dispositivos_impresion",
                column: "huella_codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dispositivos_impresion_restaurante_id",
                table: "dispositivos_impresion",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "ix_dispositivos_impresion_sucursal",
                table: "dispositivos_impresion",
                columns: new[] { "sucursal_id", "eliminada_en" });

            migrationBuilder.CreateIndex(
                name: "ix_trabajos_impresion_pedido_estacion",
                table: "trabajos_impresion",
                columns: new[] { "pedido_id", "estacion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_trabajos_impresion_restaurante_id",
                table: "trabajos_impresion",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "ix_trabajos_impresion_sucursal_estado",
                table: "trabajos_impresion",
                columns: new[] { "sucursal_id", "estado", "creado_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dispositivos_impresion");

            migrationBuilder.DropTable(
                name: "trabajos_impresion");
        }
    }
}
