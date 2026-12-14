using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Hackatones;

public sealed class HackatonesHub : Hub { }

// Publica por SignalR, y solo tras el commit, la aceptación de una solicitud y los cierres
// automáticos de la última plaza. Un fallo de la conexión no revierte los datos confirmados.
internal sealed class ActualizacionesHackatones(
    IHubContext<HackatonesHub> hub, TajamarDbContext db, ILogger<ActualizacionesHackatones> logger)
{
    internal Task PublicarAceptacionAsync(
        SolicitudEquipo solicitud, int equipoId, IReadOnlyList<AvisoEquipo> cierres) =>
        PublicarAsync(async () =>
        {
            using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var destinatarios = cierres.Select(aviso => aviso.DestinatarioId).Append(solicitud.UsuarioId).ToArray();
            var activos = await db.UsuariosPrueba
                .Where(usuario => usuario.Activo && destinatarios.Contains(usuario.Id))
                .Select(usuario => usuario.Id)
                .ToHashSetAsync(plazo.Token);

            var envios = new List<Task>();
            if (activos.Contains(solicitud.UsuarioId))
            {
                envios.Add(hub.Clients.User(Identificador(solicitud.UsuarioId)).SendAsync(
                    "SolicitudEquipoAceptada",
                    new { SolicitudId = solicitud.Id, EquipoId = equipoId },
                    plazo.Token));
            }

            foreach (var aviso in cierres.Where(aviso => activos.Contains(aviso.DestinatarioId)))
            {
                envios.Add(hub.Clients.User(Identificador(aviso.DestinatarioId)).SendAsync(
                    "SolicitudEquipoCerrada",
                    new
                    {
                        aviso.Id,
                        aviso.SolicitudId,
                        EquipoId = equipoId,
                        aviso.DestinatarioId,
                        aviso.CreadoEn
                    },
                    plazo.Token));
            }

            await Task.WhenAll(envios);
        });

    internal Task PublicarMensajeEquipoAsync(Mensaje mensaje, int equipoId) =>
        PublicarAsync(async () =>
        {
            using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var activos = await (
                from miembro in db.MiembrosConversacion.AsNoTracking()
                join usuario in db.UsuariosPrueba.AsNoTracking() on miembro.UsuarioId equals usuario.Id
                where miembro.ConversacionId == mensaje.ConversacionId && usuario.Activo
                select usuario.Id)
                .ToArrayAsync(plazo.Token);
            if (activos.Length == 0)
            {
                return;
            }

            await hub.Clients.Users(activos.Select(Identificador)).SendAsync(
                "MensajeEquipoRecibido",
                new
                {
                    mensaje.Id,
                    mensaje.ConversacionId,
                    EquipoId = equipoId,
                    mensaje.AutorId,
                    mensaje.EnviadoEn
                },
                plazo.Token);
        });

    private async Task PublicarAsync(Func<Task> publicar)
    {
        try
        {
            await publicar();
        }
        catch (Exception exception)
        {
            // SQL Server ya ha confirmado. Una interrupción de SignalR deja los datos disponibles para su consulta.
            logger.LogWarning(exception, "No se pudo publicar una actualización de hackatones mediante SignalR.");
        }
    }

    private static string Identificador(int usuarioId) => usuarioId.ToString(CultureInfo.InvariantCulture);
}
