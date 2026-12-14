using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Conversaciones;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Moderacion;

internal static class BloqueosEndpoints
{
    internal static void MapearBloqueos(RouteGroupBuilder api, bool accesoReal)
    {
        api.MapGet("/bloqueos", ListarAsync);
        api.MapGet("/conversaciones/ocultas", ListarOcultasAsync);
        var bloquear = api.MapPut("/conversaciones/{conversacionId:int}/bloqueo", BloquearAsync);
        var quitar = api.MapDelete("/bloqueos/{usuarioId:int}", QuitarAsync);
        var ocultar = api.MapPut("/conversaciones/{conversacionId:int}/oculta", OcultarAsync);
        var consentir = api.MapPut("/trayectos/{trayectoId:int}/consentimientos-bloqueo", ConsentirAsync);
        if (accesoReal)
        {
            bloquear.AddEndpointFilter(AccesoEndpoints.ExigirCsrfAsync);
            quitar.AddEndpointFilter(AccesoEndpoints.ExigirCsrfAsync);
            ocultar.AddEndpointFilter(AccesoEndpoints.ExigirCsrfAsync);
            consentir.AddEndpointFilter(AccesoEndpoints.ExigirCsrfAsync);
        }
    }

    private static async Task<IResult> ListarAsync(HttpContext http, ClaimsPrincipal principal, TajamarDbContext db,
        RegistroBloqueos registro, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (Usuario.DesdeSesion(principal) is not { } actor)
        {
            return Results.Unauthorized();
        }

        var ids = await registro.ListarPropiosAsync(actor.Id, cancellationToken);
        var personas = await db.UsuariosPrueba.Where(u => ids.Contains(u.Id)).OrderBy(u => u.Nombre).ThenBy(u => u.Id)
            .Select(u => new { UsuarioId = u.Id, u.Nombre }).ToListAsync(cancellationToken);
        return Results.Ok(personas);
    }

    private static async Task<IResult> ListarOcultasAsync(HttpContext http, ClaimsPrincipal principal,
        RegistroBloqueos registro, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (Usuario.DesdeSesion(principal) is not { } actor)
        {
            return Results.Unauthorized();
        }

        return Results.Ok(await registro.OcultasAsync(actor.Id, cancellationToken));
    }

    private static Task<IResult> BloquearAsync(int conversacionId, HttpContext http, ClaimsPrincipal principal,
        TajamarDbContext db, RegistroBloqueos registro, CancellationToken cancellationToken) =>
        CambiarPrivadoAsync(conversacionId, http, principal, db, registro, ocultar: false, cancellationToken);

    private static Task<IResult> OcultarAsync(int conversacionId, HttpContext http, ClaimsPrincipal principal,
        TajamarDbContext db, RegistroBloqueos registro, CancellationToken cancellationToken) =>
        CambiarPrivadoAsync(conversacionId, http, principal, db, registro, ocultar: true, cancellationToken);

    private static async Task<IResult> CambiarPrivadoAsync(int conversacionId, HttpContext http, ClaimsPrincipal principal,
        TajamarDbContext db, RegistroBloqueos registro, bool ocultar, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (Usuario.DesdeSesion(principal) is not { } actor)
        {
            return Results.Unauthorized();
        }

        var chat = await ConversacionesEndpoints.PrivadoParaAsync(db, actor.Id, conversacionId, cancellationToken);
        if (chat is null)
        {
            return Results.NotFound();
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await db.BloquearTrayectoAsync(chat.TrayectoId, cancellationToken) is null ||
            await ConversacionesEndpoints.PrivadoParaAsync(db, actor.Id, conversacionId, cancellationToken) != chat)
        {
            return Results.NotFound();
        }

        if (!await ReglasBloqueo.BloquearCuentasAsync(db, actor.Id, [chat.OtroId], cancellationToken))
        {
            return Results.Forbid();
        }

        if (ocultar)
        {
            await registro.OcultarAsync(actor.Id, conversacionId, cancellationToken);
        }
        else
        {
            await registro.GuardarAsync(actor.Id, chat.OtroId, cancellationToken);
        }

        await transaccion.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> QuitarAsync(int usuarioId, HttpContext http, ClaimsPrincipal principal,
        TajamarDbContext db, RegistroBloqueos registro, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (Usuario.DesdeSesion(principal) is not { } actor)
        {
            return Results.Unauthorized();
        }

        if (usuarioId <= 0 || usuarioId == actor.Id)
        {
            return Results.NotFound();
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await ReglasBloqueo.BloquearCuentasAsync(db, actor.Id, [usuarioId], cancellationToken))
        {
            return Results.Forbid();
        }

        await registro.QuitarAsync(actor.Id, usuarioId, cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ConsentirAsync(int trayectoId, ConfirmacionAviso solicitud, HttpContext http,
        ClaimsPrincipal principal, TajamarDbContext db, RegistroBloqueos registro, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (Usuario.DesdeSesion(principal) is not { } actor)
        {
            return Results.Unauthorized();
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);
        if (trayecto is null || !trayecto.Publicado || trayecto.Cancelado || trayecto.Salida <= DateTimeOffset.UtcNow ||
            trayecto.ConductorId == actor.Id)
        {
            return Results.NotFound();
        }

        if (!await db.Solicitudes.AnyAsync(s => s.TrayectoId == trayectoId && s.ViajeroId == actor.Id &&
                s.Estado == EstadoSolicitud.Pendiente, cancellationToken))
        {
            return Results.NotFound();
        }

        var coincidencias = await ReglasBloqueo.CoincidenciasPropiasAsync(registro, db, actor.Id, trayectoId,
            solicitudPendiente: true, cancellationToken);
        if (!await ReglasBloqueo.BloquearCuentasAsync(db, actor.Id, coincidencias.Select(b => b.BloqueadoId),
                cancellationToken))
        {
            return Results.Forbid();
        }

        coincidencias = await ReglasBloqueo.CoincidenciasPropiasAsync(registro, db, actor.Id, trayectoId,
            solicitudPendiente: true, cancellationToken);
        if (coincidencias.Length > 0 && !await ReglasBloqueo.ConfirmarAvisoAsync(http, registro, actor.Id,
                trayectoId, coincidencias, solicitud.Aviso, cancellationToken))
        {
            return ReglasBloqueo.InteraccionNoDisponible();
        }

        await transaccion.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private sealed record ConfirmacionAviso(string? Aviso);

}
