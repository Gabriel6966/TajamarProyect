using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Conversaciones;

internal static class ConversacionesEndpoints
{
    internal static async Task<IResult> ConsultarPrivadaAsync(
        int conversacionId, ClaimsPrincipal usuario, ReservasDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var privado = await db.Conversaciones
            .Where(c => c.Id == conversacionId && c.SolicitudId != null &&
                c.Miembros.Any(m => m.UsuarioId == usuarioId))
            .Select(c => new
            {
                c.Id,
                c.SolicitudId,
                c.EscrituraCerrada,
                Mensajes = db.Mensajes.Where(m => m.ConversacionId == c.Id)
                    .OrderBy(m => m.Id)
                    .Select(m => new { m.Id, m.AutorId, m.Texto, m.EnviadoEn })
                    .ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);

        return privado is null ? Results.NotFound() : Results.Ok(privado);
    }
}
