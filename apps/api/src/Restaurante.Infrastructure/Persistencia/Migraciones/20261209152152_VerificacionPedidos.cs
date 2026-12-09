using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class VerificacionPedidos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "pedidos",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateTable(
                name: "envios_codigo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pedido_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefono = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    enviado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    exito = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_envios_codigo", x => x.id);
                    table.ForeignKey(
                        name: "FK_envios_codigo_pedidos_pedido_id",
                        column: x => x.pedido_id,
                        principalTable: "pedidos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_envios_codigo_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_envios_codigo_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "verificaciones_pedido",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pedido_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hash_codigo = table.Column<byte[]>(type: "bytea", nullable: false),
                    sal = table.Column<byte[]>(type: "bytea", nullable: false),
                    generado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    vence_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    intentos_restantes = table.Column<int>(type: "integer", nullable: false),
                    reenvios_restantes = table.Column<int>(type: "integer", nullable: false),
                    ultimo_envio_fallido = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_verificaciones_pedido", x => x.id);
                    table.ForeignKey(
                        name: "FK_verificaciones_pedido_pedidos_pedido_id",
                        column: x => x.pedido_id,
                        principalTable: "pedidos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_verificaciones_pedido_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_verificaciones_pedido_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_envios_codigo_pedido_id",
                table: "envios_codigo",
                column: "pedido_id");

            migrationBuilder.CreateIndex(
                name: "ix_envios_codigo_restaurante_telefono_enviado",
                table: "envios_codigo",
                columns: new[] { "restaurante_id", "telefono", "enviado_en" });

            migrationBuilder.CreateIndex(
                name: "IX_envios_codigo_sucursal_id",
                table: "envios_codigo",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_verificaciones_pedido_pedido",
                table: "verificaciones_pedido",
                column: "pedido_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_verificaciones_pedido_restaurante_id",
                table: "verificaciones_pedido",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "IX_verificaciones_pedido_sucursal_id",
                table: "verificaciones_pedido",
                column: "sucursal_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "envios_codigo");

            migrationBuilder.DropTable(
                name: "verificaciones_pedido");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "pedidos");
        }
    }
}
