using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AccesoRealTajamar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "IdUsuarioTajamar",
                table: "UsuariosPrueba",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SesionesAcceso",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    ExpiraEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SesionesAcceso", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SesionesAcceso_UsuariosPrueba_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_UsuariosPrueba_IdUsuarioTajamar",
                table: "UsuariosPrueba",
                column: "IdUsuarioTajamar",
                unique: true,
                filter: "[IdUsuarioTajamar] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SesionesAcceso_UsuarioId",
                table: "SesionesAcceso",
                column: "UsuarioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SesionesAcceso");

            migrationBuilder.DropIndex(
                name: "IX_UsuariosPrueba_IdUsuarioTajamar",
                table: "UsuariosPrueba");

            migrationBuilder.DropColumn(
                name: "IdUsuarioTajamar",
                table: "UsuariosPrueba");
        }
    }
}
