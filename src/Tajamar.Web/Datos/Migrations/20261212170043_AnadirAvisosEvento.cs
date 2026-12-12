using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AnadirAvisosEvento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AvisosEvento",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventoId = table.Column<int>(type: "int", nullable: false),
                    DestinatarioId = table.Column<int>(type: "int", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    CreadoEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AvisosEvento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AvisosEvento_Eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "Eventos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AvisosEvento_UsuariosPrueba_DestinatarioId",
                        column: x => x.DestinatarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AvisosEvento_DestinatarioId",
                table: "AvisosEvento",
                column: "DestinatarioId");

            migrationBuilder.CreateIndex(
                name: "IX_AvisosEvento_EventoId",
                table: "AvisosEvento",
                column: "EventoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AvisosEvento");
        }
    }
}
