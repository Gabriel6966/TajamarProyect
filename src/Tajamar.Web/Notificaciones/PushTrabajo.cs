using Tajamar.Web.Datos;

namespace Tajamar.Web.Notificaciones;

// Cada pocos segundos envía las notificaciones pendientes.
internal sealed class PushTrabajo(IServiceScopeFactory ambitos, ILogger<PushTrabajo> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var reloj = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await reloj.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var ambito = ambitos.CreateScope();
                var db = ambito.ServiceProvider.GetRequiredService<TajamarDbContext>();
                var push = ambito.ServiceProvider.GetRequiredService<PushServicio>();
                await push.EnviarPendientesAsync(db, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                // Sin el detalle: la dirección de cada suscripción es privada.
                registro.LogWarning("No se pudieron enviar notificaciones ({Tipo}).", error.GetType().Name);
            }
        }
    }
}
