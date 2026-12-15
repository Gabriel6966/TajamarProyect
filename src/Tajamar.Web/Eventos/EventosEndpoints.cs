using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Notificaciones;

namespace Tajamar.Web.Eventos;

internal static class EventosEndpoints
{
    internal static void MapEventos(this IEndpointRouteBuilder app)
    {
        var eventos = app.MapGroup("/api/eventos").RequireAuthorization(Permisos.UsuarioActivo);
        eventos.MapGet("", ListarAsync);
        eventos.MapGet("/avisos", AvisosEventoEndpoints.ListarAsync);
        eventos.MapGet("/{eventoId:int}", ConsultarAsync);
        eventos.MapPost("", CrearAsync);
        eventos.MapPut("/{eventoId:int}", EditarAsync);
        eventos.MapPost("/{eventoId:int}/cancelar", CancelarAsync);
        eventos.MapPut("/{eventoId:int}/asistencia", AsistenciaEndpoints.ApuntarseAsync);
        eventos.MapDelete("/{eventoId:int}/asistencia", AsistenciaEndpoints.BorrarseAsync);
        app.MapAgenda();
        app.MapTelegram();
        app.MapPush();
    }

    private static async Task<IResult> ListarAsync(
        DateTimeOffset? desde, DateTimeOffset? hasta, HttpContext http, TajamarDbContext db,
        CancellationToken cancellationToken)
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

        var ordenados = consulta.OrderBy(e => e.FechaHora).ThenBy(e => e.Id);
        return Results.Ok(await ConAsistencia(db, ordenados, AccesoDesarrollo.ObtenerUsuarioId(http.User))
            .ToListAsync(cancellationToken));
    }

    private static async Task<IResult> ConsultarAsync(
        int eventoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var evento = await ConAsistencia(
                db, db.Eventos.Where(e => e.Id == eventoId), AccesoDesarrollo.ObtenerUsuarioId(http.User))
            .SingleOrDefaultAsync(cancellationToken);
        return evento is null ? Results.NotFound() : Results.Ok(evento);
    }

    private static async Task<IResult> CrearAsync(
        NuevoEvento nuevo, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await TokenValidoAsync(http))
        {
            return TokenNoValido();
        }

        var evento = new Evento
        {
            CreadorId = AccesoDesarrollo.ObtenerUsuarioId(http.User),
            Nombre = string.Empty,
            Direccion = string.Empty
        };
        if (Aplicar(evento, nuevo) is { } error)
        {
            return Results.BadRequest(new { Mensaje = error });
        }

        var posibleDuplicado = await HayPosibleDuplicadoAsync(db, evento, cancellationToken);
        db.Eventos.Add(evento);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/eventos/{evento.Id}", new EventoGuardado(evento, posibleDuplicado));
    }

    private static async Task<IResult> EditarAsync(
        int eventoId, NuevoEvento cambios, HttpContext http, TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        var (evento, rechazo) = await BuscarPropioAsync(eventoId, http, db, cancellationToken);
        if (evento is null)
        {
            return rechazo!;
        }

        var fechaAnterior = evento.FechaHora;
        if (Aplicar(evento, cambios) is { } error)
        {
            return Results.BadRequest(new { Mensaje = error });
        }

        var posibleDuplicado = await HayPosibleDuplicadoAsync(db, evento, cancellationToken);
        if (evento.FechaHora != fechaAnterior)
        {
            await AvisosEventoEndpoints.AvisarAsync(db, evento, TipoAvisoEvento.CambioHora, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new EventoGuardado(evento, posibleDuplicado));
    }

    // Cancelar conserva el registro y sus asistencias.
    private static async Task<IResult> CancelarAsync(
        int eventoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var (evento, rechazo) = await BuscarPropioAsync(eventoId, http, db, cancellationToken);
        if (evento is null)
        {
            return rechazo!;
        }

        evento.Cancelado = true;
        await AvisosEventoEndpoints.AvisarAsync(db, evento, TipoAvisoEvento.Cancelacion, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    // Solo quien creó el evento puede editarlo o cancelarlo, también si es administrador.
    private static async Task<(Evento? Evento, IResult? Rechazo)> BuscarPropioAsync(
        int eventoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await TokenValidoAsync(http))
        {
            return (null, TokenNoValido());
        }

        var evento = await db.Eventos.SingleOrDefaultAsync(e => e.Id == eventoId, cancellationToken);
        if (evento is null)
        {
            return (null, Results.NotFound());
        }

        // StatusCode y no Forbid: responde 403 con cualquiera de los dos accesos.
        if (evento.CreadorId != AccesoDesarrollo.ObtenerUsuarioId(http.User))
        {
            return (null, Results.StatusCode(StatusCodes.Status403Forbidden));
        }

        return evento.Cancelado
            ? (null, Results.Conflict(new { Mensaje = "El evento está cancelado." }))
            : (evento, null);
    }

    // Valida los datos y, si son correctos, los copia al evento. Devuelve el error si no lo son.
    private static string? Aplicar(Evento evento, NuevoEvento datos)
    {
        var nombre = datos.Nombre?.Trim();
        var direccion = datos.Direccion?.Trim();
        var web = string.IsNullOrWhiteSpace(datos.Web) ? null : datos.Web.Trim();

        if (string.IsNullOrEmpty(nombre) || nombre.Length > 200 ||
            string.IsNullOrEmpty(direccion) || direccion.Length > 300 ||
            datos.FechaHora is not { } fechaHora)
        {
            return "Nombre, dirección y fecha son obligatorios.";
        }

        if (web is null && !datos.EsHackaton)
        {
            return "La web es obligatoria en los eventos.";
        }

        if (web is not null && !EsWebValida(web))
        {
            return "La web debe empezar por http o https.";
        }

        if (datos.Latitud.HasValue != datos.Longitud.HasValue ||
            datos.Latitud is < -90 or > 90 || datos.Longitud is < -180 or > 180)
        {
            return "Las coordenadas no son válidas.";
        }

        evento.Nombre = nombre;
        evento.Direccion = direccion;
        evento.FechaHora = fechaHora;
        evento.Web = web;
        evento.EsHackaton = datos.EsHackaton;
        evento.Latitud = datos.Latitud;
        evento.Longitud = datos.Longitud;
        return null;
    }

    // El duplicado avisa, pero no impide guardar.
    private static async Task<bool> HayPosibleDuplicadoAsync(
        TajamarDbContext db, Evento evento, CancellationToken cancellationToken)
    {
        if (evento.Web is null)
        {
            return false;
        }

        var (inicio, fin) = DiaEnMadrid(evento.FechaHora);
        return await db.Eventos.AnyAsync(
            e => e.Id != evento.Id && !e.Cancelado && e.Web == evento.Web &&
                e.FechaHora >= inicio && e.FechaHora < fin,
            cancellationToken);
    }

    // Con el acceso real la sesión va en una cookie y hay que comprobar el token CSRF.
    internal static async Task<bool> TokenValidoAsync(HttpContext http)
    {
        var antiforgery = http.RequestServices.GetService<IAntiforgery>();
        return antiforgery is null || await antiforgery.IsRequestValidAsync(http);
    }

    internal static IResult TokenNoValido() =>
        Results.BadRequest(new { Mensaje = "Falta el token de seguridad o no es válido." });

    // Un evento queda finalizado al acabar su día en Madrid: todo lo anterior a hoy.
    internal static DateTimeOffset InicioDeHoy() => DiaEnMadrid(DateTimeOffset.UtcNow).Inicio;

    // El contador se calcula contando asistencias; no se guarda aparte.
    private static IQueryable<EventoDetalle> ConAsistencia(
        TajamarDbContext db, IQueryable<Evento> eventos, int usuarioId)
    {
        var hoy = InicioDeHoy();
        return eventos.Select(e => new EventoDetalle(
            e.Id, e.CreadorId, e.Nombre, e.Direccion, e.FechaHora, e.Web, e.EsHackaton,
            e.Latitud, e.Longitud, e.Finalizado || e.FechaHora < hoy, e.Cancelado,
            db.Asistencias.Count(a => a.EventoId == e.Id),
            db.Asistencias.Any(a => a.EventoId == e.Id && a.UsuarioId == usuarioId),
            e.CreadorId == usuarioId));
    }

    internal static bool EsWebValida(string web) =>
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

    private sealed record EventoDetalle(
        int Id, int CreadorId, string Nombre, string Direccion, DateTimeOffset FechaHora, string? Web,
        bool EsHackaton, decimal? Latitud, decimal? Longitud, bool Finalizado, bool Cancelado,
        int Asistentes, bool Asisto, bool EsMio);

    private sealed record EventoGuardado(Evento Evento, bool PosibleDuplicado);
}
