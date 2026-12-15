using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class BloqueosMigracionTests
{
    [Fact]
    public async Task AnadeBloqueosYAvisosDesdeElEsquemaAnteriorYConservaElHistorial()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.GetService<IMigrator>().MigrateAsync("20261213205044_AnadirDenuncias");
        var pendiente = Assert.Single(await db.Database.GetPendingMigrationsAsync(),
            id => id.EndsWith("_AnadirBloqueosUsuarios", StringComparison.Ordinal));

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO [UsuariosPrueba] ([Nombre], [Activo]) VALUES (N'Autora previa', 1);
            DECLARE @autora int = SCOPE_IDENTITY();
            INSERT INTO [UsuariosPrueba] ([Nombre], [Activo]) VALUES (N'Viajero previo', 1);
            INSERT INTO [Trayectos] ([ConductorId], [Capacidad], [Salida], [Publicado])
                VALUES (@autora, 2, DATEADD(day, -1, SYSDATETIMEOFFSET()), 1);
            DECLARE @trayecto int = SCOPE_IDENTITY();
            INSERT INTO [Conversaciones] ([TrayectoId], [EscrituraCerrada]) VALUES (@trayecto, 1);
            DECLARE @chat int = SCOPE_IDENTITY();
            INSERT INTO [MiembrosConversacion] ([ConversacionId], [UsuarioId]) VALUES (@chat, @autora);
            INSERT INTO [Mensajes] ([ConversacionId], [AutorId], [Texto]) VALUES (@chat, @autora, N'Historial previo');
            """);

        await db.GetService<IMigrator>().MigrateAsync(pendiente);
        var avisoPendiente = Assert.Single(await db.Database.GetPendingMigrationsAsync(),
            id => id.EndsWith("_AnadirAvisosIncorporacionTrayecto", StringComparison.Ordinal));
        var viajeroId = await db.UsuariosPrueba.Where(u => u.Nombre == "Viajero previo").Select(u => u.Id).SingleAsync();
        var trayectoId = await db.Trayectos.Select(t => t.Id).SingleAsync();
        // En este esquema antiguo la tabla aún no tiene todas las columnas del modelo actual: se inserta con SQL.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO [Solicitudes] ([TrayectoId], [ViajeroId], [Estado]) VALUES ({trayectoId}, {viajeroId}, {(byte)EstadoSolicitud.Pendiente})");
        var previaId = await db.Database.SqlQuery<int>($"SELECT [Id] AS [Value] FROM [Solicitudes]").SingleAsync();

        await db.Database.MigrateAsync();
        Assert.Contains(avisoPendiente, await db.Database.GetAppliedMigrationsAsync());
        Assert.Equal(EstadoSolicitud.Pendiente, (await db.Solicitudes.AsNoTracking().SingleAsync()).Estado);
        Assert.Empty(await db.Database.SqlQueryRaw<int>(
            "SELECT [Id] AS [Value] FROM [AvisosIncorporacionTrayecto]").ToArrayAsync());

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Contains(pendiente, await db.Database.GetAppliedMigrationsAsync());
        var autora = await db.UsuariosPrueba.AsNoTracking().SingleAsync(u => u.Nombre == "Autora previa");
        var viajero = await db.UsuariosPrueba.AsNoTracking().SingleAsync(u => u.Nombre == "Viajero previo");
        var chat = await db.Conversaciones.AsNoTracking().SingleAsync();
        var mensaje = await db.Mensajes.AsNoTracking().SingleAsync();
        Assert.True(chat.EscrituraCerrada);
        Assert.Equal("Historial previo", mensaje.Texto);
        Assert.Equal(autora.Id, mensaje.AutorId);
        Assert.Equal(chat.Id, mensaje.ConversacionId);
        Assert.Equal(autora.Id, (await db.MiembrosConversacion.AsNoTracking().SingleAsync()).UsuarioId);

        var indices = await db.Database.SqlQueryRaw<string>("""
            SELECT [name] AS [Value] FROM [sys].[indexes]
            WHERE [is_unique] = 1 AND
                (([object_id] = OBJECT_ID(N'dbo.BloqueosUsuarios')
                    AND [name] = N'IX_BloqueosUsuarios_BloqueadorId_BloqueadoId')
                OR ([object_id] = OBJECT_ID(N'dbo.ConversacionesOcultas')
                    AND [name] = N'IX_ConversacionesOcultas_UsuarioId_ConversacionId')
                OR ([object_id] = OBJECT_ID(N'dbo.ConsentimientosBloqueoTrayecto')
                    AND [name] = N'IX_ConsentimientosBloqueoTrayecto_BloqueoId_TrayectoId'))
            """).ToArrayAsync();
        Assert.Equal(3, indices.Length);

        FormattableString bloqueo = $"""
            INSERT INTO [BloqueosUsuarios] ([BloqueadorId], [BloqueadoId], [CreadoEn])
            VALUES ({autora.Id}, {viajero.Id}, SYSDATETIMEOFFSET())
            """;
        await db.Database.ExecuteSqlInterpolatedAsync(bloqueo);
        var duplicado = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(bloqueo));
        Assert.Contains(duplicado.Number, new[] { 2601, 2627 });

        var autobloqueo = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [BloqueosUsuarios] ([BloqueadorId], [BloqueadoId], [CreadoEn])
            VALUES ({autora.Id}, {autora.Id}, SYSDATETIMEOFFSET())
            """));
        Assert.Equal(547, autobloqueo.Number);

        FormattableString aviso = $"""
            INSERT INTO [AvisosIncorporacionTrayecto] ([SolicitudId], [DestinatarioId], [CreadoEn])
            VALUES ({previaId}, {autora.Id}, SYSDATETIMEOFFSET())
            """;
        await db.Database.ExecuteSqlInterpolatedAsync(aviso);
        var avisoDuplicado = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlInterpolatedAsync(aviso));
        Assert.Contains(avisoDuplicado.Number, new[] { 2601, 2627 });
        var avisoSinLeer = await db.Database.SqlQueryRaw<int>("""
            SELECT [Id] AS [Value] FROM [AvisosIncorporacionTrayecto] WHERE [LeidoEn] IS NULL
            """).ToArrayAsync();
        Assert.Single(avisoSinLeer);
    }
}
