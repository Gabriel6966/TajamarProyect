using Tajamar.Web.Datos;

namespace Tajamar.Web.Reservas;

// Cada minuto cierra las solicitudes que llevan 24 horas sin respuesta.
internal sealed class CaducidadSolicitudesTrabajo(
    IServiceScopeFactory ambitos, ILogger<CaducidadSolicitudesTrabajo> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var reloj = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await reloj.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var ambito = ambitos.CreateScope();
                var db = ambito.ServiceProvider.GetRequiredService<TajamarDbContext>();
                var avisos = await CaducidadSolicitudes.CaducarAsync(db, DateTimeOffset.UtcNow, stoppingToken);
                if (avisos.Count == 0)
                {
                    continue;
                }

                var solicitudes = avisos.Select(aviso => aviso.SolicitudId).ToArray();
                var trayectos = db.Solicitudes.Where(s => solicitudes.Contains(s.Id))
                    .ToDictionary(s => s.Id, s => s.TrayectoId);
                await ambito.ServiceProvider.GetRequiredService<ActualizacionesReservas>()
                    .PublicarCaducidadAsync(avisos, trayectos);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                registro.LogWarning(error, "No se pudieron caducar las solicitudes vencidas.");
            }
        }
    }
}
