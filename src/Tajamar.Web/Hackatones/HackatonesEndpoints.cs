using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Hackatones;

// Descripción, resultados, galería y enlaces.
internal static class HackatonesEndpoints
{
    internal static void MapHackatones(this IEndpointRouteBuilder app)
    {
        var hackatones = app.MapGroup("/api/hackatones").RequireAuthorization(Permisos.UsuarioActivo);
        hackatones.MapGet("", ListarAsync);
        hackatones.MapGet("/{hackatonId:int}", ConsultarAsync);
        hackatones.MapGet("/{hackatonId:int}/mi-participacion", MiParticipacionAsync);
        hackatones.MapGet("/{hackatonId:int}/equipos", EquiposEndpoints.ListarAsync);
        hackatones.MapPost("/{hackatonId:int}/equipos", EquiposEndpoints.CrearAsync);
        hackatones.MapPost("/{hackatonId:int}/equipos/{equipoId:int}/baja", EquiposEndpoints.AbandonarAsync);
        hackatones.MapGet("/{hackatonId:int}/resultados", ResultadosEndpoints.ConsultarAsync);
        hackatones.MapPost("/{hackatonId:int}/resultados", ResultadosEndpoints.PublicarAsync);

        var solicitudes = hackatones.MapGroup("/{hackatonId:int}/equipos/{equipoId:int}/solicitudes");
        solicitudes.MapGet("", SolicitudesEquipoEndpoints.ListarAsync);
        solicitudes.MapPost("", SolicitudesEquipoEndpoints.CrearAsync);
        solicitudes.MapPost("/{solicitudId:int}/aceptar", SolicitudesEquipoEndpoints.AceptarAsync);
        solicitudes.MapPost("/{solicitudId:int}/rechazar", SolicitudesEquipoEndpoints.RechazarAsync);
        solicitudes.MapPost("/{solicitudId:int}/retirar", SolicitudesEquipoEndpoints.RetirarAsync);
    }

    // Devuelve el hackatón con su ficha de evento vinculada, sus reglas, las plazas
    // globales libres y la lista de equipos con sus vacantes y habilidades buscadas.
    private static async Task<IResult> ConsultarAsync(
        int hackatonId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var hackaton = await db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => new
            {
                h.Id,
                h.EventoId,
                h.OrganizadorId,
                h.Descripcion,
                h.MinMiembrosEquipo,
                h.MaxMiembrosEquipo,
                h.AforoTotalParticipantes,
                h.FechaLimiteInscripcion,
                h.Estado
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (hackaton is null)
        {
            return Results.NotFound();
        }

        var ficha = await db.Eventos
            .Where(e => e.Id == hackaton.EventoId)
            .Select(e => new FichaVinculada(e.Id, e.Nombre, e.Direccion, e.FechaHora, e.Web, e.EsHackaton))
            .SingleAsync(cancellationToken);

        var ocupadas = await db.MiembrosEquipo.CountAsync(
            m => m.HackatonId == hackatonId && m.Estado == EstadoMiembroEquipo.Activo, cancellationToken);
        var equipos = await EquiposEndpoints.ProyectarAsync(
            db, db.Equipos.Where(e => e.HackatonId == hackatonId), cancellationToken);
        var resultados = await ResultadosEndpoints.ProyectarAsync(db, hackatonId, cancellationToken);

        return Results.Ok(new HackatonDetalle(
            hackaton.Id, hackaton.EventoId, hackaton.OrganizadorId, hackaton.Descripcion,
            hackaton.MinMiembrosEquipo, hackaton.MaxMiembrosEquipo, hackaton.AforoTotalParticipantes,
            hackaton.AforoTotalParticipantes is { } aforo ? aforo - ocupadas : null,
            hackaton.FechaLimiteInscripcion, hackaton.Estado.ToString(), ficha, equipos, resultados));
    }

    // Lista los hackatones con los datos de su evento vinculado. Con eventoId devuelve solo los
    // de ese evento, lo que permite enlazar desde la ficha del evento a su hackatón.
    private static async Task<IResult> ListarAsync(
        int? eventoId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var consulta = db.Hackatones.AsNoTracking();
        if (eventoId is { } vinculado)
        {
            consulta = consulta.Where(h => h.EventoId == vinculado);
        }

        var filas = await consulta
            .OrderBy(h => h.FechaLimiteInscripcion).ThenBy(h => h.Id)
            .Select(h => new
            {
                h.Id,
                h.EventoId,
                h.Estado,
                h.FechaLimiteInscripcion,
                h.AforoTotalParticipantes,
                Ocupadas = db.MiembrosEquipo.Count(
                    m => m.HackatonId == h.Id && m.Estado == EstadoMiembroEquipo.Activo),
                Equipos = db.Equipos.Count(e => e.HackatonId == h.Id)
            })
            .ToListAsync(cancellationToken);
        if (filas.Count == 0)
        {
            return Results.Ok(Array.Empty<HackatonResumen>());
        }

        var eventoIds = filas.Select(f => f.EventoId).Distinct().ToArray();
        var fichas = await db.Eventos
            .Where(e => eventoIds.Contains(e.Id))
            .Select(e => new FichaVinculada(e.Id, e.Nombre, e.Direccion, e.FechaHora, e.Web, e.EsHackaton))
            .ToDictionaryAsync(e => e.Id, cancellationToken);

        return Results.Ok(filas.Select(f =>
        {
            var ficha = fichas[f.EventoId];
            return new HackatonResumen(
                f.Id, f.EventoId, ficha.Nombre, ficha.Direccion, ficha.FechaHora, ficha.EsHackaton,
                f.Estado.ToString(), f.FechaLimiteInscripcion,
                f.AforoTotalParticipantes is { } aforo ? aforo - f.Ocupadas : null, f.Equipos);
        }).ToArray());
    }

    // Estado del usuario actual en el hackatón: su equipo activo (si lo tiene) y sus solicitudes
    // pendientes. La ficha decide con esto qué botones mostrar (unirse, retirar, salir).
    private static async Task<IResult> MiParticipacionAsync(
        int hackatonId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Hackatones.AnyAsync(h => h.Id == hackatonId, cancellationToken))
        {
            return Results.NotFound();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);

        // El índice único filtrado deja como mucho un equipo activo por usuario y hackatón.
        var propio = await db.MiembrosEquipo
            .Where(m => m.HackatonId == hackatonId && m.UsuarioId == usuarioId &&
                m.Estado == EstadoMiembroEquipo.Activo)
            .Select(m => new { m.EquipoId, m.Rol })
            .SingleOrDefaultAsync(cancellationToken);

        EquipoPropio? equipo = null;
        if (propio is not null)
        {
            var nombre = await db.Equipos
                .Where(e => e.Id == propio.EquipoId)
                .Select(e => e.Nombre)
                .SingleAsync(cancellationToken);
            equipo = new EquipoPropio(
                propio.EquipoId, nombre, hackatonId, propio.Rol.ToString(),
                propio.Rol == RolMiembroEquipo.Capitan);
        }

        var solicitudes = await db.SolicitudesEquipo
            .Where(s => s.UsuarioId == usuarioId && s.Estado == EstadoSolicitudEquipo.Pendiente &&
                db.Equipos.Any(e => e.Id == s.EquipoId && e.HackatonId == hackatonId))
            .OrderBy(s => s.CreadaEn).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.EquipoId, s.CreadaEn })
            .ToListAsync(cancellationToken);

        var equipoIds = solicitudes.Select(s => s.EquipoId).Distinct().ToArray();
        var nombres = await db.Equipos
            .Where(e => equipoIds.Contains(e.Id))
            .Select(e => new { e.Id, e.Nombre })
            .ToDictionaryAsync(e => e.Id, e => e.Nombre, cancellationToken);

        return Results.Ok(new MiParticipacion(equipo, solicitudes.Select(s => new SolicitudPropia(
            s.Id, s.EquipoId, nombres.GetValueOrDefault(s.EquipoId, string.Empty), s.CreadaEn)).ToArray()));
    }
}

// Ficha de evento vinculada al hackatón: la fecha y el lugar viven en el evento base.
internal sealed record FichaVinculada(
    int Id, string Nombre, string Direccion, DateTimeOffset FechaHora, string? Web, bool EsHackaton);

// Detalle consultable del hackatón: reglas, plazas globales libres, equipos, ficha vinculada y
// la clasificación final una vez publicada.
internal sealed record HackatonDetalle(
    int Id, int EventoId, int OrganizadorId, string? Descripcion, int MinMiembrosEquipo, int MaxMiembrosEquipo,
    int? AforoTotalParticipantes, int? PlazasLibres, DateTimeOffset FechaLimiteInscripcion, string Estado,
    FichaVinculada Ficha, IReadOnlyList<EquipoVista> Equipos, IReadOnlyList<ResultadoVista> Resultados);

// Fila del listado de hackatones: datos del evento vinculado, estado, plazas libres y equipos.
internal sealed record HackatonResumen(
    int Id, int EventoId, string Nombre, string Direccion, DateTimeOffset FechaHora, bool EsHackaton,
    string Estado, DateTimeOffset FechaLimiteInscripcion, int? PlazasLibres, int Equipos);

// Equipo activo del usuario actual dentro del hackatón y si ejerce de capitán.
internal sealed record EquipoPropio(int EquipoId, string Nombre, int HackatonId, string Rol, bool EsCapitan);

// Solicitud pendiente propia, para poder retirarla desde la ficha.
internal sealed record SolicitudPropia(int Id, int EquipoId, string EquipoNombre, DateTimeOffset CreadaEn);

// Participación del usuario actual en el hackatón: su equipo (si lo tiene) y sus solicitudes vivas.
internal sealed record MiParticipacion(EquipoPropio? Equipo, IReadOnlyList<SolicitudPropia> Solicitudes);
