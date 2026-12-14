using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class VincularSuscripcionesPushASesion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MaterialNavegadorProtegido",
                table: "SuscripcionesPush",
                type: "nvarchar(800)",
                maxLength: 800,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SesionAccesoId",
                table: "SuscripcionesPush",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SuscripcionesPush_SesionAccesoId",
                table: "SuscripcionesPush",
                column: "SesionAccesoId");

            migrationBuilder.AddForeignKey(
                name: "FK_SuscripcionesPush_SesionesAcceso_SesionAccesoId",
                table: "SuscripcionesPush",
                column: "SesionAccesoId",
                principalTable: "SesionesAcceso",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SuscripcionesPush_SesionesAcceso_SesionAccesoId",
                table: "SuscripcionesPush");

            migrationBuilder.DropIndex(
                name: "IX_SuscripcionesPush_SesionAccesoId",
                table: "SuscripcionesPush");

            migrationBuilder.DropColumn(
                name: "MaterialNavegadorProtegido",
                table: "SuscripcionesPush");

            migrationBuilder.DropColumn(
                name: "SesionAccesoId",
                table: "SuscripcionesPush");
        }
    }
}
