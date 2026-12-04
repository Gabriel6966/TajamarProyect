using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Reservas;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Conversaciones;

internal static class ConversacionesEndpoints
{
    internal static async Task<IResult> ConsultarAsync(
        int conversacionId, ClaimsPrincipal usuario, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var conversacion = await DelParticipante(db, conversacionId, usuarioId)
            .Select(c => new
            {
                c.Id,
                c.SolicitudId,
                c.TrayectoId,
                c.EscrituraCerrada,
                Mensajes = db.Mensajes.Where(m => m.ConversacionId == c.Id)
                    .OrderBy(m => m.Id)
                    .Select(m => new { m.Id, m.AutorId, m.Texto, m.EnviadoEn })
                    .ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);

        return conversacion is null ? Results.NotFound() : Results.Ok(conversacion);
    }

    internal static async Task<IResult> EnviarAsync(
        int conversacionId, NuevoMensaje mensaje, ClaimsPrincipal usuario, TajamarDbContext db,
        ActualizacionesReservas actualizaciones, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var autorizadas = DelParticipante(db, conversacionId, usuarioId);
        var trayectoId = await autorizadas.Select(c => c.TrayectoId ?? (int?)c.Solicitud!.TrayectoId)
            .SingleOrDefaultAsync(cancellationToken);
        if (trayectoId is null)
        {
            return Results.NotFound();
        }

        // El cierre y los cambios de ocupantes toman el mismo bloqueo que los envíos.
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.BloquearTrayectoAsync(trayectoId.Value, cancellationToken) is null)
        {
            return Results.NotFound();
        }

        var conversacion = await autorizadas.SingleOrDefaultAsync(cancellationToken);
        if (conversacion is null)
        {
            return Results.NotFound();
        }

        if (conversacion.EscrituraCerrada)
        {
            return Results.Conflict(new { Mensaje = "La conversación está en modo de solo lectura." });
        }

        if (string.IsNullOrWhiteSpace(mensaje.Texto))
        {
            return Results.BadRequest(new { Mensaje = "Escribe un mensaje." });
        }

        var nuevo = new Mensaje { ConversacionId = conversacionId, AutorId = usuarioId, Texto = mensaje.Texto };
        db.Mensajes.Add(nuevo);
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        await actualizaciones.PublicarMensajeAsync(nuevo, conversacion.TrayectoId);

        return Results.Created($"/api/conversaciones/{conversacionId}", new
        {
            nuevo.Id,
            nuevo.AutorId,
            nuevo.Texto,
            nuevo.EnviadoEn
        });
    }

    private static IQueryable<Conversacion> DelParticipante(TajamarDbContext db, int conversacionId, int usuarioId) =>
        db.Conversaciones.Where(c => c.Id == conversacionId && c.Miembros.Any(m => m.UsuarioId == usuarioId));

    internal sealed record NuevoMensaje(string? Texto);
}
