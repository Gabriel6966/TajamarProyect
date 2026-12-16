using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Eventos;

// Consultas agregadas para la pantalla «Mi agenda».
internal static class AgendaEndpoints
{
    internal static void MapAgenda(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/agenda/hackatones", ListarHackatonesAsync)
            .RequireAuthorization(Permisos.UsuarioActivo);
        app.MapGet("/api/agenda/viajes", ListarViajesAsync)
            .RequireAuthorization(Permisos.UsuarioActivo);
    }

    // Devuelve los trayectos del usuario actual: los que conduce y aquellos en los que tiene una
    // solicitud pendiente o aceptada. No incluye nombres de otras personas.
    private static async Task<IResult> ListarViajesAsync(
        HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);

        var comoPasajero = await db.Solicitudes
            .Where(s => s.ViajeroId == usuarioId &&
                (s.Estado == EstadoSolicitud.Pendiente || s.Estado == EstadoSolicitud.Aceptada))
            .Select(s => new { s.TrayectoId, s.Estado })
            .ToListAsync(cancellationToken);
        var estadoPorTrayecto = comoPasajero
            .GroupBy(s => s.TrayectoId)
            .ToDictionary(g => g.Key, g => g.Any(s => s.Estado == EstadoSolicitud.Aceptada)
                ? EstadoSolicitud.Aceptada
                : EstadoSolicitud.Pendiente);
        var idsPasajero = estadoPorTrayecto.Keys.ToArray();

        var confirmadas = db.ReservasConfirmadas;
        var trayectos = await db.Trayectos
            .Where(t => t.Publicado && (t.ConductorId == usuarioId || idsPasajero.Contains(t.Id)))
            .OrderBy(t => t.Salida).ThenBy(t => t.Id)
            .Take(200)
            .Select(t => new
            {
                t.Id,
                t.ConductorId,
                t.Salida,
                Sentido = t.Sentido.ToString(),
                t.EventoId,
                t.OrigenZona,
                t.Cancelado,
                EventoNombre = db.Eventos.Where(e => e.Id == t.EventoId).Select(e => e.Nombre).FirstOrDefault(),
                PlazasLibres = t.Capacidad - confirmadas.Count(s => s.TrayectoId == t.Id)
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(trayectos.Select(t =>
        {
            var esConductor = t.ConductorId == usuarioId;
            var estado = esConductor
                ? null
                : estadoPorTrayecto[t.Id] == EstadoSolicitud.Aceptada ? "Confirmado" : "Pendiente";
            return new ViajeAgendaItem(
                t.Id, t.Salida, t.Sentido, t.OrigenZona, t.EventoId, t.EventoNombre,
                t.Cancelado, esConductor ? "Conductor" : "Pasajero", estado, Math.Max(0, t.PlazasLibres));
        }).ToArray());
    }

    // Devuelve los hackatones en los que participa el usuario actual, ya sea por asistencia
    // confirmada al evento, pertenencia activa a un equipo o solicitud de unión pendiente.
    private static async Task<IResult> ListarHackatonesAsync(
        HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);

        var asistidosIds = await db.Asistencias
            .Where(a => a.UsuarioId == usuarioId &&
                db.Eventos.Any(e => e.Id == a.EventoId && e.EsHackaton))
            .Select(a => a.EventoId)
            .ToListAsync(cancellationToken);

        var membresias = await db.MiembrosEquipo
            .Where(m => m.UsuarioId == usuarioId && m.Estado == EstadoMiembroEquipo.Activo)
            .Select(m => new { m.HackatonId, m.EquipoId, m.Rol })
            .ToListAsync(cancellationToken);

        var solicitudes = await db.SolicitudesEquipo
            .Where(s => s.UsuarioId == usuarioId && s.Estado == EstadoSolicitudEquipo.Pendiente)
            .OrderBy(s => s.CreadaEn).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.EquipoId })
            .ToListAsync(cancellationToken);

        var equipoIds = membresias.Select(m => m.EquipoId)
            .Concat(solicitudes.Select(s => s.EquipoId))
            .Distinct()
            .ToArray();
        var equipos = equipoIds.Length == 0
            ? []
            : await db.Equipos
                .Where(e => equipoIds.Contains(e.Id))
                .Select(e => new { e.Id, e.HackatonId, e.Nombre })
                .ToDictionaryAsync(e => e.Id, cancellationToken);

        var hackatonIds = membresias.Select(m => m.HackatonId)
            .Concat(solicitudes.Where(s => equipos.ContainsKey(s.EquipoId)).Select(s => equipos[s.EquipoId].HackatonId))
            .Distinct()
            .ToArray();

        var ahora = DateTimeOffset.UtcNow;
        var hackatones = (hackatonIds.Length == 0 && asistidosIds.Count == 0)
            ? []
            : await db.Hackatones
                .Where(h => hackatonIds.Contains(h.Id) || asistidosIds.Contains(h.EventoId))
                .Select(h => new { h.Id, h.EventoId, h.Estado, h.FechaLimiteInscripcion })
                .ToListAsync(cancellationToken);

        var eventoIds = asistidosIds
            .Concat(hackatones.Select(h => h.EventoId))
            .Distinct()
            .ToArray();
        if (eventoIds.Length == 0)
        {
            return Results.Ok(Array.Empty<HackatonAgendaItem>());
        }

        var hoy = EventosEndpoints.InicioDeHoy();
        var eventos = await db.Eventos
            .Where(e => eventoIds.Contains(e.Id))
            .OrderBy(e => e.FechaHora).ThenBy(e => e.Id)
            .Select(e => new
            {
                e.Id,
                e.Nombre,
                e.Direccion,
                e.FechaHora,
                Finalizado = e.Finalizado || e.FechaHora < hoy,
                e.Cancelado
            })
            .ToListAsync(cancellationToken);

        var asistidos = asistidosIds.ToHashSet();
        var hackatonPorEvento = hackatones.ToDictionary(h => h.EventoId);
        var membresiaPorHackaton = membresias.ToDictionary(m => m.HackatonId);
        var solicitudesPorHackaton = solicitudes
            .Where(s => equipos.ContainsKey(s.EquipoId))
            .GroupBy(s => equipos[s.EquipoId].HackatonId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<SolicitudAgenda>)g
                    .Select(s => new SolicitudAgenda(s.Id, s.EquipoId, equipos[s.EquipoId].Nombre))
                    .ToArray());

        return Results.Ok(eventos.Select(e =>
        {
            hackatonPorEvento.TryGetValue(e.Id, out var hackaton);
            EquipoAgenda? equipo = null;
            IReadOnlyList<SolicitudAgenda> pendientes = [];

            if (hackaton is not null)
            {
                if (membresiaPorHackaton.TryGetValue(hackaton.Id, out var m) &&
                    equipos.TryGetValue(m.EquipoId, out var datosEquipo))
                {
                    equipo = new EquipoAgenda(
                        datosEquipo.Id, datosEquipo.Nombre, m.Rol.ToString(), m.Rol == RolMiembroEquipo.Capitan);
                }

                if (solicitudesPorHackaton.TryGetValue(hackaton.Id, out var lista))
                {
                    pendientes = lista;
                }
            }

            var estadoHackaton = hackaton is null
                ? null
                : InscripcionesHackaton.CalcularEstadoVisible(
                    hackaton.Estado, hackaton.FechaLimiteInscripcion, e.FechaHora, e.Finalizado, e.Cancelado,
                    ahora, hoy);

            return new HackatonAgendaItem(
                e.Id, e.Nombre, e.Direccion, e.FechaHora, e.Finalizado, e.Cancelado,
                hackaton?.Id, estadoHackaton, asistidos.Contains(e.Id),
                equipo, pendientes);
        }).ToArray());
    }
}

internal sealed record HackatonAgendaItem(
    int EventoId, string Nombre, string Direccion, DateTimeOffset FechaHora,
    bool Finalizado, bool Cancelado, int? HackatonId, string? HackatonEstado,
    bool Asisto, EquipoAgenda? Equipo, IReadOnlyList<SolicitudAgenda> Solicitudes);

internal sealed record EquipoAgenda(int EquipoId, string Nombre, string Rol, bool EsCapitan);

internal sealed record SolicitudAgenda(int Id, int EquipoId, string EquipoNombre);

internal sealed record ViajeAgendaItem(
    int TrayectoId, DateTimeOffset Salida, string Sentido, string? OrigenZona,
    int? EventoId, string? EventoNombre, bool Cancelado, string Rol, string? Estado, int PlazasLibres);
