using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class PushMigracionTests
{
    [Fact]
    public async Task MantieneSuscripcionesPreviasYRevocaSoloLasVinculadasALaSesion()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.GetService<IMigrator>().MigrateAsync("20261214162734_AnadirAvisosIncorporacionTrayecto");
        // Puede haber otras migraciones pendientes además de la de Push.
        var pendiente = Assert.Single(await db.Database.GetPendingMigrationsAsync(),
            id => id.EndsWith("_VincularSuscripcionesPushASesion", StringComparison.Ordinal));
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO [UsuariosPrueba] ([Nombre], [Activo]) VALUES (N'Cuenta previa de prueba', 1);
            DECLARE @usuario int = SCOPE_IDENTITY();
            INSERT INTO [SuscripcionesPush] ([UsuarioId], [Direccion], [CreadaEn])
                VALUES (@usuario, N'https://fcm.googleapis.com/fcm/send/anterior-simulada', SYSDATETIMEOFFSET());
            """);

        await db.Database.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Contains(pendiente, await db.Database.GetAppliedMigrationsAsync());
        var anterior = await db.SuscripcionesPush.AsNoTracking().SingleAsync();
        Assert.Null(anterior.SesionAccesoId);
        Assert.Null(anterior.MaterialNavegadorProtegido);

        var sesion = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [SesionesAcceso] ([Id], [UsuarioId], [ExpiraEn])
                VALUES ({sesion}, {anterior.UsuarioId}, DATEADD(hour, 1, SYSDATETIMEOFFSET()));
            INSERT INTO [SuscripcionesPush]
                ([UsuarioId], [Direccion], [CreadaEn], [SesionAccesoId], [MaterialNavegadorProtegido])
                VALUES ({anterior.UsuarioId}, N'https://fcm.googleapis.com/fcm/send/vinculada-simulada',
                    SYSDATETIMEOFFSET(), {sesion}, N'material-simulado');
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM [SesionesAcceso] WHERE [Id] = {sesion}");
        Assert.Equal(anterior.Id, (await db.SuscripcionesPush.AsNoTracking().SingleAsync()).Id);
    }
}
