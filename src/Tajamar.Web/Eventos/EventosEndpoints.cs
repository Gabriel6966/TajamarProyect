using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Eventos;

internal static class EventosEndpoints
{
    internal static void MapEventos(this IEndpointRouteBuilder app)
    {
        var eventos = app.MapGroup("/api/eventos").RequireAuthorization(Permisos.UsuarioActivo);
        eventos.MapGet("", ListarAsync);
        eventos.MapGet("/{eventoId:int}", ConsultarAsync);
        eventos.MapPost("", CrearAsync);
    }

    private static async Task<IResult> ListarAsync(
        DateTimeOffset? desde, DateTimeOffset? hasta, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (desde > hasta)
        {
            return Results.BadRequest(new { Mensaje = "El inicio del periodo no puede ser posterior al final." });
        }

        var consulta = db.Eventos.AsNoTracking();
        if (desde.HasValue)
        {
            consulta = consulta.Where(e => e.FechaHora >= desde.Value);
        }

        if (hasta.HasValue)
        {
            consulta = consulta.Where(e => e.FechaHora < hasta.Value);
        }

        return Results.Ok(await consulta.OrderBy(e => e.FechaHora).ThenBy(e => e.Id).ToListAsync(cancellationToken));
    }

    private static async Task<IResult> ConsultarAsync(
        int eventoId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var evento = await db.Eventos.AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == eventoId, cancellationToken);
        return evento is null ? Results.NotFound() : Results.Ok(evento);
    }

    private static async Task<IResult> CrearAsync(
        NuevoEvento nuevo, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        // Con el acceso real la sesión va en una cookie y hay que comprobar el token CSRF.
        var antiforgery = http.RequestServices.GetService<IAntiforgery>();
        if (antiforgery is not null && !await antiforgery.IsRequestValidAsync(http))
        {
            return Results.BadRequest(new { Mensaje = "Falta el token de seguridad o no es válido." });
        }

        var nombre = nuevo.Nombre?.Trim();
        var direccion = nuevo.Direccion?.Trim();
        var web = string.IsNullOrWhiteSpace(nuevo.Web) ? null : nuevo.Web.Trim();

        if (string.IsNullOrEmpty(nombre) || nombre.Length > 200 ||
            string.IsNullOrEmpty(direccion) || direccion.Length > 300 ||
            nuevo.FechaHora is not { } fechaHora)
        {
            return Results.BadRequest(new { Mensaje = "Nombre, dirección y fecha son obligatorios." });
        }

        if (web is null && !nuevo.EsHackaton)
        {
            return Results.BadRequest(new { Mensaje = "La web es obligatoria en los eventos." });
        }

        if (web is not null && !EsWebValida(web))
        {
            return Results.BadRequest(new { Mensaje = "La web debe empezar por http o https." });
        }

        if (nuevo.Latitud.HasValue != nuevo.Longitud.HasValue ||
            nuevo.Latitud is < -90 or > 90 || nuevo.Longitud is < -180 or > 180)
        {
            return Results.BadRequest(new { Mensaje = "Las coordenadas no son válidas." });
        }

        // El duplicado avisa, pero no impide publicar.
        var posibleDuplicado = false;
        if (web is not null)
        {
            var (inicio, fin) = DiaEnMadrid(fechaHora);
            posibleDuplicado = await db.Eventos.AnyAsync(
                e => !e.Cancelado && e.Web == web && e.FechaHora >= inicio && e.FechaHora < fin,
                cancellationToken);
        }

        var evento = new Evento
        {
            CreadorId = AccesoDesarrollo.ObtenerUsuarioId(http.User),
            Nombre = nombre,
            Direccion = direccion,
            FechaHora = fechaHora,
            Web = web,
            EsHackaton = nuevo.EsHackaton,
            Latitud = nuevo.Latitud,
            Longitud = nuevo.Longitud
        };
        db.Eventos.Add(evento);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/eventos/{evento.Id}", new EventoCreado(evento, posibleDuplicado));
    }

    private static bool EsWebValida(string web) =>
        web.Length <= 500 && Uri.TryCreate(web, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static (DateTimeOffset Inicio, DateTimeOffset Fin) DiaEnMadrid(DateTimeOffset instante)
    {
        var madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        var dia = TimeZoneInfo.ConvertTime(instante, madrid).Date;
        DateTimeOffset Medianoche(DateTime fecha) => new(fecha, madrid.GetUtcOffset(fecha));
        return (Medianoche(dia), Medianoche(dia.AddDays(1)));
    }

    internal sealed record NuevoEvento(
        string? Nombre,
        string? Direccion,
        DateTimeOffset? FechaHora,
        string? Web,
        bool EsHackaton,
        decimal? Latitud,
        decimal? Longitud);

    private sealed record EventoCreado(Evento Evento, bool PosibleDuplicado);
}
