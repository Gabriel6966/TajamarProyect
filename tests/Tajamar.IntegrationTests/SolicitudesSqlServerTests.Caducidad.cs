using System.Net;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class SolicitudesSqlServerTests
{
    [Fact]
    public async Task LaSolicitudSinRespuestaCaducaALas24HorasYYaNoSePuedeAceptar()
    {
        await using var aplicacion = CrearAplicacion();
        using var conductor = aplicacion.CreateClient();
        using var primerViajero = aplicacion.CreateClient();
        using var segundoViajero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(primerViajero, viajeroId);
        await IniciarSesionAsync(segundoViajero, terceroId);
        var vencida = await SolicitarPlazaAsync(primerViajero);
        var reciente = await SolicitarPlazaAsync(segundoViajero);
        await using (var db = baseTemporal.AbrirContexto())
        {
            await db.Solicitudes.Where(s => s.Id == vencida.SolicitudId).ExecuteUpdateAsync(
                cambios => cambios.SetProperty(s => s.CreadaEn, DateTimeOffset.UtcNow.AddHours(-25)));
        }

        // Aunque el proceso todavía no la haya cerrado, ya no se puede aceptar ni rechazar.
        using var tardia = await DecidirAsync(conductor, vencida.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.Conflict, tardia.StatusCode);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var avisos = await CaducidadSolicitudes.CaducarAsync(db, DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(vencida.SolicitudId, avisos.Single().SolicitudId);
            Assert.Equal(viajeroId, avisos.Single().DestinatarioId);
        }

        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.Equal(EstadoSolicitud.Cerrada, (await db.Solicitudes.SingleAsync(s => s.Id == vencida.SolicitudId)).Estado);
            Assert.Equal(EstadoSolicitud.Pendiente, (await db.Solicitudes.SingleAsync(s => s.Id == reciente.SolicitudId)).Estado);
            Assert.True((await db.Conversaciones.SingleAsync(c => c.SolicitudId == vencida.SolicitudId)).EscrituraCerrada);
            Assert.False((await db.Conversaciones.SingleAsync(c => c.SolicitudId == reciente.SolicitudId)).EscrituraCerrada);
            var otra = await CaducidadSolicitudes.CaducarAsync(db, DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Empty(otra);
        }

        using var aceptada = await DecidirAsync(conductor, reciente.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, aceptada.StatusCode);
    }
}
