using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Reservas;

internal static class TrayectosEndpoints
{
    internal static async Task<IResult> BuscarAsync(TajamarDbContext db, CancellationToken cancellationToken)
    {
        var ahora = DateTimeOffset.UtcNow;
        var confirmadas = db.ReservasConfirmadas;
        var disponibles = await db.Trayectos
            .Where(trayecto => trayecto.Publicado && trayecto.Salida > ahora)
            .Select(trayecto => new
            {
                trayecto.Id,
                trayecto.ConductorId,
                trayecto.Salida,
                PlazasLibres = trayecto.Capacidad - confirmadas.Count(s => s.TrayectoId == trayecto.Id)
            })
            .Where(trayecto => trayecto.PlazasLibres > 0)
            .OrderBy(trayecto => trayecto.Salida)
            .ThenBy(trayecto => trayecto.Id)
            .ToListAsync(cancellationToken);

        return Results.Ok(disponibles);
    }

    internal static async Task<IResult> ConsultarAsync(
        int trayectoId, ClaimsPrincipal usuario, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var confirmadas = db.ReservasConfirmadas.Where(s => s.TrayectoId == trayectoId);
        var trayecto = await db.Trayectos.Where(t => t.Id == trayectoId)
            .Select(t => new
            {
                t.Id,
                t.ConductorId,
                t.Salida,
                t.Publicado,
                PlazasLibres = t.Capacidad - confirmadas.Count(),
                EsParticipante = t.ConductorId == usuarioId || confirmadas.Any(s => s.ViajeroId == usuarioId),
                GrupoId = db.Conversaciones.Where(c => c.TrayectoId == t.Id).Select(c => (int?)c.Id).SingleOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (trayecto is null || (!trayecto.EsParticipante &&
            (!trayecto.Publicado || trayecto.Salida <= DateTimeOffset.UtcNow || trayecto.PlazasLibres <= 0)))
        {
            return Results.NotFound();
        }

        return Results.Ok(new
        {
            trayecto.Id,
            trayecto.ConductorId,
            trayecto.Salida,
            trayecto.PlazasLibres,
            GrupoId = trayecto.EsParticipante ? trayecto.GrupoId : null
        });
    }
}
