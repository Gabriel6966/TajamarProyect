using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Notificaciones;

internal static class PushEndpoints
{
    internal static void AddPush(this IServiceCollection servicios, IConfiguration configuracion)
    {
        var archivo = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TajaCar", "push.key");
        servicios.AddSingleton(new ClavesPush(configuracion["Push:ClavePrivada"], archivo));
        servicios.AddHttpClient<PushServicio>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
        servicios.AddHostedService<PushTrabajo>();
    }

    internal static void MapPush(this IEndpointRouteBuilder app)
    {
        var push = app.MapGroup("/api/push").RequireAuthorization(Permisos.UsuarioActivo);
        push.AddEndpointFilter((contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return siguiente(contexto);
        });
        push.MapGet("", (ClavesPush claves) => Results.Ok(new { Clave = claves.Publica }));
        push.MapPost("", ActivarAsync);
        push.MapPost("/estado", EstadoAsync);
        push.MapPost("/baja", DesactivarAsync);
        push.MapGet("/trayectos/entrega", AutorizarEntregaTrayectoAsync);
    }

    private static async Task<IResult> AutorizarEntregaTrayectoAsync(
        HttpContext http, IDataProtectionProvider proteccion, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!http.Request.IsHttps || Usuario.DesdeSesion(http.User) is not { } actor ||
            AccesoReal.ObtenerIdSesion(http.User) is not { } sesionId)
        {
            return Results.Forbid();
        }

        if (!http.Request.Headers.TryGetValue("X-Tajamar-Push", out var cabecera) || cabecera.Count != 1 ||
            cabecera[0] is not { Length: > 0 and <= 2048 } ticket)
        {
            return Results.NotFound();
        }

        string[] partes;
        try
        {
            partes = ProteccionPush.EntregaTrayecto(proteccion).Unprotect(ticket).Split(':', 2);
        }
        catch (Exception error) when (error is CryptographicException or FormatException)
        {
            return Results.NotFound();
        }

        if (partes.Length != 2 || !Guid.TryParseExact(partes[0], "D", out var vinculada) || vinculada != sesionId ||
            !int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var suscripcionId))
        {
            return Results.NotFound();
        }

        var ahora = DateTimeOffset.UtcNow;
        var disponible = await db.SuscripcionesPush.AnyAsync(s => s.Id == suscripcionId && s.UsuarioId == actor.Id &&
            s.SesionAccesoId == sesionId && s.MaterialNavegadorProtegido != null &&
            db.SesionesAcceso.Any(sesion =>
                sesion.Id == sesionId && sesion.UsuarioId == actor.Id && sesion.ExpiraEn > ahora), cancellationToken);
        return disponible ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> ActivarAsync(
        Dispositivo dispositivo, HttpContext http, IDataProtectionProvider proteccion, TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        if (!PushServicio.DireccionValida(dispositivo.Direccion))
        {
            return SuscripcionNoValida();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var sesionId = AccesoReal.ObtenerIdSesion(http.User);
        string? materialProtegido = null;
        if (sesionId is not null)
        {
            if (!http.Request.IsHttps ||
                CifradoPush.ValidarMaterial(dispositivo.Claves?.P256dh, dispositivo.Claves?.Auth) is not { } material)
            {
                return SuscripcionNoValida();
            }

            materialProtegido = ProteccionPush.MaterialNavegador(proteccion).Protect(material);
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var ahora = DateTimeOffset.UtcNow;
        if (sesionId is { } id && !await db.SesionesAcceso
                .FromSql($"SELECT * FROM [SesionesAcceso] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {id}")
                .AnyAsync(sesion => sesion.UsuarioId == usuarioId && sesion.ExpiraEn > ahora, cancellationToken))
        {
            return Results.Unauthorized();
        }

        var suscripcion = await db.SuscripcionesPush
            .FromSql($"SELECT * FROM [SuscripcionesPush] WITH (UPDLOCK, HOLDLOCK) WHERE [Direccion] = {dispositivo.Direccion}")
            .SingleOrDefaultAsync(cancellationToken);
        if (suscripcion is null)
        {
            db.SuscripcionesPush.Add(new SuscripcionPush
            {
                UsuarioId = usuarioId,
                Direccion = dispositivo.Direccion!,
                SesionAccesoId = sesionId,
                MaterialNavegadorProtegido = materialProtegido,
                CreadaEn = ahora
            });
        }
        else
        {
            if ((suscripcion.SesionAccesoId is not null && suscripcion.SesionAccesoId != sesionId) ||
                (sesionId is not null && suscripcion.UsuarioId != usuarioId))
            {
                return Results.Conflict(new { Mensaje = "La suscripción ya está vinculada a otra sesión." });
            }

            if (suscripcion.UsuarioId != usuarioId || suscripcion.SesionAccesoId != sesionId)
            {
                suscripcion.CreadaEn = ahora;
            }
            suscripcion.UsuarioId = usuarioId;
            suscripcion.SesionAccesoId = sesionId;
            suscripcion.MaterialNavegadorProtegido = materialProtegido;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> EstadoAsync(
        Dispositivo dispositivo, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var sesionId = AccesoReal.ObtenerIdSesion(http.User);
        var activo = await db.SuscripcionesPush.AnyAsync(
            s => s.Direccion == dispositivo.Direccion && s.UsuarioId == usuarioId && s.SesionAccesoId == sesionId,
            cancellationToken);
        return Results.Ok(new { Activo = activo });
    }

    private static async Task<IResult> DesactivarAsync(
        Dispositivo dispositivo, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var sesionId = AccesoReal.ObtenerIdSesion(http.User);
        await db.SuscripcionesPush
            .Where(s => s.Direccion == dispositivo.Direccion && s.UsuarioId == usuarioId &&
                (s.SesionAccesoId == null || s.SesionAccesoId == sesionId))
            .ExecuteDeleteAsync(cancellationToken);
        return Results.NoContent();
    }

    private static IResult SuscripcionNoValida() =>
        Results.BadRequest(new { Mensaje = "La suscripción no es válida." });

    internal sealed record Dispositivo(string? Direccion, ClavesDispositivo? Claves);
    internal sealed record ClavesDispositivo(string? P256dh, string? Auth);
}
