using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class WhatsAppCarrito : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "variante_en_espera",
                table: "conversaciones_whatsapp",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "carritos_whatsapp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefono = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    ultimo_cambio = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ultimo_mensaje_aplicado = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_carritos_whatsapp", x => x.id);
                    table.ForeignKey(
                        name: "FK_carritos_whatsapp_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_carritos_whatsapp_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lineas_carrito_whatsapp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carrito_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<int>(type: "integer", nullable: false),
                    opcion_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false, defaultValueSql: "'{}'"),
                    orden = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lineas_carrito_whatsapp", x => x.id);
                    table.CheckConstraint("ck_lineas_carrito_whatsapp_cantidad", "cantidad between 1 and 99");
                    table.ForeignKey(
                        name: "FK_lineas_carrito_whatsapp_carritos_whatsapp_carrito_id",
                        column: x => x.carrito_id,
                        principalTable: "carritos_whatsapp",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_carritos_whatsapp_restaurante_id",
                table: "carritos_whatsapp",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "ix_carritos_whatsapp_sucursal_telefono",
                table: "carritos_whatsapp",
                columns: new[] { "sucursal_id", "telefono" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_carritos_whatsapp_ultimo_cambio",
                table: "carritos_whatsapp",
                column: "ultimo_cambio");

            migrationBuilder.CreateIndex(
                name: "IX_lineas_carrito_whatsapp_carrito_id",
                table: "lineas_carrito_whatsapp",
                column: "carrito_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lineas_carrito_whatsapp");

            migrationBuilder.DropTable(
                name: "carritos_whatsapp");

            migrationBuilder.DropColumn(
                name: "variante_en_espera",
                table: "conversaciones_whatsapp");
        }
    }
}
