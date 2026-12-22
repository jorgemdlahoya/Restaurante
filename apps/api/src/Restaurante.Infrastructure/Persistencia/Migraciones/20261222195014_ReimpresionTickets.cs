using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ReimpresionTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_trabajos_impresion_pedido_estacion",
                table: "trabajos_impresion");

            migrationBuilder.AddColumn<bool>(
                name: "es_reimpresion",
                table: "trabajos_impresion",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "solicitado_por_usuario_id",
                table: "trabajos_impresion",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_trabajos_impresion_pedido_estacion",
                table: "trabajos_impresion",
                columns: new[] { "pedido_id", "estacion" },
                unique: true,
                filter: "es_reimpresion = false");

            migrationBuilder.CreateIndex(
                name: "ix_trabajos_impresion_pedido_estacion_esperando",
                table: "trabajos_impresion",
                columns: new[] { "pedido_id", "estacion" },
                unique: true,
                filter: "estado IN ('Pendiente', 'Enviado', 'Fallido')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_trabajos_impresion_pedido_estacion",
                table: "trabajos_impresion");

            migrationBuilder.DropIndex(
                name: "ix_trabajos_impresion_pedido_estacion_esperando",
                table: "trabajos_impresion");

            migrationBuilder.DropColumn(
                name: "es_reimpresion",
                table: "trabajos_impresion");

            migrationBuilder.DropColumn(
                name: "solicitado_por_usuario_id",
                table: "trabajos_impresion");

            migrationBuilder.CreateIndex(
                name: "ix_trabajos_impresion_pedido_estacion",
                table: "trabajos_impresion",
                columns: new[] { "pedido_id", "estacion" },
                unique: true);
        }
    }
}
