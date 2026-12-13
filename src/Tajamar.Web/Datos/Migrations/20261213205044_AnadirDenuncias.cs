using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AnadirDenuncias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Denuncias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MensajeId = table.Column<int>(type: "int", nullable: false),
                    DenuncianteId = table.Column<int>(type: "int", nullable: false),
                    Categoria = table.Column<byte>(type: "tinyint", nullable: false),
                    Comentario = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreadaEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Estado = table.Column<byte>(type: "tinyint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Denuncias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Denuncias_Mensajes_MensajeId",
                        column: x => x.MensajeId,
                        principalTable: "Mensajes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Denuncias_UsuariosPrueba_DenuncianteId",
                        column: x => x.DenuncianteId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Denuncias_DenuncianteId_MensajeId_Pendiente",
                table: "Denuncias",
                columns: new[] { "DenuncianteId", "MensajeId" },
                unique: true,
                filter: "[Estado] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Denuncias_MensajeId",
                table: "Denuncias",
                column: "MensajeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Denuncias");
        }
    }
}
