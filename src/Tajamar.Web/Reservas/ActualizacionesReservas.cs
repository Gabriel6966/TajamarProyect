using System.Data;
using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Notificaciones;

namespace Tajamar.Web.Reservas;

public sealed class ReservasHub : Hub { }

internal sealed class ActualizacionesReservas(
    IHubContext<ReservasHub> hub, TajamarDbContext db, PushServicio push,
    IDataProtectionProvider proteccion, ILogger<ActualizacionesReservas> logger)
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

    // Avisa al viajero de que su solicitud se ha cerrado por falta de respuesta.
    internal Task PublicarCaducidadAsync(IReadOnlyList<AvisoCierre> avisos, IReadOnlyDictionary<int, int> trayectoPorSolicitud) =>
        PublicarAsync(async () =>
        {
            var destinatarios = avisos.Select(aviso => aviso.DestinatarioId).ToArray();
            var activos = await db.UsuariosPrueba
                .Where(usuario => usuario.Activo && destinatarios.Contains(usuario.Id))
                .Select(usuario => usuario.Id)
                .ToHashSetAsync();

            await Task.WhenAll(avisos.Where(aviso => activos.Contains(aviso.DestinatarioId)).Select(aviso =>
                hub.Clients.User(Identificador(aviso.DestinatarioId)).SendAsync("SolicitudCerrada",
                    new ConsultaCierre(aviso.Id, aviso.SolicitudId, trayectoPorSolicitud[aviso.SolicitudId], aviso.CreadoEn))));
        });

    internal Task PublicarViajeroBloqueadoAceptadoAsync(int solicitudId, int trayectoId,
        IReadOnlyList<AvisoIncorporacionTrayecto> avisos) =>
        PublicarAsync(async () =>
        {
            using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, plazo.Token);
            var trayecto = await db.BloquearTrayectoAsync(trayectoId, plazo.Token);
            if (trayecto is null || trayecto.Cancelado ||
                !await db.ReservasConfirmadas.AnyAsync(s => s.Id == solicitudId && s.TrayectoId == trayectoId, plazo.Token))
            {
                return;
            }

            var destinatarios = avisos.Select(aviso => aviso.DestinatarioId).ToArray();
            var activos = await (
                from reserva in db.ReservasConfirmadas
                join usuario in db.UsuariosPrueba on reserva.ViajeroId equals usuario.Id
                where reserva.TrayectoId == trayectoId && usuario.Activo && destinatarios.Contains(usuario.Id)
                select usuario.Id).ToHashSetAsync(plazo.Token);

            await Task.WhenAll(avisos.Where(aviso => activos.Contains(aviso.DestinatarioId))
                .Select(aviso => hub.Clients.User(Identificador(aviso.DestinatarioId)).SendAsync("ViajeroBloqueadoSeUne",
                    new { aviso.Id, TrayectoId = trayectoId }, plazo.Token)));
        });

    internal async Task EnviarPushIncorporacionAsync(IReadOnlyList<AvisoIncorporacionTrayecto> avisos)
    {
        try
        {
            using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await push.EnviarIncorporacionesAsync(db, proteccion, avisos, plazo.Token);
        }
        catch (Exception error)
        {
            // La reserva y el aviso privado ya están guardados. El destino y las claves quedan fuera del log.
            logger.LogWarning("No se pudo enviar un aviso de incorporación por Web Push ({Tipo}).", error.GetType().Name);
        }
    }

    internal Task PublicarTrayectoCanceladoAsync(int trayectoId, IReadOnlyCollection<int> destinatarios) =>
        PublicarAsync(async () =>
        {
            using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var activos = await db.UsuariosPrueba
                .Where(usuario => usuario.Activo && destinatarios.Contains(usuario.Id))
                .Select(usuario => usuario.Id)
                .ToArrayAsync(plazo.Token);

            if (activos.Length > 0)
            {
                await hub.Clients.Users(activos.Select(Identificador)).SendAsync(
                    "TrayectoCancelado",
                    new { TrayectoId = trayectoId },
                    plazo.Token);
            }
        });

    internal Task PublicarRutaActualizadaAsync(int trayectoId, string estadoRuta) =>
        PublicarAsync(async () =>
        {
            using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var conductorId = await db.Trayectos
                .Where(trayecto => trayecto.Id == trayectoId && trayecto.Publicado && !trayecto.Cancelado)
                .Select(trayecto => (int?)trayecto.ConductorId)
                .SingleOrDefaultAsync(plazo.Token);
            if (conductorId is null)
            {
                return;
            }

            var ocupantes = await db.ReservasConfirmadas
                .Where(solicitud => solicitud.TrayectoId == trayectoId)
                .Select(solicitud => solicitud.ViajeroId)
                .ToListAsync(plazo.Token);
            var destinatarios = ocupantes.Append(conductorId.Value).Distinct().ToArray();
            var activos = await db.UsuariosPrueba
                .Where(usuario => usuario.Activo && destinatarios.Contains(usuario.Id))
                .Select(usuario => usuario.Id)
                .ToArrayAsync(plazo.Token);

            if (activos.Length > 0)
            {
                await hub.Clients.Users(activos.Select(Identificador)).SendAsync(
                    "RutaActualizada",
                    new { TrayectoId = trayectoId, EstadoRuta = estadoRuta },
                    plazo.Token);
            }
        });

    internal Task PublicarMensajeAsync(Mensaje mensaje, int? trayectoGrupoId) =>
        PublicarAsync(async () =>
        {
            using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            // El trayecto ordena los cambios de membresía y la lectura repetible mantiene el estado
            // activo de los destinatarios hasta que se encola el evento.
            await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, plazo.Token);
            if (trayectoGrupoId is null || await db.BloquearTrayectoAsync(trayectoGrupoId.Value, plazo.Token) is not null)
            {
                await EnviarAMiembrosAsync(mensaje, plazo.Token);
            }
        });

    private async Task EnviarAMiembrosAsync(Mensaje mensaje, CancellationToken cancellationToken)
    {
        var activos = await (
            from miembro in db.MiembrosConversacion
            join usuario in db.UsuariosPrueba on miembro.UsuarioId equals usuario.Id
            where miembro.ConversacionId == mensaje.ConversacionId && usuario.Activo
            select miembro.UsuarioId).ToListAsync(cancellationToken);

        await hub.Clients.Users(activos.Select(Identificador)).SendAsync("MensajePublicado", new
        {
            mensaje.ConversacionId,
            MensajeId = mensaje.Id
        }, cancellationToken);
    }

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
