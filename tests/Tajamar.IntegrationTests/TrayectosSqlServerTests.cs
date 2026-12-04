using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class TrayectosSqlServerTests
{
    [Fact]
    public async Task MigrarBaseVaciaPermiteGuardarYLeerUnTrayecto()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        var salida = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(1));
        int conductorId;
        int trayectoId;

        await using (var escritura = baseTemporal.AbrirContexto())
        {
            Assert.Empty(await escritura.Database.GetAppliedMigrationsAsync());
            await escritura.Database.MigrateAsync();

            var conductor = new UsuarioPrueba { Nombre = "Conductor de prueba", Activo = true };
            escritura.UsuariosPrueba.AddRange(conductor,
                new UsuarioPrueba { Nombre = "Viajera activa", Activo = true },
                new UsuarioPrueba { Nombre = "Viajero inactivo", Activo = false });
            await escritura.SaveChangesAsync();

            conductorId = conductor.Id;
            var trayecto = new Trayecto
            {
                ConductorId = conductorId,
                Capacidad = 2,
                Salida = salida,
                Publicado = true
            };
            escritura.Trayectos.Add(trayecto);
            await escritura.SaveChangesAsync();
            trayectoId = trayecto.Id;
        }

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.NotEmpty(await lectura.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await lectura.Database.GetPendingMigrationsAsync());

        var recuperado = await lectura.Trayectos.SingleAsync(t => t.Id == trayectoId);
        Assert.Equal(conductorId, recuperado.ConductorId);
        Assert.Equal(2, recuperado.Capacidad);
        Assert.Equal(salida, recuperado.Salida);
        Assert.True(recuperado.Publicado);

        var usuarios = await lectura.UsuariosPrueba.ToDictionaryAsync(u => u.Nombre, u => u.Activo);
        Assert.True(usuarios["Conductor de prueba"]);
        Assert.True(usuarios["Viajera activa"]);
        Assert.False(usuarios["Viajero inactivo"]);
    }
}
