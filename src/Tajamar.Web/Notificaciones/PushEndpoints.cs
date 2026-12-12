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
        // Sin registros de HttpClient y sin seguir redirecciones: la dirección viene de fuera.
        servicios.AddHttpClient<PushServicio>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        servicios.AddHostedService<PushTrabajo>();
    }

    internal static void MapPush(this IEndpointRouteBuilder app)
    {
        var push = app.MapGroup("/api/push").RequireAuthorization(Permisos.UsuarioActivo);
        push.MapGet("", (ClavesPush claves) => Results.Ok(new { Clave = claves.Publica }));
        push.MapPost("", ActivarAsync);
        push.MapPost("/estado", EstadoAsync);
        push.MapPost("/baja", DesactivarAsync);
    }

    private static async Task<IResult> ActivarAsync(
        Dispositivo dispositivo, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        if (!PushServicio.DireccionValida(dispositivo.Direccion))
        {
            return Results.BadRequest(new { Mensaje = "La suscripción no es válida." });
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var suscripcion = await db.SuscripcionesPush.SingleOrDefaultAsync(
            s => s.Direccion == dispositivo.Direccion, cancellationToken);
        if (suscripcion is null)
        {
            db.SuscripcionesPush.Add(new SuscripcionPush
            {
                UsuarioId = usuarioId,
                Direccion = dispositivo.Direccion!
            });
        }
        else if (suscripcion.UsuarioId != usuarioId)
        {
            // El mismo navegador, ahora con otra cuenta: solo recibe los de la última.
            suscripcion.UsuarioId = usuarioId;
            suscripcion.CreadaEn = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> EstadoAsync(
        Dispositivo dispositivo, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var activo = await db.SuscripcionesPush.AnyAsync(
            s => s.Direccion == dispositivo.Direccion && s.UsuarioId == usuarioId, cancellationToken);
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
        await db.SuscripcionesPush
            .Where(s => s.Direccion == dispositivo.Direccion && s.UsuarioId == usuarioId)
            .ExecuteDeleteAsync(cancellationToken);
        return Results.NoContent();
    }

    internal sealed record Dispositivo(string? Direccion);
}
