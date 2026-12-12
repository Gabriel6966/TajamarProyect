using Tajamar.Web.Datos;

namespace Tajamar.Web.Notificaciones;

// Cada pocos segundos atiende los mensajes del bot y envía los avisos pendientes.
// Así un fallo de Telegram no deshace ni retrasa el cambio del evento.
internal sealed class TelegramTrabajo(IServiceScopeFactory ambitos, ILogger<TelegramTrabajo> registro)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        long desde = 0;
        using var reloj = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await reloj.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var ambito = ambitos.CreateScope();
                var db = ambito.ServiceProvider.GetRequiredService<TajamarDbContext>();
                var telegram = ambito.ServiceProvider.GetRequiredService<TelegramServicio>();

                foreach (var mensaje in await telegram.RecibirAsync(desde, stoppingToken))
                {
                    desde = mensaje.ActualizacionId + 1;
                    if (mensaje is { ChatId: { } chatId, Texto: { } texto })
                    {
                        await telegram.ProcesarAsync(db, chatId, texto, stoppingToken);
                    }
                }

                await telegram.EnviarPendientesAsync(db, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                // Sin el detalle: las direcciones de Telegram llevan el token.
                registro.LogWarning("No se pudo hablar con Telegram ({Tipo}).", error.GetType().Name);
            }
        }
    }
}
