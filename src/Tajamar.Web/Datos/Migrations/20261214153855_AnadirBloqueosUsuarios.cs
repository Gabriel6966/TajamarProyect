using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AnadirBloqueosUsuarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BloqueosUsuarios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BloqueadorId = table.Column<int>(type: "int", nullable: false),
                    BloqueadoId = table.Column<int>(type: "int", nullable: false),
                    CreadoEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BloqueosUsuarios", x => x.Id);
                    table.CheckConstraint("CK_BloqueosUsuarios_UsuariosDistintos", "[BloqueadorId] <> [BloqueadoId]");
                    table.ForeignKey(
                        name: "FK_BloqueosUsuarios_UsuariosPrueba_BloqueadoId",
                        column: x => x.BloqueadoId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_BloqueosUsuarios_UsuariosPrueba_BloqueadorId",
                        column: x => x.BloqueadorId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ConversacionesOcultas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    ConversacionId = table.Column<int>(type: "int", nullable: false),
                    CreadaEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConversacionesOcultas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConversacionesOcultas_Conversaciones_ConversacionId",
                        column: x => x.ConversacionId,
                        principalTable: "Conversaciones",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ConversacionesOcultas_UsuariosPrueba_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ConsentimientosBloqueoTrayecto",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BloqueoId = table.Column<int>(type: "int", nullable: false),
                    TrayectoId = table.Column<int>(type: "int", nullable: false),
                    ConcedidoEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsentimientosBloqueoTrayecto", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsentimientosBloqueoTrayecto_BloqueosUsuarios_BloqueoId",
                        column: x => x.BloqueoId,
                        principalTable: "BloqueosUsuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ConsentimientosBloqueoTrayecto_Trayectos_TrayectoId",
                        column: x => x.TrayectoId,
                        principalTable: "Trayectos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_BloqueosUsuarios_BloqueadoId",
                table: "BloqueosUsuarios",
                column: "BloqueadoId");

            migrationBuilder.CreateIndex(
                name: "IX_BloqueosUsuarios_BloqueadorId_BloqueadoId",
                table: "BloqueosUsuarios",
                columns: new[] { "BloqueadorId", "BloqueadoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsentimientosBloqueoTrayecto_BloqueoId_TrayectoId",
                table: "ConsentimientosBloqueoTrayecto",
                columns: new[] { "BloqueoId", "TrayectoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsentimientosBloqueoTrayecto_TrayectoId",
                table: "ConsentimientosBloqueoTrayecto",
                column: "TrayectoId");

            migrationBuilder.CreateIndex(
                name: "IX_ConversacionesOcultas_ConversacionId",
                table: "ConversacionesOcultas",
                column: "ConversacionId");

            migrationBuilder.CreateIndex(
                name: "IX_ConversacionesOcultas_UsuarioId_ConversacionId",
                table: "ConversacionesOcultas",
                columns: new[] { "UsuarioId", "ConversacionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsentimientosBloqueoTrayecto");

            migrationBuilder.DropTable(
                name: "ConversacionesOcultas");

            migrationBuilder.DropTable(
                name: "BloqueosUsuarios");
        }
    }
}
