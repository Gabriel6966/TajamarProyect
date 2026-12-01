using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Reservas.Migrations
{
    /// <inheritdoc />
    public partial class InicialReservas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UsuariosPrueba",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Activo = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UsuariosPrueba", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Trayectos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConductorId = table.Column<int>(type: "int", nullable: false),
                    Capacidad = table.Column<int>(type: "int", nullable: false),
                    Salida = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Publicado = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Trayectos", x => x.Id);
                    table.CheckConstraint("CK_Trayectos_Capacidad", "[Capacidad] > 0");
                    table.ForeignKey(
                        name: "FK_Trayectos_UsuariosPrueba_ConductorId",
                        column: x => x.ConductorId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Solicitudes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TrayectoId = table.Column<int>(type: "int", nullable: false),
                    ViajeroId = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<byte>(type: "tinyint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Solicitudes", x => x.Id);
                    table.CheckConstraint("CK_Solicitudes_Estado", "[Estado] BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "FK_Solicitudes_Trayectos_TrayectoId",
                        column: x => x.TrayectoId,
                        principalTable: "Trayectos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Solicitudes_UsuariosPrueba_ViajeroId",
                        column: x => x.ViajeroId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AvisosCierre",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SolicitudId = table.Column<int>(type: "int", nullable: false),
                    DestinatarioId = table.Column<int>(type: "int", nullable: false),
                    CreadoEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AvisosCierre", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AvisosCierre_Solicitudes_SolicitudId",
                        column: x => x.SolicitudId,
                        principalTable: "Solicitudes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AvisosCierre_UsuariosPrueba_DestinatarioId",
                        column: x => x.DestinatarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Conversaciones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SolicitudId = table.Column<int>(type: "int", nullable: true),
                    TrayectoId = table.Column<int>(type: "int", nullable: true),
                    EscrituraCerrada = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Conversaciones", x => x.Id);
                    table.CheckConstraint("CK_Conversaciones_Origen", "([SolicitudId] IS NOT NULL AND [TrayectoId] IS NULL) OR ([SolicitudId] IS NULL AND [TrayectoId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Conversaciones_Solicitudes_SolicitudId",
                        column: x => x.SolicitudId,
                        principalTable: "Solicitudes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Conversaciones_Trayectos_TrayectoId",
                        column: x => x.TrayectoId,
                        principalTable: "Trayectos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Mensajes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConversacionId = table.Column<int>(type: "int", nullable: false),
                    AutorId = table.Column<int>(type: "int", nullable: false),
                    Texto = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EnviadoEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Mensajes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Mensajes_Conversaciones_ConversacionId",
                        column: x => x.ConversacionId,
                        principalTable: "Conversaciones",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Mensajes_UsuariosPrueba_AutorId",
                        column: x => x.AutorId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MiembrosConversacion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConversacionId = table.Column<int>(type: "int", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MiembrosConversacion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MiembrosConversacion_Conversaciones_ConversacionId",
                        column: x => x.ConversacionId,
                        principalTable: "Conversaciones",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MiembrosConversacion_UsuariosPrueba_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AvisosCierre_DestinatarioId",
                table: "AvisosCierre",
                column: "DestinatarioId");

            migrationBuilder.CreateIndex(
                name: "IX_AvisosCierre_SolicitudId",
                table: "AvisosCierre",
                column: "SolicitudId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Conversaciones_SolicitudId",
                table: "Conversaciones",
                column: "SolicitudId",
                unique: true,
                filter: "[SolicitudId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Conversaciones_TrayectoId",
                table: "Conversaciones",
                column: "TrayectoId",
                unique: true,
                filter: "[TrayectoId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Mensajes_AutorId",
                table: "Mensajes",
                column: "AutorId");

            migrationBuilder.CreateIndex(
                name: "IX_Mensajes_ConversacionId",
                table: "Mensajes",
                column: "ConversacionId");

            migrationBuilder.CreateIndex(
                name: "IX_MiembrosConversacion_ConversacionId_UsuarioId",
                table: "MiembrosConversacion",
                columns: new[] { "ConversacionId", "UsuarioId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MiembrosConversacion_UsuarioId",
                table: "MiembrosConversacion",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Solicitudes_TrayectoId_ViajeroId",
                table: "Solicitudes",
                columns: new[] { "TrayectoId", "ViajeroId" },
                unique: true,
                filter: "[Estado] IN (0, 1)");

            migrationBuilder.CreateIndex(
                name: "IX_Solicitudes_ViajeroId",
                table: "Solicitudes",
                column: "ViajeroId");

            migrationBuilder.CreateIndex(
                name: "IX_Trayectos_ConductorId",
                table: "Trayectos",
                column: "ConductorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AvisosCierre");

            migrationBuilder.DropTable(
                name: "Mensajes");

            migrationBuilder.DropTable(
                name: "MiembrosConversacion");

            migrationBuilder.DropTable(
                name: "Conversaciones");

            migrationBuilder.DropTable(
                name: "Solicitudes");

            migrationBuilder.DropTable(
                name: "Trayectos");

            migrationBuilder.DropTable(
                name: "UsuariosPrueba");
        }
    }
}
