using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
            var viajeraId = await escritura.UsuariosPrueba
                .Where(u => u.Nombre == "Viajera activa")
                .Select(u => u.Id)
                .SingleAsync();
            var trayecto = new Trayecto
            {
                ConductorId = conductorId,
                Capacidad = 2,
                Salida = salida,
                Publicado = true,
                Sentido = SentidoTrayecto.IdaYVuelta,
                EventoId = 987654,
                AdmiteParadas = true,
                OrigenZona = "Centro",
                OrigenLatitud = 40.416775m,
                OrigenLongitud = -3.70379m,
                DestinoLatitud = 40.451526m,
                DestinoLongitud = -3.688012m,
                RutaGeoJson = """{"type":"LineString","coordinates":[]}""",
                DuracionEstimadaMinutos = 35
            };
            escritura.Trayectos.Add(trayecto);
            await escritura.SaveChangesAsync();
            trayectoId = trayecto.Id;

            var solicitud = new Solicitud
            {
                TrayectoId = trayectoId,
                ViajeroId = viajeraId,
                Estado = EstadoSolicitud.Pendiente
            };
            escritura.Solicitudes.Add(solicitud);
            await escritura.SaveChangesAsync();
            escritura.Paradas.Add(new Parada
            {
                TrayectoId = trayectoId,
                SolicitudId = solicitud.Id,
                Latitud = 40.4m,
                Longitud = -3.7m,
                ZonaAproximada = "Sol",
                Estado = EstadoParada.Propuesta,
                CreadaEn = DateTimeOffset.UtcNow
            });
            await escritura.SaveChangesAsync();
        }

        await using var lectura = baseTemporal.AbrirContexto();
        Assert.NotEmpty(await lectura.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await lectura.Database.GetPendingMigrationsAsync());

        var recuperado = await lectura.Trayectos.SingleAsync(t => t.Id == trayectoId);
        Assert.Equal(conductorId, recuperado.ConductorId);
        Assert.Equal(2, recuperado.Capacidad);
        Assert.Equal(salida, recuperado.Salida);
        Assert.True(recuperado.Publicado);
        Assert.Equal(SentidoTrayecto.IdaYVuelta, recuperado.Sentido);
        Assert.Equal(987654, recuperado.EventoId);
        Assert.True(recuperado.AdmiteParadas);
        Assert.False(recuperado.Cancelado);
        Assert.Equal("Centro", recuperado.OrigenZona);
        Assert.Equal(40.416775m, recuperado.OrigenLatitud);
        Assert.Equal(-3.70379m, recuperado.OrigenLongitud);
        Assert.Equal(40.451526m, recuperado.DestinoLatitud);
        Assert.Equal(-3.688012m, recuperado.DestinoLongitud);
        Assert.Equal("""{"type":"LineString","coordinates":[]}""", recuperado.RutaGeoJson);
        Assert.Equal(35, recuperado.DuracionEstimadaMinutos);
        var parada = await lectura.Paradas.SingleAsync(p => p.TrayectoId == trayectoId);
        Assert.Equal(40.4m, parada.Latitud);
        Assert.Equal(-3.7m, parada.Longitud);
        Assert.Equal("Sol", parada.ZonaAproximada);
        Assert.Equal(EstadoParada.Propuesta, parada.Estado);

        var usuarios = await lectura.UsuariosPrueba.ToDictionaryAsync(u => u.Nombre, u => u.Activo);
        Assert.True(usuarios["Conductor de prueba"]);
        Assert.True(usuarios["Viajera activa"]);
        Assert.False(usuarios["Viajero inactivo"]);
    }

    [Fact]
    public async Task NuevaMigracionAmpliaTrayectosYAnadeParadasConservandoDatosPrevios()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        int trayectoId;

        await using (var db = baseTemporal.AbrirContexto())
        {
            var migrador = db.GetService<IMigrator>();
            await migrador.MigrateAsync("20261201162828_InicialReservas");

            await using (var conexionLegada = new SqlConnection(baseTemporal.CadenaConexion))
            {
                await conexionLegada.OpenAsync();
                await using var crearConductor = conexionLegada.CreateCommand();
                crearConductor.CommandText = """
                    INSERT INTO [UsuariosPrueba] ([Nombre], [Activo])
                    VALUES (N'Conductor legado', 1);
                    SELECT CAST(SCOPE_IDENTITY() AS int);
                    """;
                var conductorId = (int)(await crearConductor.ExecuteScalarAsync())!;

                await using var crearTrayecto = conexionLegada.CreateCommand();
                crearTrayecto.CommandText = """
                    INSERT INTO [Trayectos] ([ConductorId], [Capacidad], [Salida], [Publicado])
                    VALUES (@conductorId, 2, @salida, 1);
                    SELECT CAST(SCOPE_IDENTITY() AS int);
                    """;
                crearTrayecto.Parameters.AddWithValue("@conductorId", conductorId);
                crearTrayecto.Parameters.AddWithValue("@salida", DateTimeOffset.UtcNow.AddDays(1));
                trayectoId = (int)(await crearTrayecto.ExecuteScalarAsync())!;
            }

            await migrador.MigrateAsync();
        }

        await using var conexion = new SqlConnection(baseTemporal.CadenaConexion);
        await conexion.OpenAsync();

        await using (var comando = conexion.CreateCommand())
        {
            comando.CommandText = """
                SELECT [Sentido], [EventoId], [AdmiteParadas], [Cancelado], [OrigenZona],
                       [OrigenLatitud], [OrigenLongitud], [DestinoLatitud], [DestinoLongitud],
                       [RutaGeoJson], [DuracionEstimadaMinutos]
                FROM [Trayectos]
                WHERE [Id] = @trayectoId;
                """;
            comando.Parameters.AddWithValue("@trayectoId", trayectoId);

            await using var lectura = await comando.ExecuteReaderAsync();
            Assert.True(await lectura.ReadAsync());
            Assert.Equal((byte)0, lectura.GetByte(0));
            Assert.True(await lectura.IsDBNullAsync(1));
            Assert.False(lectura.GetBoolean(2));
            Assert.False(lectura.GetBoolean(3));
            for (var indice = 4; indice < 11; indice++)
            {
                Assert.True(await lectura.IsDBNullAsync(indice));
            }
        }

        await using (var comando = conexion.CreateCommand())
        {
            comando.CommandText = """
                SELECT
                    CASE WHEN OBJECT_ID(N'dbo.Paradas', N'U') IS NULL THEN 0 ELSE 1 END,
                    (SELECT COUNT(*)
                     FROM sys.foreign_key_columns AS fk
                     INNER JOIN sys.columns AS c
                         ON c.object_id = fk.parent_object_id
                        AND c.column_id = fk.parent_column_id
                     WHERE fk.parent_object_id = OBJECT_ID(N'dbo.Trayectos')
                       AND c.name = N'EventoId');
                """;

            await using var lectura = await comando.ExecuteReaderAsync();
            Assert.True(await lectura.ReadAsync());
            Assert.Equal(1, lectura.GetInt32(0));
            Assert.Equal(0, lectura.GetInt32(1));
        }
    }
}
