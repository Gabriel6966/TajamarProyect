using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Notificaciones;

// Los avisos de agenda mantienen su señal sin contenido. Los de trayecto envían un ticket
// cifrado para que el navegador compruebe su sesión antes de mostrar el texto genérico.
public sealed class PushServicio(HttpClient http, ClavesPush claves)
{
    // La dirección la manda el navegador, así que solo se aceptan los servicios conocidos.
    private static readonly string[] Servicios =
        ["fcm.googleapis.com", ".push.services.mozilla.com", ".push.apple.com", ".notify.windows.com"];

    public static bool DireccionValida(string? direccion) => ObtenerDestinoPermitido(direccion) is not null;

    private static Uri? ObtenerDestinoPermitido(string? direccion)
    {
        if (direccion is not { Length: <= 800 } ||
            !Uri.TryCreate(direccion, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
        {
            return null;
        }

        return Servicios.Any(servicio => servicio.StartsWith('.')
            ? uri.IdnHost.EndsWith(servicio, StringComparison.OrdinalIgnoreCase)
            : uri.IdnHost.Equals(servicio, StringComparison.OrdinalIgnoreCase)) ? uri : null;
    }

    public Task<HttpStatusCode> EnviarAsync(string direccion, CancellationToken cancellationToken) =>
        EnviarAsync(direccion, 86400, null, cancellationToken);

    private async Task<HttpStatusCode> EnviarAsync(string direccion, int ttl, byte[]? cifrado,
        CancellationToken cancellationToken)
    {
        var destino = ObtenerDestinoPermitido(direccion);
        if (destino is null)
        {
            return HttpStatusCode.Gone;
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, destino);
        peticion.Headers.TryAddWithoutValidation("TTL", ttl.ToString(CultureInfo.InvariantCulture));
        peticion.Headers.TryAddWithoutValidation(
            "Authorization", claves.Autorizacion(destino, DateTimeOffset.UtcNow));
        if (cifrado is not null)
        {
            peticion.Content = new ByteArrayContent(cifrado);
            peticion.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            peticion.Content.Headers.ContentEncoding.Add("aes128gcm");
        }

        using var respuesta = await http.SendAsync(peticion, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        return respuesta.StatusCode;
    }

    internal async Task EnviarIncorporacionesAsync(TajamarDbContext db, IDataProtectionProvider proteccion,
        IReadOnlyList<AvisoIncorporacionTrayecto> avisos, CancellationToken cancellationToken)
    {
        var destinatarios = avisos.Select(aviso => aviso.DestinatarioId).ToArray();
        var creadaEn = avisos[0].CreadoEn;
        var ahora = DateTimeOffset.UtcNow;
        var dispositivos = await (
            from suscripcion in db.SuscripcionesPush
            join sesion in db.SesionesAcceso on suscripcion.SesionAccesoId equals (Guid?)sesion.Id
            join usuario in db.UsuariosPrueba on sesion.UsuarioId equals usuario.Id
            where destinatarios.Contains(suscripcion.UsuarioId) && sesion.UsuarioId == suscripcion.UsuarioId &&
                usuario.Activo && sesion.ExpiraEn > ahora && suscripcion.CreadaEn <= creadaEn &&
                suscripcion.MaterialNavegadorProtegido != null
            select new DestinoIncorporacion(suscripcion.Id, sesion.Id, suscripcion.Direccion,
                suscripcion.MaterialNavegadorProtegido!)).ToArrayAsync(cancellationToken);

        var vencidos = await Task.WhenAll(dispositivos.Select(dispositivo =>
            EnviarIncorporacionAsync(dispositivo, proteccion, cancellationToken)));
        var idsVencidos = vencidos.OfType<int>().ToArray();
        if (idsVencidos.Length > 0)
        {
            await db.SuscripcionesPush.Where(suscripcion => idsVencidos.Contains(suscripcion.Id))
                .ExecuteDeleteAsync(cancellationToken);
        }
    }

    private async Task<int?> EnviarIncorporacionAsync(DestinoIncorporacion dispositivo, IDataProtectionProvider proteccion,
        CancellationToken cancellationToken)
    {
        try
        {
            var material = ProteccionPush.MaterialNavegador(proteccion).Unprotect(dispositivo.Material);
            var ticket = ProteccionPush.EntregaTrayecto(proteccion).Protect(
                FormattableString.Invariant($"{dispositivo.SesionId:D}:{dispositivo.Id}"), ProteccionPush.DuracionTrayecto);
            var mensaje = JsonSerializer.SerializeToUtf8Bytes(new { tipo = "novedad-trayecto", ticket });
            var cifrado = CifradoPush.Cifrar(material, mensaje);
            var ttl = (int)ProteccionPush.DuracionTrayecto.TotalSeconds;
            var estado = await EnviarAsync(dispositivo.Direccion, ttl, cifrado, cancellationToken);
            return estado is HttpStatusCode.NotFound or HttpStatusCode.Gone ? dispositivo.Id : null;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or CryptographicException)
        {
            // El aviso ya está guardado. Un fallo de entrega no se reintenta ni impide enviar a otros dispositivos.
            return null;
        }
    }

    private sealed record DestinoIncorporacion(int Id, Guid SesionId, string Direccion, string Material);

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
