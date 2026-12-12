using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurante.Infrastructure.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class WhatsAppEntrante : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bajas_avisos_whatsapp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefono = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    dada_de_baja_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bajas_avisos_whatsapp", x => x.id);
                    table.ForeignKey(
                        name: "FK_bajas_avisos_whatsapp_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bajas_avisos_whatsapp_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "conversaciones_whatsapp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefono = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    categoria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ultima_actividad = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    terminada = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_conversaciones_whatsapp", x => x.id);
                    table.ForeignKey(
                        name: "FK_conversaciones_whatsapp_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_conversaciones_whatsapp_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mensajes_entrantes_whatsapp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    id_whatsapp = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    telefono = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    fecha_envio = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recibido_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    texto = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: true),
                    id_respuesta = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    procesado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mensajes_entrantes_whatsapp", x => x.id);
                    table.ForeignKey(
                        name: "FK_mensajes_entrantes_whatsapp_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mensajes_entrantes_whatsapp_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mensajes_salientes_whatsapp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    restaurante_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sucursal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    telefono = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    contenido = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mensajes_salientes_whatsapp", x => x.id);
                    table.ForeignKey(
                        name: "FK_mensajes_salientes_whatsapp_restaurantes_restaurante_id",
                        column: x => x.restaurante_id,
                        principalTable: "restaurantes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mensajes_salientes_whatsapp_sucursales_sucursal_id",
                        column: x => x.sucursal_id,
                        principalTable: "sucursales",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bajas_avisos_whatsapp_restaurante_id",
                table: "bajas_avisos_whatsapp",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "ix_bajas_avisos_whatsapp_sucursal_telefono",
                table: "bajas_avisos_whatsapp",
                columns: new[] { "sucursal_id", "telefono" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_conversaciones_whatsapp_restaurante_id",
                table: "conversaciones_whatsapp",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "ix_conversaciones_whatsapp_sucursal_telefono",
                table: "conversaciones_whatsapp",
                columns: new[] { "sucursal_id", "telefono" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mensajes_entrantes_whatsapp_estado",
                table: "mensajes_entrantes_whatsapp",
                columns: new[] { "estado", "sucursal_id", "telefono", "fecha_envio" });

            migrationBuilder.CreateIndex(
                name: "ix_mensajes_entrantes_whatsapp_id_whatsapp",
                table: "mensajes_entrantes_whatsapp",
                column: "id_whatsapp",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mensajes_entrantes_whatsapp_restaurante_id",
                table: "mensajes_entrantes_whatsapp",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "IX_mensajes_entrantes_whatsapp_sucursal_id",
                table: "mensajes_entrantes_whatsapp",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_mensajes_salientes_whatsapp_creado_en",
                table: "mensajes_salientes_whatsapp",
                column: "creado_en");

            migrationBuilder.CreateIndex(
                name: "IX_mensajes_salientes_whatsapp_restaurante_id",
                table: "mensajes_salientes_whatsapp",
                column: "restaurante_id");

            migrationBuilder.CreateIndex(
                name: "IX_mensajes_salientes_whatsapp_sucursal_id",
                table: "mensajes_salientes_whatsapp",
                column: "sucursal_id");

            migrationBuilder.CreateIndex(
                name: "ix_mensajes_salientes_whatsapp_telefono",
                table: "mensajes_salientes_whatsapp",
                columns: new[] { "telefono", "creado_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bajas_avisos_whatsapp");

            migrationBuilder.DropTable(
                name: "conversaciones_whatsapp");

            migrationBuilder.DropTable(
                name: "mensajes_entrantes_whatsapp");

            migrationBuilder.DropTable(
                name: "mensajes_salientes_whatsapp");
        }
    }
}
