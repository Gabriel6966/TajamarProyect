using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AnadirGaleriaHackaton : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FotosHackaton",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HackatonId = table.Column<int>(type: "int", nullable: false),
                    AutorId = table.Column<int>(type: "int", nullable: false),
                    Url = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Pie = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    SubidaEn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FotosHackaton", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FotosHackaton_Hackatones_HackatonId",
                        column: x => x.HackatonId,
                        principalTable: "Hackatones",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FotosHackaton_UsuariosPrueba_AutorId",
                        column: x => x.AutorId,
                        principalTable: "UsuariosPrueba",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FotosHackatonArchivo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FotoId = table.Column<int>(type: "int", nullable: false),
                    TipoContenido = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Datos = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FotosHackatonArchivo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FotosHackatonArchivo_FotosHackaton_FotoId",
                        column: x => x.FotoId,
                        principalTable: "FotosHackaton",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FotosHackaton_AutorId",
                table: "FotosHackaton",
                column: "AutorId");

            migrationBuilder.CreateIndex(
                name: "IX_FotosHackaton_HackatonId_SubidaEn_Id",
                table: "FotosHackaton",
                columns: new[] { "HackatonId", "SubidaEn", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FotosHackatonArchivo_FotoId",
                table: "FotosHackatonArchivo",
                column: "FotoId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FotosHackatonArchivo");

            migrationBuilder.DropTable(
                name: "FotosHackaton");
        }
    }
}
