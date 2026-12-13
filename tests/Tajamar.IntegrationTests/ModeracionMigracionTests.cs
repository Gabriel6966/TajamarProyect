using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class ModeracionMigracionTests
{
    [Fact]
    public async Task AnadeDenunciasDesdeElEsquemaAnteriorYConservaElHistorial()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.GetService<IMigrator>().MigrateAsync("20261212210820_AnadirPush");
        var pendiente = Assert.Single(await db.Database.GetPendingMigrationsAsync(),
            id => id.EndsWith("_AnadirDenuncias", StringComparison.Ordinal));

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO [UsuariosPrueba] ([Nombre], [Activo]) VALUES (N'Autor de prueba previo', 1);
            DECLARE @autor int = SCOPE_IDENTITY();
            INSERT INTO [Trayectos] ([ConductorId], [Capacidad], [Salida], [Publicado])
                VALUES (@autor, 2, DATEADD(day, -1, SYSDATETIMEOFFSET()), 1);
            DECLARE @trayecto int = SCOPE_IDENTITY();
            INSERT INTO [Conversaciones] ([TrayectoId], [EscrituraCerrada]) VALUES (@trayecto, 1);
            DECLARE @chat int = SCOPE_IDENTITY();
            INSERT INTO [MiembrosConversacion] ([ConversacionId], [UsuarioId]) VALUES (@chat, @autor);
            INSERT INTO [Mensajes] ([ConversacionId], [AutorId], [Texto]) VALUES (@chat, @autor, N'Historial de prueba previo');
            """);

        await db.Database.MigrateAsync();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Contains(pendiente, await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Denuncias.AsNoTracking().ToArrayAsync());
        var conservado = await db.Mensajes.AsNoTracking().SingleAsync();
        var autor = await db.UsuariosPrueba.AsNoTracking().SingleAsync(u => u.Nombre == "Autor de prueba previo");
        var chat = await db.Conversaciones.AsNoTracking().SingleAsync();
        Assert.Equal("Historial de prueba previo", conservado.Texto);
        Assert.Equal(autor.Id, conservado.AutorId);
        Assert.Equal(chat.Id, conservado.ConversacionId);
        Assert.True(chat.EscrituraCerrada);
        Assert.Equal(autor.Id, (await db.MiembrosConversacion.AsNoTracking().SingleAsync()).UsuarioId);

        var filtro = await db.Database.SqlQueryRaw<string>("""
            SELECT [filter_definition] AS [Value]
            FROM [sys].[indexes]
            WHERE [object_id] = OBJECT_ID(N'dbo.Denuncias')
                AND [name] = N'IX_Denuncias_DenuncianteId_MensajeId_Pendiente'
                AND [is_unique] = 1 AND [has_filter] = 1
            """).SingleAsync();
        Assert.Equal("[Estado]=0", filtro.Replace("(", "").Replace(")", "").Replace(" ", ""));
    }
}
