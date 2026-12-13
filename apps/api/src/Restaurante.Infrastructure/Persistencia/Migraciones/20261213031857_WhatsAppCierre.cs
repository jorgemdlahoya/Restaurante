using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class WhatsAppCierre : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_pedidos_restaurante_id",
                table: "pedidos");

            migrationBuilder.AddColumn<decimal>(
                name: "precio_mostrado",
                table: "lineas_carrito_whatsapp",
                type: "numeric(10,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nombre_cliente",
                table: "carritos_whatsapp",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "paso_cierre",
                table: "carritos_whatsapp",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<int>(
                name: "version_resumen",
                table: "carritos_whatsapp",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_pedidos_restaurante_telefono_creado",
                table: "pedidos",
                columns: new[] { "restaurante_id", "telefono_cliente", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "ix_pedidos_sucursal_telefono_canal_creado",
                table: "pedidos",
                columns: new[] { "sucursal_id", "telefono_cliente", "canal", "creado_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_pedidos_restaurante_telefono_creado",
                table: "pedidos");

            migrationBuilder.DropIndex(
                name: "ix_pedidos_sucursal_telefono_canal_creado",
                table: "pedidos");

            migrationBuilder.DropColumn(
                name: "precio_mostrado",
                table: "lineas_carrito_whatsapp");

            migrationBuilder.DropColumn(
                name: "nombre_cliente",
                table: "carritos_whatsapp");

            migrationBuilder.DropColumn(
                name: "paso_cierre",
                table: "carritos_whatsapp");

            migrationBuilder.DropColumn(
                name: "version_resumen",
                table: "carritos_whatsapp");

            migrationBuilder.CreateIndex(
                name: "IX_pedidos_restaurante_id",
                table: "pedidos",
                column: "restaurante_id");
        }
    }
}
