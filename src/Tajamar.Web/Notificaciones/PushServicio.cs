using System.Net;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Notificaciones;

// Envía notificaciones push sin contenido: solo despiertan al navegador, que muestra un texto
// genérico. Así ningún dato del evento ni de la persona pasa por el servicio de notificaciones.
public sealed class PushServicio(HttpClient http, ClavesPush claves)
{
    // La dirección la manda el navegador, así que solo se aceptan los servicios conocidos.
    private static readonly string[] Servicios =
        ["fcm.googleapis.com", ".push.services.mozilla.com", ".push.apple.com", ".notify.windows.com"];

    public static bool DireccionValida(string? direccion) =>
        direccion is { Length: <= 800 } &&
        Uri.TryCreate(direccion, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        Servicios.Any(s => s.StartsWith('.')
            ? uri.Host.EndsWith(s, StringComparison.OrdinalIgnoreCase)
            : uri.Host.Equals(s, StringComparison.OrdinalIgnoreCase));

    public async Task<HttpStatusCode> EnviarAsync(string direccion, CancellationToken cancellationToken)
    {
        var destino = new Uri(direccion);
        using var peticion = new HttpRequestMessage(HttpMethod.Post, destino);
        peticion.Headers.TryAddWithoutValidation("TTL", "86400");
        peticion.Headers.TryAddWithoutValidation(
            "Authorization", claves.Autorizacion(destino, DateTimeOffset.UtcNow));
        using var respuesta = await http.SendAsync(peticion, cancellationToken);
        return respuesta.StatusCode;
    }

    // Una notificación por persona con avisos nuevos, en cada dispositivo que haya activado.
    public async Task EnviarPendientesAsync(TajamarDbContext db, CancellationToken cancellationToken)
    {
        var ahora = DateTimeOffset.UtcNow;
        var pendientes = await (
            from aviso in db.AvisosEvento
            join evento in db.Eventos on aviso.EventoId equals evento.Id
            where aviso.PushEnviadoEn == null
                && db.SuscripcionesPush.Any(s => s.UsuarioId == aviso.DestinatarioId && s.CreadaEn <= aviso.CreadoEn)
                && (aviso.Tipo != TipoAvisoEvento.Recordatorio || (!evento.Cancelado && evento.FechaHora > ahora))
            orderby aviso.Id
            select aviso)
            .Take(50)
            .ToListAsync(cancellationToken);

        foreach (var grupo in pendientes.GroupBy(a => a.DestinatarioId))
        {
            var suscripciones = await db.SuscripcionesPush
                .Where(s => s.UsuarioId == grupo.Key)
                .ToListAsync(cancellationToken);
            var enviado = false;
            foreach (var suscripcion in suscripciones)
            {
                var estado = await EnviarAsync(suscripcion.Direccion, cancellationToken);
                if (estado is HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Forbidden)
                {
                    // El navegador ya no acepta envíos con esta suscripción.
                    db.SuscripcionesPush.Remove(suscripcion);
                }
                else if ((int)estado is >= 200 and < 300)
                {
                    enviado = true;
                }
            }

            if (enviado)
            {
                foreach (var aviso in grupo)
                {
                    aviso.PushEnviadoEn = DateTimeOffset.UtcNow;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
