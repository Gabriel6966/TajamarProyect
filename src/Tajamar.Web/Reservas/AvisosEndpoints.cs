using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Reservas;

internal static class AvisosEndpoints
{
    internal static async Task<IResult> ConsultarCierresAsync(
        ClaimsPrincipal usuario, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var avisos = await (
            from aviso in db.AvisosCierre
            join solicitud in db.Solicitudes on aviso.SolicitudId equals solicitud.Id
            where aviso.DestinatarioId == usuarioId
            orderby aviso.Id descending
            select new ConsultaCierre(aviso.Id, aviso.SolicitudId, solicitud.TrayectoId, aviso.CreadoEn))
            .ToListAsync(cancellationToken);

        return Results.Ok(avisos);
    }
}

internal sealed record ConsultaCierre(int Id, int SolicitudId, int TrayectoId, DateTimeOffset CreadoEn);
