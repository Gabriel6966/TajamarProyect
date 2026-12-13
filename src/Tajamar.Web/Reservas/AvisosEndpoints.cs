using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Reservas;

internal static class AvisosEndpoints
{
    internal static async Task<IResult> ConsultarCierresAsync(
        HttpContext http, ClaimsPrincipal usuario, TajamarDbContext db, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var avisos = await Proyectar(db, db.AvisosCierre.Where(aviso => aviso.DestinatarioId == usuarioId))
            .ToListAsync(cancellationToken);

        return Results.Ok(avisos);
    }

    internal static IQueryable<ConsultaCierre> Proyectar(TajamarDbContext db, IQueryable<AvisoCierre> avisos) =>
        from aviso in avisos
        join solicitud in db.Solicitudes on aviso.SolicitudId equals solicitud.Id
        join trayecto in db.Trayectos on solicitud.TrayectoId equals trayecto.Id
        join viajero in db.UsuariosPrueba on solicitud.ViajeroId equals viajero.Id
        let bajaViajero = aviso.DestinatarioId == trayecto.ConductorId
        orderby aviso.Id descending
        select CrearConsulta(aviso.Id, aviso.SolicitudId, solicitud.TrayectoId, aviso.CreadoEn,
            bajaViajero, bajaViajero ? viajero.Nombre : null);

    private static ConsultaCierre CrearConsulta(int id, int solicitudId, int trayectoId, DateTimeOffset creadoEn,
        bool bajaViajero, string? nombre)
    {
        var visible = NombreVisibleUsuario.Normalizar(nombre);
        var sinIdentificar = bajaViajero && visible is null;
        return new ConsultaCierre(id, sinIdentificar ? null : solicitudId, sinIdentificar ? null : trayectoId,
            creadoEn, bajaViajero, visible);
    }
}

internal sealed record ConsultaCierre(int Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? SolicitudId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TrayectoId,
    DateTimeOffset CreadoEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool BajaViajero = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NombreViajeroDesactivado = null);
