using Tajamar.Web.Datos;

namespace Tajamar.Web.Eventos;

// Cada minuto crea los recordatorios que toquen.
internal sealed class RecordatoriosTrabajo(IServiceScopeFactory ambitos, ILogger<RecordatoriosTrabajo> registro)
    : BackgroundService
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
                await RecordatoriosEvento.CrearAsync(db, DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                registro.LogWarning(error, "No se pudieron crear los recordatorios.");
            }
        }
    }
}
