using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AmpliarModeloCocheCompartido : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AdmiteParadas",
                table: "Trayectos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "Cancelado",
                table: "Trayectos",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "DestinoLatitud",
                table: "Trayectos",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DestinoLongitud",
                table: "Trayectos",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DuracionEstimadaMinutos",
                table: "Trayectos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EventoId",
                table: "Trayectos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OrigenLatitud",
                table: "Trayectos",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OrigenLongitud",
                table: "Trayectos",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrigenZona",
                table: "Trayectos",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RutaGeoJson",
                table: "Trayectos",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "Sentido",
                table: "Trayectos",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.CreateTable(
                name: "Paradas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TrayectoId = table.Column<int>(type: "int", nullable: false),
                    SolicitudId = table.Column<int>(type: "int", nullable: false),
                    Latitud = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    Longitud = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    ZonaAproximada = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Orden = table.Column<int>(type: "int", nullable: true),
                    Estado = table.Column<byte>(type: "tinyint", nullable: false),
                    CreadaEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Paradas", x => x.Id);
                    table.CheckConstraint("CK_Paradas_Estado", "[Estado] BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_Paradas_Solicitudes_SolicitudId",
                        column: x => x.SolicitudId,
                        principalTable: "Solicitudes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Paradas_Trayectos_TrayectoId",
                        column: x => x.TrayectoId,
                        principalTable: "Trayectos",
                        principalColumn: "Id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Trayectos_Sentido",
                table: "Trayectos",
                sql: "[Sentido] BETWEEN 0 AND 2");

            migrationBuilder.CreateIndex(
                name: "IX_Paradas_SolicitudId",
                table: "Paradas",
                column: "SolicitudId");

            migrationBuilder.CreateIndex(
                name: "IX_Paradas_TrayectoId_Estado",
                table: "Paradas",
                columns: new[] { "TrayectoId", "Estado" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Paradas");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Trayectos_Sentido",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "AdmiteParadas",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "Cancelado",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "DestinoLatitud",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "DestinoLongitud",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "DuracionEstimadaMinutos",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "EventoId",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "OrigenLatitud",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "OrigenLongitud",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "OrigenZona",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "RutaGeoJson",
                table: "Trayectos");

            migrationBuilder.DropColumn(
                name: "Sentido",
                table: "Trayectos");
        }
    }
}
