using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;

namespace Tajamar.Web.Reservas;

internal static class SolicitudesEndpoints
{
    internal static async Task<IResult> CrearAsync(
        int trayectoId, ClaimsPrincipal usuario, ReservasDbContext db, CancellationToken cancellationToken)
    {
        var viajeroId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);

        if (trayecto is null)
        {
            return Results.NotFound();
        }

        if (trayecto.ConductorId == viajeroId)
        {
            return Results.Forbid();
        }

        if (!AdmiteReservas(trayecto))
        {
            return Results.Conflict(new { Mensaje = "El trayecto debe estar publicado y salir en el futuro." });
        }

        var solicitudes = db.Solicitudes.Where(s => s.TrayectoId == trayectoId);
        var yaSolicitada = await solicitudes.AnyAsync(s => s.ViajeroId == viajeroId &&
            (s.Estado == EstadoSolicitud.Pendiente || s.Estado == EstadoSolicitud.Aceptada), cancellationToken);

        if (yaSolicitada)
        {
            return Results.Conflict(new { Mensaje = "Ya tienes una solicitud activa para este trayecto." });
        }

        var plazasOcupadas = await db.ContarPlazasOcupadasAsync(trayectoId, cancellationToken);
        if (plazasOcupadas >= trayecto.Capacidad)
        {
            return Results.Conflict(new { Mensaje = "El trayecto está lleno." });
        }

        var solicitud = new Solicitud
        {
            TrayectoId = trayectoId,
            ViajeroId = viajeroId,
            Estado = EstadoSolicitud.Pendiente
        };
        var privado = new Conversacion { Solicitud = solicitud };
        privado.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroId });
        privado.Miembros.Add(new MiembroConversacion { UsuarioId = trayecto.ConductorId });

        db.Conversaciones.Add(privado);
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        return Results.Created($"/api/conversaciones/{privado.Id}", new
        {
            SolicitudId = solicitud.Id,
            ConversacionId = privado.Id,
            Estado = solicitud.Estado.ToString()
        });
    }

    internal static Task<IResult> AceptarAsync(
        int trayectoId, int solicitudId, ClaimsPrincipal usuario, ReservasDbContext db, CancellationToken cancellationToken) =>
        ResolverAsync(trayectoId, solicitudId, EstadoSolicitud.Aceptada, usuario, db, cancellationToken);

    internal static Task<IResult> RechazarAsync(
        int trayectoId, int solicitudId, ClaimsPrincipal usuario, ReservasDbContext db, CancellationToken cancellationToken) =>
        ResolverAsync(trayectoId, solicitudId, EstadoSolicitud.Rechazada, usuario, db, cancellationToken);

    internal static Task<IResult> RetirarAsync(
        int trayectoId, int solicitudId, ClaimsPrincipal usuario, ReservasDbContext db, CancellationToken cancellationToken) =>
        ResolverAsync(trayectoId, solicitudId, EstadoSolicitud.Retirada, usuario, db, cancellationToken);

    private static async Task<IResult> ResolverAsync(
        int trayectoId, int solicitudId, EstadoSolicitud decision, ClaimsPrincipal usuario,
        ReservasDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);
        if (trayecto is null)
        {
            return Results.NotFound();
        }

        var solicitud = await db.Solicitudes.SingleOrDefaultAsync(
            s => s.Id == solicitudId && s.TrayectoId == trayectoId, cancellationToken);
        if (solicitud is null)
        {
            return Results.NotFound();
        }

        var actorAutorizado = decision == EstadoSolicitud.Retirada ? solicitud.ViajeroId : trayecto.ConductorId;
        if (usuarioId != actorAutorizado)
        {
            return Results.Forbid();
        }

        var grupos = db.Conversaciones.Where(c => c.TrayectoId == trayectoId);
        if (solicitud.Estado != EstadoSolicitud.Pendiente)
        {
            var grupoId = solicitud.Estado == EstadoSolicitud.Aceptada
                ? await grupos.Select(c => (int?)c.Id).SingleOrDefaultAsync(cancellationToken)
                : null;
            return Results.Conflict(new Resolucion(solicitudId, solicitud.Estado.ToString(), grupoId));
        }

        Conversacion? grupo = null;
        if (decision == EstadoSolicitud.Aceptada)
        {
            if (!AdmiteReservas(trayecto))
            {
                return Results.Conflict(new { Mensaje = "El trayecto debe estar publicado y salir en el futuro." });
            }

            var plazasOcupadas = await db.ContarPlazasOcupadasAsync(trayectoId, cancellationToken);
            if (plazasOcupadas >= trayecto.Capacidad)
            {
                return Results.Conflict(new { Mensaje = "El trayecto está lleno." });
            }

            grupo = await grupos.SingleOrDefaultAsync(cancellationToken);
            if (grupo is null)
            {
                grupo = new Conversacion { TrayectoId = trayectoId };
                grupo.Miembros.Add(new MiembroConversacion { UsuarioId = trayecto.ConductorId });
                db.Conversaciones.Add(grupo);
            }

            grupo.Miembros.Add(new MiembroConversacion { UsuarioId = solicitud.ViajeroId });
        }
        else if (decision == EstadoSolicitud.Rechazada)
        {
            await db.Conversaciones.Where(c => c.SolicitudId == solicitudId).ExecuteUpdateAsync(
                cambios => cambios.SetProperty(c => c.EscrituraCerrada, true), cancellationToken);
        }

        solicitud.Estado = decision;
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        return Results.Ok(new Resolucion(solicitudId, solicitud.Estado.ToString(), grupo?.Id));
    }

    private static bool AdmiteReservas(Trayecto trayecto) =>
        trayecto.Publicado && trayecto.Salida > DateTimeOffset.UtcNow;

    private sealed record Resolucion(int SolicitudId, string Estado, int? GrupoId);
}
