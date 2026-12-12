using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AnadirTelegram : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TelegramEnviadoEn",
                table: "AvisosEvento",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "VinculosTelegram",
                columns: table => new
                {
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    ChatId = table.Column<long>(type: "bigint", nullable: true),
                    Codigo = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    CodigoCaduca = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VinculadoEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VinculosTelegram", x => x.UsuarioId);
                    table.ForeignKey(
                        name: "FK_VinculosTelegram_UsuariosPrueba_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_VinculosTelegram_ChatId",
                table: "VinculosTelegram",
                column: "ChatId",
                unique: true,
                filter: "[ChatId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VinculosTelegram_Codigo",
                table: "VinculosTelegram",
                column: "Codigo",
                unique: true,
                filter: "[Codigo] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VinculosTelegram");

            migrationBuilder.DropColumn(
                name: "TelegramEnviadoEn",
                table: "AvisosEvento");
        }
    }
}
