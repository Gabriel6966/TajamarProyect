using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Tajamar.Web.Reservas;

public sealed class ReservasHub : Hub { }

internal sealed class ActualizacionesReservas(
    IHubContext<ReservasHub> hub, ReservasDbContext db, ILogger<ActualizacionesReservas> logger)
{
    internal Task PublicarAceptacionAsync(Solicitud solicitud, int grupoId, IReadOnlyList<AvisoCierre> cierres) =>
        PublicarAsync(async () =>
        {
            var destinatarios = cierres.Select(aviso => aviso.DestinatarioId).Append(solicitud.ViajeroId).ToArray();
            var activos = await db.UsuariosPrueba
                .Where(usuario => usuario.Activo && destinatarios.Contains(usuario.Id))
                .Select(usuario => usuario.Id)
                .ToHashSetAsync();

            var envios = new List<Task>();
            if (activos.Contains(solicitud.ViajeroId))
            {
                envios.Add(hub.Clients.User(Identificador(solicitud.ViajeroId)).SendAsync("SolicitudAceptada", new
                {
                    SolicitudId = solicitud.Id,
                    solicitud.TrayectoId,
                    GrupoId = grupoId
                }));
            }

            foreach (var aviso in cierres.Where(aviso => activos.Contains(aviso.DestinatarioId)))
            {
                var cierre = new ConsultaCierre(aviso.Id, aviso.SolicitudId, solicitud.TrayectoId, aviso.CreadoEn);
                envios.Add(hub.Clients.User(Identificador(aviso.DestinatarioId)).SendAsync("SolicitudCerrada", cierre));
            }

            await Task.WhenAll(envios);
        });

    internal Task PublicarMensajeAsync(Mensaje mensaje) =>
        PublicarAsync(async () =>
        {
            // Se vuelven a consultar los miembros tras confirmar la escritura.
            var activos = await (
                from miembro in db.MiembrosConversacion
                join usuario in db.UsuariosPrueba on miembro.UsuarioId equals usuario.Id
                where miembro.ConversacionId == mensaje.ConversacionId && usuario.Activo
                select miembro.UsuarioId).ToListAsync();

            await hub.Clients.Users(activos.Select(Identificador)).SendAsync("MensajePublicado", new
            {
                mensaje.ConversacionId,
                MensajeId = mensaje.Id
            });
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
            logger.LogWarning(exception, "No se pudo publicar una actualización de reservas mediante SignalR.");
        }
    }

    private static string Identificador(int usuarioId) => usuarioId.ToString(CultureInfo.InvariantCulture);
}
