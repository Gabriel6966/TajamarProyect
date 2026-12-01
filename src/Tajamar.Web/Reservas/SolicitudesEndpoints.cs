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

        if (!trayecto.Publicado || trayecto.Salida <= DateTimeOffset.UtcNow)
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

        var plazasOcupadas = await solicitudes.CountAsync(s => s.Estado == EstadoSolicitud.Aceptada, cancellationToken);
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
}
