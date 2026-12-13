using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AnadirHackatonesEquipos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Hackatones",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventoId = table.Column<int>(type: "int", nullable: false),
                    OrganizadorId = table.Column<int>(type: "int", nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    MinMiembrosEquipo = table.Column<int>(type: "int", nullable: false),
                    MaxMiembrosEquipo = table.Column<int>(type: "int", nullable: false),
                    AforoTotalParticipantes = table.Column<int>(type: "int", nullable: true),
                    FechaLimiteInscripcion = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Estado = table.Column<byte>(type: "tinyint", nullable: false),
                    Resultados = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Hackatones", x => x.Id);
                    table.CheckConstraint("CK_Hackatones_Aforo", "[AforoTotalParticipantes] IS NULL OR [AforoTotalParticipantes] > 0");
                    table.CheckConstraint("CK_Hackatones_Estado", "[Estado] BETWEEN 0 AND 3");
                    table.CheckConstraint("CK_Hackatones_MiembrosEquipo", "[MaxMiembrosEquipo] > 0 AND [MinMiembrosEquipo] > 0 AND [MinMiembrosEquipo] <= [MaxMiembrosEquipo]");
                    table.ForeignKey(
                        name: "FK_Hackatones_Eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "Eventos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Hackatones_UsuariosPrueba_OrganizadorId",
                        column: x => x.OrganizadorId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Equipos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HackatonId = table.Column<int>(type: "int", nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Descripcion = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CapacidadMaxima = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<byte>(type: "tinyint", nullable: false),
                    RepositorioUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DemoUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipos", x => x.Id);
                    table.CheckConstraint("CK_Equipos_Capacidad", "[CapacidadMaxima] > 0");
                    table.CheckConstraint("CK_Equipos_Estado", "[Estado] BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_Equipos_Hackatones_HackatonId",
                        column: x => x.HackatonId,
                        principalTable: "Hackatones",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EquipoHabilidades",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EquipoId = table.Column<int>(type: "int", nullable: false),
                    Habilidad = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipoHabilidades", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipoHabilidades_Equipos_EquipoId",
                        column: x => x.EquipoId,
                        principalTable: "Equipos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MiembrosEquipo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EquipoId = table.Column<int>(type: "int", nullable: false),
                    HackatonId = table.Column<int>(type: "int", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    Rol = table.Column<byte>(type: "tinyint", nullable: false),
                    Estado = table.Column<byte>(type: "tinyint", nullable: false),
                    FechaAlta = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MiembrosEquipo", x => x.Id);
                    table.CheckConstraint("CK_MiembrosEquipo_Estado", "[Estado] BETWEEN 0 AND 1");
                    table.CheckConstraint("CK_MiembrosEquipo_Rol", "[Rol] BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_MiembrosEquipo_Equipos_EquipoId",
                        column: x => x.EquipoId,
                        principalTable: "Equipos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MiembrosEquipo_Hackatones_HackatonId",
                        column: x => x.HackatonId,
                        principalTable: "Hackatones",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MiembrosEquipo_UsuariosPrueba_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ResultadosHackaton",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HackatonId = table.Column<int>(type: "int", nullable: false),
                    EquipoId = table.Column<int>(type: "int", nullable: false),
                    Posicion = table.Column<int>(type: "int", nullable: false),
                    Puntuacion = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: true),
                    Mencion = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResultadosHackaton", x => x.Id);
                    table.CheckConstraint("CK_ResultadosHackaton_Posicion", "[Posicion] > 0");
                    table.ForeignKey(
                        name: "FK_ResultadosHackaton_Equipos_EquipoId",
                        column: x => x.EquipoId,
                        principalTable: "Equipos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ResultadosHackaton_Hackatones_HackatonId",
                        column: x => x.HackatonId,
                        principalTable: "Hackatones",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SolicitudesEquipo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EquipoId = table.Column<int>(type: "int", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    Estado = table.Column<byte>(type: "tinyint", nullable: false),
                    CreadaEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "SYSDATETIMEOFFSET()"),
                    ResueltaEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SolicitudesEquipo", x => x.Id);
                    table.CheckConstraint("CK_SolicitudesEquipo_Estado", "[Estado] BETWEEN 0 AND 4");
                    table.ForeignKey(
                        name: "FK_SolicitudesEquipo_Equipos_EquipoId",
                        column: x => x.EquipoId,
                        principalTable: "Equipos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SolicitudesEquipo_UsuariosPrueba_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AvisosEquipo",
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
                    table.PrimaryKey("PK_AvisosEquipo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AvisosEquipo_SolicitudesEquipo_SolicitudId",
                        column: x => x.SolicitudId,
                        principalTable: "SolicitudesEquipo",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AvisosEquipo_UsuariosPrueba_DestinatarioId",
                        column: x => x.DestinatarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AvisosEquipo_DestinatarioId",
                table: "AvisosEquipo",
                column: "DestinatarioId");

            migrationBuilder.CreateIndex(
                name: "IX_AvisosEquipo_SolicitudId_DestinatarioId",
                table: "AvisosEquipo",
                columns: new[] { "SolicitudId", "DestinatarioId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipoHabilidades_EquipoId_Habilidad",
                table: "EquipoHabilidades",
                columns: new[] { "EquipoId", "Habilidad" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Equipos_HackatonId_Nombre",
                table: "Equipos",
                columns: new[] { "HackatonId", "Nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Hackatones_EventoId",
                table: "Hackatones",
                column: "EventoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Hackatones_OrganizadorId",
                table: "Hackatones",
                column: "OrganizadorId");

            migrationBuilder.CreateIndex(
                name: "IX_MiembrosEquipo_EquipoId",
                table: "MiembrosEquipo",
                column: "EquipoId");

            migrationBuilder.CreateIndex(
                name: "IX_MiembrosEquipo_HackatonId_UsuarioId",
                table: "MiembrosEquipo",
                columns: new[] { "HackatonId", "UsuarioId" },
                unique: true,
                filter: "[Estado] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_MiembrosEquipo_UsuarioId",
                table: "MiembrosEquipo",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_ResultadosHackaton_EquipoId",
                table: "ResultadosHackaton",
                column: "EquipoId");

            migrationBuilder.CreateIndex(
                name: "IX_ResultadosHackaton_HackatonId_Posicion",
                table: "ResultadosHackaton",
                columns: new[] { "HackatonId", "Posicion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SolicitudesEquipo_EquipoId_UsuarioId",
                table: "SolicitudesEquipo",
                columns: new[] { "EquipoId", "UsuarioId" },
                unique: true,
                filter: "[Estado] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_SolicitudesEquipo_UsuarioId",
                table: "SolicitudesEquipo",
                column: "UsuarioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AvisosEquipo");

            migrationBuilder.DropTable(
                name: "EquipoHabilidades");

            migrationBuilder.DropTable(
                name: "MiembrosEquipo");

            migrationBuilder.DropTable(
                name: "ResultadosHackaton");

            migrationBuilder.DropTable(
                name: "SolicitudesEquipo");

            migrationBuilder.DropTable(
                name: "Equipos");

            migrationBuilder.DropTable(
                name: "Hackatones");
        }
    }
}
