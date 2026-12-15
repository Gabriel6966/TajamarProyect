using System.Data;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Hackatones;

// Consulta, creación de ficha vinculada, participación y resultados.
internal static class HackatonesEndpoints
{
    internal static void MapHackatones(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/eventos/{eventoId:int}/hackaton", CrearDesdeEventoAsync)
            .RequireAuthorization(Permisos.UsuarioActivo);

        var hackatones = app.MapGroup("/api/hackatones").RequireAuthorization(Permisos.UsuarioActivo);
        hackatones.MapGet("", ListarAsync);
        hackatones.MapGet("/{hackatonId:int}", ConsultarAsync);
        hackatones.MapPut("/{hackatonId:int}", EditarAsync);
        hackatones.MapGet("/{hackatonId:int}/mi-participacion", MiParticipacionAsync);
        hackatones.MapGet("/{hackatonId:int}/equipos", EquiposEndpoints.ListarAsync);
        hackatones.MapPost("/{hackatonId:int}/equipos", EquiposEndpoints.CrearAsync);
        hackatones.MapPost("/{hackatonId:int}/equipos/{equipoId:int}/baja", EquiposEndpoints.AbandonarAsync);
        hackatones.MapGet("/{hackatonId:int}/resultados", ResultadosEndpoints.ConsultarAsync);
        hackatones.MapPost("/{hackatonId:int}/resultados", ResultadosEndpoints.PublicarAsync);
        GaleriaEndpoints.MapGaleria(hackatones);

        var solicitudes = hackatones.MapGroup("/{hackatonId:int}/equipos/{equipoId:int}/solicitudes");
        solicitudes.MapGet("", SolicitudesEquipoEndpoints.ListarAsync);
        solicitudes.MapPost("", SolicitudesEquipoEndpoints.CrearAsync);
        solicitudes.MapPost("/{solicitudId:int}/aceptar", SolicitudesEquipoEndpoints.AceptarAsync);
        solicitudes.MapPost("/{solicitudId:int}/rechazar", SolicitudesEquipoEndpoints.RechazarAsync);
        solicitudes.MapPost("/{solicitudId:int}/retirar", SolicitudesEquipoEndpoints.RetirarAsync);
    }

    // Crea la ficha de hackatón vinculada a un evento marcado como hackatón. Solo su creador puede
    // configurarla, y cada evento admite una única ficha de hackatón.
    private static async Task<IResult> CrearDesdeEventoAsync(
        int eventoId, NuevoHackaton peticion, HttpContext http, TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        if (!await Permisos.EstaActivoAsync(db, usuarioId, cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var evento = await db.Eventos
            .Where(e => e.Id == eventoId)
            .Select(e => new { e.Id, e.CreadorId, e.EsHackaton, e.FechaHora, e.Finalizado, e.Cancelado })
            .SingleOrDefaultAsync(cancellationToken);
        if (evento is null)
        {
            return Results.NotFound();
        }

        if (evento.CreadorId != usuarioId)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        if (!evento.EsHackaton)
        {
            return Results.BadRequest(new { Mensaje = "El evento debe estar marcado como hackatón." });
        }

        if (evento.Cancelado || evento.Finalizado || evento.FechaHora < EventosEndpoints.InicioDeHoy())
        {
            return Results.Conflict(new { Mensaje = "El evento ya está finalizado o cancelado." });
        }

        var descripcion = string.IsNullOrWhiteSpace(peticion.Descripcion) ? null : peticion.Descripcion.Trim();
        var minimo = peticion.MinMiembrosEquipo ?? 1;
        var maximo = peticion.MaxMiembrosEquipo ?? 5;
        var fechaLimite = peticion.FechaLimiteInscripcion ?? evento.FechaHora;

        if (descripcion is { Length: > 2000 })
        {
            return Results.BadRequest(new { Mensaje = "La descripción no puede superar los 2000 caracteres." });
        }

        if (minimo < 1 || maximo < minimo)
        {
            return Results.BadRequest(new { Mensaje = "El rango de miembros por equipo debe ser válido (mínimo >= 1 y máximo >= mínimo)." });
        }

        if (peticion.AforoTotalParticipantes is <= 0)
        {
            return Results.BadRequest(new { Mensaje = "El aforo total de participantes debe ser mayor que cero." });
        }

        if (fechaLimite > evento.FechaHora)
        {
            return Results.BadRequest(new { Mensaje = "La fecha límite de inscripción no puede ser posterior al evento." });
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        if (await db.Hackatones.AnyAsync(h => h.EventoId == eventoId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "Este evento ya tiene una ficha de hackatón asociada." });
        }

        var hackaton = new Hackaton
        {
            EventoId = eventoId,
            OrganizadorId = usuarioId,
            Descripcion = descripcion,
            MinMiembrosEquipo = minimo,
            MaxMiembrosEquipo = maximo,
            AforoTotalParticipantes = peticion.AforoTotalParticipantes,
            FechaLimiteInscripcion = fechaLimite,
            Estado = EstadoHackaton.Abierto
        };
        db.Hackatones.Add(hackaton);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { Mensaje = "Este evento ya tiene una ficha de hackatón asociada." });
        }

        await transaccion.CommitAsync(cancellationToken);
        var detalle = await ConstruirDetalleAsync(hackaton.Id, db, cancellationToken);
        return Results.Created($"/api/hackatones/{hackaton.Id}", detalle);
    }

    // Actualiza la ficha del hackatón: descripción, reglas de equipo/aforo, resumen de
    // resultados y opcionalmente la lista de elementos de galería. Solo su organizador.
    private static async Task<IResult> EditarAsync(
        int hackatonId, ActualizarHackaton peticion, HttpContext http, TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        if (!await Permisos.EstaActivoAsync(db, usuarioId, cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var descripcion = string.IsNullOrWhiteSpace(peticion.Descripcion) ? null : peticion.Descripcion.Trim();
        var resultados = string.IsNullOrWhiteSpace(peticion.Resultados) ? null : peticion.Resultados.Trim();
        if (descripcion is { Length: > 2000 })
        {
            return Results.BadRequest(new { Mensaje = "La descripción no puede superar los 2000 caracteres." });
        }

        if (resultados is { Length: > 4000 })
        {
            return Results.BadRequest(new { Mensaje = "El resumen de resultados no puede superar los 4000 caracteres." });
        }

        if (peticion.AforoTotalParticipantes is <= 0)
        {
            return Results.BadRequest(new { Mensaje = "El aforo total de participantes debe ser mayor que cero." });
        }

        List<(string Url, string? Pie)>? galeriaNormalizada = null;
        if (peticion.Galeria is { } entradasGaleria)
        {
            if (entradasGaleria.Count > 50)
            {
                return Results.BadRequest(new { Mensaje = "La galería admite como máximo 50 fotos por actualización." });
            }

            galeriaNormalizada = [];
            foreach (var item in entradasGaleria)
            {
                var url = GaleriaEndpoints.NormalizarUrl(item.Url, hackatonId);
                if (url is null)
                {
                    return Results.BadRequest(new { Mensaje = "Todas las fotos deben tener una URL válida (http o https)." });
                }

                if (GaleriaEndpoints.PieExcedeLongitud(item.Pie))
                {
                    return Results.BadRequest(new { Mensaje = "El pie de foto no puede superar los 300 caracteres." });
                }

                galeriaNormalizada.Add((url, GaleriaEndpoints.NormalizarPie(item.Pie)));
            }
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var hackaton = await db.BloquearHackatonAsync(hackatonId, cancellationToken);
        if (hackaton is null)
        {
            return Results.NotFound();
        }

        if (hackaton.OrganizadorId != usuarioId)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var evento = await db.Eventos
            .Where(e => e.Id == hackaton.EventoId)
            .Select(e => new { e.FechaHora, e.Finalizado, e.Cancelado })
            .SingleAsync(cancellationToken);
        if (evento.Cancelado)
        {
            return Results.Conflict(new { Mensaje = "El evento vinculado está cancelado." });
        }

        var editandoSoloFichaVisual = peticion.MinMiembrosEquipo is null &&
            peticion.MaxMiembrosEquipo is null &&
            peticion.FechaLimiteInscripcion is null &&
            peticion.AforoTotalParticipantes is null;
        var minimo = peticion.MinMiembrosEquipo ?? hackaton.MinMiembrosEquipo;
        var maximo = peticion.MaxMiembrosEquipo ?? hackaton.MaxMiembrosEquipo;
        var fechaLimite = peticion.FechaLimiteInscripcion ?? hackaton.FechaLimiteInscripcion;
        var aforo = editandoSoloFichaVisual
            ? hackaton.AforoTotalParticipantes
            : peticion.AforoTotalParticipantes;
        if (minimo < 1 || maximo < minimo)
        {
            return Results.BadRequest(new { Mensaje = "El rango de miembros por equipo debe ser válido (mínimo >= 1 y máximo >= mínimo)." });
        }

        if (fechaLimite > evento.FechaHora)
        {
            return Results.BadRequest(new { Mensaje = "La fecha límite de inscripción no puede ser posterior al evento." });
        }

        var hoy = EventosEndpoints.InicioDeHoy();
        var finalizado = hackaton.Estado == EstadoHackaton.Finalizado || evento.Finalizado || evento.FechaHora < hoy;
        var reglasCambiadas = minimo != hackaton.MinMiembrosEquipo ||
            maximo != hackaton.MaxMiembrosEquipo ||
            aforo != hackaton.AforoTotalParticipantes ||
            fechaLimite != hackaton.FechaLimiteInscripcion;
        if (finalizado && reglasCambiadas)
        {
            return Results.Conflict(new { Mensaje = "El hackatón ya ha finalizado y no admite cambios en las reglas de inscripción." });
        }

        if (reglasCambiadas)
        {
            var ocupadas = await db.MiembrosEquipo.CountAsync(
                m => m.HackatonId == hackatonId && m.Estado == EstadoMiembroEquipo.Activo, cancellationToken);
            if (aforo is { } nuevoAforo && ocupadas > nuevoAforo)
            {
                return Results.Conflict(new { Mensaje = "El aforo total no puede ser inferior al número actual de participantes inscritos." });
            }

            var capacidades = await db.Equipos
                .Where(e => e.HackatonId == hackatonId && e.Estado != EstadoEquipo.Disuelto)
                .Select(e => e.CapacidadMaxima)
                .ToListAsync(cancellationToken);
            if (capacidades.Any(c => c > maximo))
            {
                return Results.Conflict(new { Mensaje = "Ya existe un equipo con una capacidad superior al nuevo máximo." });
            }

            if (capacidades.Any(c => c < minimo))
            {
                return Results.Conflict(new { Mensaje = "Ya existe un equipo con una capacidad inferior al nuevo mínimo." });
            }
        }

        hackaton.Descripcion = descripcion;
        hackaton.MinMiembrosEquipo = minimo;
        hackaton.MaxMiembrosEquipo = maximo;
        hackaton.AforoTotalParticipantes = aforo;
        hackaton.FechaLimiteInscripcion = fechaLimite;
        hackaton.Resultados = resultados;

        if (galeriaNormalizada is not null)
        {
            var existentes = await db.FotosHackaton
                .Where(f => f.HackatonId == hackatonId)
                .ToListAsync(cancellationToken);
            var porUrl = existentes
                .GroupBy(f => f.Url, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var urlsConservadas = new HashSet<string>(StringComparer.Ordinal);

            foreach (var (url, pie) in galeriaNormalizada)
            {
                if (!urlsConservadas.Add(url))
                {
                    continue;
                }

                if (porUrl.TryGetValue(url, out var existente))
                {
                    existente.Pie = pie;
                }
                else if (url.StartsWith($"/api/hackatones/{hackatonId}/galeria/", StringComparison.Ordinal))
                {
                    return Results.BadRequest(new { Mensaje = "No puedes referenciar un archivo inexistente de la galería." });
                }
                else
                {
                    db.FotosHackaton.Add(new FotoHackaton
                    {
                        HackatonId = hackatonId,
                        AutorId = usuarioId,
                        Url = url,
                        Pie = pie
                    });
                }
            }

            foreach (var obsoleta in existentes.Where(e => !urlsConservadas.Contains(e.Url)))
            {
                db.FotosHackaton.Remove(obsoleta);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        return Results.Ok(await ConstruirDetalleAsync(hackatonId, db, cancellationToken));
    }

    // Devuelve el hackatón con su ficha de evento vinculada, sus reglas, las plazas
    // globales libres y la lista de equipos con sus vacantes y habilidades buscadas.
    private static async Task<IResult> ConsultarAsync(
        int hackatonId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var detalle = await ConstruirDetalleAsync(hackatonId, db, cancellationToken);
        return detalle is null ? Results.NotFound() : Results.Ok(detalle);
    }

    private static async Task<HackatonDetalle?> ConstruirDetalleAsync(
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
                h.Estado,
                h.Resultados
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (hackaton is null)
        {
            return null;
        }

        var ahora = DateTimeOffset.UtcNow;
        var hoy = EventosEndpoints.InicioDeHoy();
        var ficha = await db.Eventos
            .Where(e => e.Id == hackaton.EventoId)
            .Select(e => new FichaVinculada(
                e.Id, e.Nombre, e.Direccion, e.FechaHora, e.Web, e.EsHackaton,
                e.Finalizado || e.FechaHora < hoy, e.Cancelado))
            .SingleAsync(cancellationToken);

        var ocupadas = await db.MiembrosEquipo.CountAsync(
            m => m.HackatonId == hackatonId && m.Estado == EstadoMiembroEquipo.Activo, cancellationToken);
        var equipos = await EquiposEndpoints.ProyectarAsync(
            db, db.Equipos.Where(e => e.HackatonId == hackatonId), cancellationToken);
        var resultados = await ResultadosEndpoints.ProyectarAsync(db, hackatonId, cancellationToken);
        var galeria = await GaleriaEndpoints.ProyectarAsync(db, hackatonId, cancellationToken);
        var estado = InscripcionesHackaton.CalcularEstadoVisible(
            hackaton.Estado, hackaton.FechaLimiteInscripcion, ficha.FechaHora, ficha.Finalizado, ficha.Cancelado,
            ahora, hoy);

        return new HackatonDetalle(
            hackaton.Id, hackaton.EventoId, hackaton.OrganizadorId, hackaton.Descripcion,
            hackaton.MinMiembrosEquipo, hackaton.MaxMiembrosEquipo, hackaton.AforoTotalParticipantes,
            hackaton.AforoTotalParticipantes is { } aforo ? aforo - ocupadas : null,
            hackaton.FechaLimiteInscripcion, estado, ficha, equipos, resultados,
            hackaton.Resultados, galeria);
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

        var ahora = DateTimeOffset.UtcNow;
        var hoy = EventosEndpoints.InicioDeHoy();
        var eventoIds = filas.Select(f => f.EventoId).Distinct().ToArray();
        var fichas = await db.Eventos
            .Where(e => eventoIds.Contains(e.Id))
            .Select(e => new FichaVinculada(
                e.Id, e.Nombre, e.Direccion, e.FechaHora, e.Web, e.EsHackaton,
                e.Finalizado || e.FechaHora < hoy, e.Cancelado))
            .ToDictionaryAsync(e => e.Id, cancellationToken);

        return Results.Ok(filas.Select(f =>
        {
            var ficha = fichas[f.EventoId];
            var estado = InscripcionesHackaton.CalcularEstadoVisible(
                f.Estado, f.FechaLimiteInscripcion, ficha.FechaHora, ficha.Finalizado, ficha.Cancelado,
                ahora, hoy);
            return new HackatonResumen(
                f.Id, f.EventoId, ficha.Nombre, ficha.Direccion, ficha.FechaHora, ficha.EsHackaton,
                estado, f.FechaLimiteInscripcion,
                f.AforoTotalParticipantes is { } aforo ? aforo - f.Ocupadas : null, f.Equipos,
                ficha.Cancelado);
        }).ToArray());
    }

    // Estado del usuario actual en el hackatón: si es organizador, su equipo activo (si lo tiene)
    // y sus solicitudes pendientes. La ficha decide con esto qué botones mostrar.
    private static async Task<IResult> MiParticipacionAsync(
        int hackatonId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var organizadorId = await db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => (int?)h.OrganizadorId)
            .SingleOrDefaultAsync(cancellationToken);
        if (organizadorId is null)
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
            var conversacionId = await db.Conversaciones
                .Where(c => c.EquipoId == propio.EquipoId && c.Miembros.Any(m => m.UsuarioId == usuarioId))
                .Select(c => (int?)c.Id)
                .SingleOrDefaultAsync(cancellationToken);
            equipo = new EquipoPropio(
                propio.EquipoId, nombre, hackatonId, propio.Rol.ToString(),
                propio.Rol == RolMiembroEquipo.Capitan, conversacionId);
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

        return Results.Ok(new MiParticipacion(
            organizadorId == usuarioId,
            equipo,
            solicitudes.Select(s => new SolicitudPropia(
                s.Id, s.EquipoId, nombres.GetValueOrDefault(s.EquipoId, string.Empty), s.CreadaEn)).ToArray(),
            usuarioId));
    }
}

internal sealed record NuevoHackaton(
    string? Descripcion, int? MinMiembrosEquipo, int? MaxMiembrosEquipo, int? AforoTotalParticipantes,
    DateTimeOffset? FechaLimiteInscripcion);

// Estado editable de la ficha de hackatón para PUT /api/hackatones/{id}.
internal sealed record ActualizarHackaton(
    string? Descripcion, int? MinMiembrosEquipo, int? MaxMiembrosEquipo, int? AforoTotalParticipantes,
    DateTimeOffset? FechaLimiteInscripcion, string? Resultados = null,
    IReadOnlyList<NuevaFotoGaleria>? Galeria = null);

// Ficha de evento vinculada al hackatón: la fecha y el lugar viven en el evento base.
internal sealed record FichaVinculada(
    int Id, string Nombre, string Direccion, DateTimeOffset FechaHora, string? Web, bool EsHackaton,
    bool Finalizado, bool Cancelado);

// Detalle consultable del hackatón: reglas, plazas globales libres, equipos, ficha vinculada,
// clasificación final, resumen de resultados y galería de fotos.
internal sealed record HackatonDetalle(
    int Id, int EventoId, int OrganizadorId, string? Descripcion, int MinMiembrosEquipo, int MaxMiembrosEquipo,
    int? AforoTotalParticipantes, int? PlazasLibres, DateTimeOffset FechaLimiteInscripcion, string Estado,
    FichaVinculada Ficha, IReadOnlyList<EquipoVista> Equipos, IReadOnlyList<ResultadoVista> Resultados,
    string? ResumenResultados = null, IReadOnlyList<FotoHackatonVista>? Galeria = null);

// Fila del listado de hackatones: datos del evento vinculado, estado, plazas libres y equipos.
internal sealed record HackatonResumen(
    int Id, int EventoId, string Nombre, string Direccion, DateTimeOffset FechaHora, bool EsHackaton,
    string Estado, DateTimeOffset FechaLimiteInscripcion, int? PlazasLibres, int Equipos,
    bool Cancelado = false);

// Equipo activo del usuario actual dentro del hackatón, si ejerce de capitán y su chat interno.
internal sealed record EquipoPropio(
    int EquipoId, string Nombre, int HackatonId, string Rol, bool EsCapitan, int? ConversacionId = null);

// Solicitud pendiente propia, para poder retirarla desde la ficha.
internal sealed record SolicitudPropia(int Id, int EquipoId, string EquipoNombre, DateTimeOffset CreadaEn);

// Participación del usuario actual en el hackatón: si es organizador, su equipo y sus solicitudes vivas.
internal sealed record MiParticipacion(
    bool EsOrganizador, EquipoPropio? Equipo, IReadOnlyList<SolicitudPropia> Solicitudes, int UsuarioId = 0);
