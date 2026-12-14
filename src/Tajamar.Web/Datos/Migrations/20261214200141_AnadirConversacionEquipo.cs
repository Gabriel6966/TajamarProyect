using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class AnadirConversacionEquipo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Conversaciones_Origen",
                table: "Conversaciones");

            migrationBuilder.AddColumn<int>(
                name: "EquipoId",
                table: "Conversaciones",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Conversaciones_EquipoId",
                table: "Conversaciones",
                column: "EquipoId",
                unique: true,
                filter: "[EquipoId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Conversaciones_Origen",
                table: "Conversaciones",
                sql: "([SolicitudId] IS NOT NULL AND [TrayectoId] IS NULL AND [EquipoId] IS NULL) OR ([SolicitudId] IS NULL AND [TrayectoId] IS NOT NULL AND [EquipoId] IS NULL) OR ([SolicitudId] IS NULL AND [TrayectoId] IS NULL AND [EquipoId] IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_Conversaciones_Equipos_EquipoId",
                table: "Conversaciones",
                column: "EquipoId",
                principalTable: "Equipos",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Conversaciones_Equipos_EquipoId",
                table: "Conversaciones");

            migrationBuilder.DropIndex(
                name: "IX_Conversaciones_EquipoId",
                table: "Conversaciones");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Conversaciones_Origen",
                table: "Conversaciones");

            migrationBuilder.DropColumn(
                name: "EquipoId",
                table: "Conversaciones");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Conversaciones_Origen",
                table: "Conversaciones",
                sql: "([SolicitudId] IS NOT NULL AND [TrayectoId] IS NULL) OR ([SolicitudId] IS NULL AND [TrayectoId] IS NOT NULL)");
        }
    }
}
