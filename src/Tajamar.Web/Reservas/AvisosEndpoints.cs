using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Reservas;

internal static class AvisosEndpoints
{
    internal static void MapearIncorporaciones(this RouteGroupBuilder api, bool accesoReal)
    {
        var grupo = api.MapGroup("/avisos/trayectos");
        grupo.AddEndpointFilter((contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return siguiente(contexto);
        });
        grupo.MapGet("", ConsultarIncorporacionesAsync);
        var marcarLeido = grupo.MapPut("/{avisoId:int}/leido", MarcarIncorporacionLeidaAsync);
        if (accesoReal)
        {
            marcarLeido.AddEndpointFilter(AccesoEndpoints.ExigirCsrfAsync);
        }
    }

    private static async Task<IResult> ConsultarIncorporacionesAsync(
        int? antesDeId, ClaimsPrincipal usuario, TajamarDbContext db, CancellationToken cancellationToken)
    {
        const int tamanoPagina = 20;
        const string texto = "Un viajero al que has bloqueado se ha unido al trayecto.";
        if (antesDeId is <= 0)
        {
            return Results.BadRequest();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var propios = db.AvisosIncorporacionTrayecto.Where(aviso => aviso.DestinatarioId == usuarioId);
        if (antesDeId is { } cursor)
        {
            propios = propios.Where(aviso => aviso.Id < cursor);
        }

        var avisos = await (
            from aviso in propios
            join solicitud in db.Solicitudes on aviso.SolicitudId equals solicitud.Id
            orderby aviso.Id descending
            select new { aviso.Id, solicitud.TrayectoId, Texto = texto, aviso.CreadoEn, Leido = aviso.LeidoEn != null })
            .Take(tamanoPagina + 1).ToListAsync(cancellationToken);

        int? siguienteCursorId = null;
        if (avisos.Count > tamanoPagina)
        {
            avisos.RemoveAt(tamanoPagina);
            siguienteCursorId = avisos[^1].Id;
        }
        return Results.Ok(new { Avisos = avisos, SiguienteCursorId = siguienteCursorId });
    }

    private static async Task<IResult> MarcarIncorporacionLeidaAsync(
        int avisoId, ClaimsPrincipal usuario, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var ahora = DateTimeOffset.UtcNow;
        var filas = await db.AvisosIncorporacionTrayecto
            .Where(aviso => aviso.Id == avisoId && aviso.DestinatarioId == usuarioId)
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(aviso => aviso.LeidoEn, aviso => aviso.LeidoEn ?? ahora),
                cancellationToken);
        return filas == 0 ? Results.NotFound() : Results.NoContent();
    }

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
