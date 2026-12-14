using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tajamar.Web.Datos.Migrations
{
    /// <inheritdoc />
    public partial class CrearChatsEquiposExistentes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Solo datos: los equipos creados antes del chat reciben su conversación.
            // Estado 2 = equipo disuelto (sin chat); estado 3 = hackatón finalizado (solo lectura).
            migrationBuilder.Sql("""
                INSERT INTO [Conversaciones] ([EquipoId], [EscrituraCerrada])
                SELECT e.[Id], CASE WHEN h.[Estado] = 3 THEN 1 ELSE 0 END
                FROM [Equipos] e
                INNER JOIN [Hackatones] h ON h.[Id] = e.[HackatonId]
                WHERE e.[Estado] <> 2
                    AND NOT EXISTS (SELECT 1 FROM [Conversaciones] c WHERE c.[EquipoId] = e.[Id]);

                INSERT INTO [MiembrosConversacion] ([ConversacionId], [UsuarioId])
                SELECT c.[Id], m.[UsuarioId]
                FROM [Conversaciones] c
                INNER JOIN [MiembrosEquipo] m ON m.[EquipoId] = c.[EquipoId] AND m.[Estado] = 0
                WHERE NOT EXISTS (SELECT 1 FROM [MiembrosConversacion] x
                    WHERE x.[ConversacionId] = c.[Id] AND x.[UsuarioId] = m.[UsuarioId]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No se borran: no se distinguen de los chats creados después y pueden tener mensajes.
        }
    }
}
