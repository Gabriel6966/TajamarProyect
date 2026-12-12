using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Eventos;

internal static class AsistenciaEndpoints
{
    internal static async Task<IResult> ApuntarseAsync(
        int eventoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var evento = await db.Eventos.AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == eventoId, cancellationToken);
        if (evento is null)
        {
            return Results.NotFound();
        }

        if (evento.Cancelado || evento.Finalizado || evento.FechaHora < EventosEndpoints.InicioDeHoy())
        {
            return Results.Conflict(new { Mensaje = "El evento está cancelado o ha finalizado." });
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var suyas = db.Asistencias.Where(a => a.EventoId == eventoId && a.UsuarioId == usuarioId);
        if (!await suyas.AnyAsync(cancellationToken))
        {
            db.Asistencias.Add(new Asistencia { EventoId = eventoId, UsuarioId = usuarioId });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // Otro envío simultáneo ya la guardó.
            }
        }

        return await ResumenAsync(db, eventoId, asisto: true, cancellationToken);
    }

    internal static async Task<IResult> BorrarseAsync(
        int eventoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        if (!await db.Eventos.AnyAsync(e => e.Id == eventoId, cancellationToken))
        {
            return Results.NotFound();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        await db.Asistencias.Where(a => a.EventoId == eventoId && a.UsuarioId == usuarioId)
            .ExecuteDeleteAsync(cancellationToken);

        return await ResumenAsync(db, eventoId, asisto: false, cancellationToken);
    }

    private static async Task<IResult> ResumenAsync(
        TajamarDbContext db, int eventoId, bool asisto, CancellationToken cancellationToken)
    {
        var asistentes = await db.Asistencias.CountAsync(a => a.EventoId == eventoId, cancellationToken);
        return Results.Ok(new ResumenAsistencia(asistentes, asisto));
    }

    private sealed record ResumenAsistencia(int Asistentes, bool Asisto);
}
