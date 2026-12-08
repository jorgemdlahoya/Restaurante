using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PedidosWeb : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "pedidos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    fecha_local = table.Column<DateOnly>(type: "date", nullable: false),
                    canal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    nombre_cliente = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    telefono_cliente = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    total = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    clave_idempotencia = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pedidos", x => x.id);
                    table.ForeignKey(
                        name: "FK_pedidos_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pedidos_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "secuencias_pedido",
                columns: table => new
                {
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha_local = table.Column<DateOnly>(type: "date", nullable: false),
                    ultimo_numero = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_secuencias_pedido", x => new { x.sucursal_id, x.fecha_local });
                    table.ForeignKey(
                        name: "FK_secuencias_pedido_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "consentimientos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pedido_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefono = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    version_aviso = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    canal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    aceptado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_consentimientos", x => x.id);
                    table.ForeignKey(
                        name: "FK_consentimientos_pedidos_pedido_id",
                        column: x => x.pedido_id,
                        principalTable: "pedidos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_consentimientos_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_consentimientos_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lineas_pedido",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    platillo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre_platillo = table.Column<string>(type: "text", nullable: false),
                    nombre_variante = table.Column<string>(type: "text", nullable: false),
                    precio_unitario = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    cantidad = table.Column<int>(type: "integer", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    pedido_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lineas_pedido", x => x.id);
                    table.CheckConstraint("ck_lineas_pedido_cantidad", "cantidad between 1 and 99");
                    table.ForeignKey(
                        name: "FK_lineas_pedido_pedidos_pedido_id",
                        column: x => x.pedido_id,
                        principalTable: "pedidos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "opciones_linea_pedido",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    opcion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre_grupo = table.Column<string>(type: "text", nullable: false),
                    nombre_opcion = table.Column<string>(type: "text", nullable: false),
                    precio_extra = table.Column<decimal>(type: "numeric(10,2)", nullable: false),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opciones_linea_pedido", x => x.id);
                    table.ForeignKey(
                        name: "FK_opciones_linea_pedido_lineas_pedido_linea_id",
                        column: x => x.linea_id,
                        principalTable: "lineas_pedido",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_consentimientos_pedido",
                table: "consentimientos",
                column: "pedido_id");

            migrationBuilder.CreateIndex(
                name: "IX_consentimientos_restaurante_id",
                table: "consentimientos",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "IX_consentimientos_sucursal_id",
                table: "consentimientos",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "IX_lineas_pedido_pedido_id",
                table: "lineas_pedido",
                column: "pedido_id");

            migrationBuilder.CreateIndex(
                name: "IX_opciones_linea_pedido_linea_id",
                table: "opciones_linea_pedido",
                column: "linea_id");

            migrationBuilder.CreateIndex(
                name: "IX_pedidos_restaurante_id",
                table: "pedidos",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "ix_pedidos_sucursal_clave",
                table: "pedidos",
                columns: new[] { "sucursal_id", "clave_idempotencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pedidos_sucursal_fecha_numero",
                table: "pedidos",
                columns: new[] { "sucursal_id", "fecha_local", "numero" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "consentimientos");

            migrationBuilder.DropTable(
                name: "opciones_linea_pedido");

            migrationBuilder.DropTable(
                name: "secuencias_pedido");

            migrationBuilder.DropTable(
                name: "lineas_pedido");

            migrationBuilder.DropTable(
                name: "pedidos");
        }
    }
}
