using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AnadirAvisosIncorporacionTrayecto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AvisosIncorporacionTrayecto",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SolicitudId = table.Column<int>(type: "int", nullable: false),
                    DestinatarioId = table.Column<int>(type: "int", nullable: false),
                    CreadoEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LeidoEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AvisosIncorporacionTrayecto", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AvisosIncorporacionTrayecto_Solicitudes_SolicitudId",
                        column: x => x.SolicitudId,
                        principalTable: "Solicitudes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AvisosIncorporacionTrayecto_UsuariosPrueba_DestinatarioId",
                        column: x => x.DestinatarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AvisosIncorporacionTrayecto_DestinatarioId_Id",
                table: "AvisosIncorporacionTrayecto",
                columns: new[] { "DestinatarioId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_AvisosIncorporacionTrayecto_SolicitudId_DestinatarioId",
                table: "AvisosIncorporacionTrayecto",
                columns: new[] { "SolicitudId", "DestinatarioId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AvisosIncorporacionTrayecto");
        }
    }
}
