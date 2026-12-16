using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Moderacion;

namespace Tajamar.Web.Reservas;

internal static class TrayectosEndpoints
{
    internal static async Task<IResult> BuscarAsync(
        int? eventoId,
        bool? soloTajamar,
        SentidoTrayecto? sentido,
        DateOnly? fecha,
        string? zona,
        decimal? minLat,
        decimal? maxLat,
        decimal? minLon,
        decimal? maxLon,
        TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        if (eventoId is <= 0 ||
            (eventoId.HasValue && soloTajamar == true) ||
            (sentido.HasValue && !Enum.IsDefined(typeof(SentidoTrayecto), sentido.Value)))
        {
            return Results.BadRequest(new { Mensaje = "Los filtros del trayecto no son válidos." });
        }

        var hayLimites = minLat.HasValue || maxLat.HasValue || minLon.HasValue || maxLon.HasValue;
        if (hayLimites &&
            (!minLat.HasValue || !maxLat.HasValue || !minLon.HasValue || !maxLon.HasValue ||
             minLat < -90 || maxLat > 90 || minLon < -180 || maxLon > 180 ||
             minLat > maxLat || minLon > maxLon))
        {
            return Results.BadRequest(new { Mensaje = "Los límites geográficos no son válidos." });
        }

        var zonaNormalizada = zona?.Trim();
        if (zonaNormalizada?.Length > 120)
        {
            return Results.BadRequest(new { Mensaje = "La zona no puede superar los 120 caracteres." });
        }

        var ahora = DateTimeOffset.UtcNow;
        var confirmadas = db.ReservasConfirmadas;
        var consulta = db.Trayectos
            .Where(trayecto => trayecto.Publicado && !trayecto.Cancelado && trayecto.Salida > ahora &&
                (trayecto.EventoId == null || !db.Eventos.Any(e => e.Id == trayecto.EventoId && e.Cancelado)) &&
                db.UsuariosPrueba.Any(u => u.Id == trayecto.ConductorId && u.Activo));

        if (eventoId.HasValue)
        {
            consulta = consulta.Where(trayecto => trayecto.EventoId == eventoId.Value);
        }
        else if (soloTajamar == true)
        {
            consulta = consulta.Where(trayecto => trayecto.EventoId == null);
        }

        if (sentido.HasValue)
        {
            consulta = consulta.Where(trayecto => trayecto.Sentido == sentido.Value);
        }

        if (fecha is { } dia)
        {
            var madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
            var inicioLocal = dia.ToDateTime(TimeOnly.MinValue);
            var finLocal = dia.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var inicioUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(inicioLocal, madrid));
            var finUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(finLocal, madrid));
            consulta = consulta.Where(trayecto => trayecto.Salida >= inicioUtc && trayecto.Salida < finUtc);
        }

        if (!string.IsNullOrEmpty(zonaNormalizada))
        {
            consulta = consulta.Where(trayecto =>
                trayecto.OrigenZona != null && trayecto.OrigenZona.Contains(zonaNormalizada));
        }

        if (hayLimites)
        {
            consulta = consulta.Where(trayecto =>
                trayecto.OrigenLatitud.HasValue && trayecto.OrigenLongitud.HasValue &&
                trayecto.OrigenLatitud >= minLat && trayecto.OrigenLatitud <= maxLat &&
                trayecto.OrigenLongitud >= minLon && trayecto.OrigenLongitud <= maxLon);
        }

        var disponibles = await consulta
            .Select(trayecto => new
            {
                trayecto.Id,
                trayecto.ConductorId,
                trayecto.Salida,
                Sentido = trayecto.Sentido.ToString(),
                trayecto.EventoId,
                trayecto.AdmiteParadas,
                trayecto.OrigenZona,
                trayecto.OrigenLatitud,
                trayecto.OrigenLongitud,
                trayecto.DestinoLatitud,
                trayecto.DestinoLongitud,
                trayecto.RutaGeoJson,
                trayecto.DuracionEstimadaMinutos,
                PlazasLibres = trayecto.Capacidad - confirmadas.Count(s => s.TrayectoId == trayecto.Id)
            })
            .Where(trayecto => trayecto.PlazasLibres > 0)
            .OrderBy(trayecto => trayecto.Salida)
            .ThenBy(trayecto => trayecto.Id)
            .ToListAsync(cancellationToken);

        var dentroDeMadrid = disponibles.Where(trayecto =>
            (!trayecto.OrigenLatitud.HasValue && !trayecto.OrigenLongitud.HasValue &&
             !trayecto.DestinoLatitud.HasValue && !trayecto.DestinoLongitud.HasValue) ||
            (trayecto.OrigenLatitud.HasValue && trayecto.OrigenLongitud.HasValue &&
             trayecto.DestinoLatitud.HasValue && trayecto.DestinoLongitud.HasValue &&
             LimitesComunidadMadrid.Contiene(
                 new Coordenada(trayecto.OrigenLatitud.Value, trayecto.OrigenLongitud.Value)) &&
             LimitesComunidadMadrid.Contiene(
                 new Coordenada(trayecto.DestinoLatitud.Value, trayecto.DestinoLongitud.Value))));

        return Results.Ok(dentroDeMadrid.Select(trayecto => new
        {
            trayecto.Id,
            trayecto.ConductorId,
            trayecto.Salida,
            trayecto.Sentido,
            trayecto.EventoId,
            trayecto.AdmiteParadas,
            trayecto.OrigenZona,
            OrigenLatitud = DatosGeograficosPublicos.AproximarCoordenada(trayecto.OrigenLatitud),
            OrigenLongitud = DatosGeograficosPublicos.AproximarCoordenada(trayecto.OrigenLongitud),
            DestinoLatitud = DatosGeograficosPublicos.AproximarCoordenada(trayecto.DestinoLatitud),
            DestinoLongitud = DatosGeograficosPublicos.AproximarCoordenada(trayecto.DestinoLongitud),
            RutaGeoJson = DatosGeograficosPublicos.AproximarGeoJson(trayecto.RutaGeoJson),
            trayecto.DuracionEstimadaMinutos,
            trayecto.PlazasLibres
        }));
    }

    internal static async Task<IResult> ConsultarAsync(
        int trayectoId, ClaimsPrincipal usuario, HttpContext http, TajamarDbContext db, RegistroBloqueos registro,
        CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var confirmadas = db.ReservasConfirmadas.Where(s => s.TrayectoId == trayectoId);
        var trayecto = await db.Trayectos.Where(t => t.Id == trayectoId)
            .Select(t => new
            {
                t.Id,
                t.ConductorId,
                t.Salida,
                t.Publicado,
                t.Cancelado,
                Sentido = t.Sentido.ToString(),
                t.EventoId,
                EventoCancelado = t.EventoId != null && db.Eventos.Any(e => e.Id == t.EventoId && e.Cancelado),
                t.AdmiteParadas,
                t.OrigenZona,
                t.OrigenLatitud,
                t.OrigenLongitud,
                t.DestinoLatitud,
                t.DestinoLongitud,
                t.RutaGeoJson,
                t.DuracionEstimadaMinutos,
                PlazasLibres = t.Capacidad - confirmadas.Count(),
                ConductorActivo = db.UsuariosPrueba.Any(u => u.Id == t.ConductorId && u.Activo),
                EsConductor = t.ConductorId == usuarioId,
                EsParticipante = t.ConductorId == usuarioId ||
                    db.Solicitudes.Any(s => s.TrayectoId == t.Id && s.ViajeroId == usuarioId &&
                        (s.Estado == EstadoSolicitud.Aceptada ||
                         s.Estado == EstadoSolicitud.Cancelada)),
                GrupoId = db.Conversaciones
                    .Where(c => c.TrayectoId == t.Id && c.Miembros.Any(m => m.UsuarioId == usuarioId))
                    .Select(c => (int?)c.Id)
                    .SingleOrDefault()
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (trayecto is null || (!trayecto.EsParticipante &&
            (!trayecto.ConductorActivo || !trayecto.Publicado || trayecto.Cancelado ||
             trayecto.EventoCancelado || trayecto.Salida <= DateTimeOffset.UtcNow || trayecto.PlazasLibres <= 0)))
        {
            return Results.NotFound();
        }

        var paradas = await db.Paradas
            .Where(parada => parada.TrayectoId == trayectoId &&
                (trayecto.EsConductor ||
                 parada.Estado == EstadoParada.Aceptada ||
                 db.Solicitudes.Any(solicitud =>
                     solicitud.Id == parada.SolicitudId && solicitud.ViajeroId == usuarioId)))
            .OrderBy(parada => parada.Orden ?? int.MaxValue)
            .ThenBy(parada => parada.Id)
            .Select(parada => new
            {
                parada.Id,
                parada.SolicitudId,
                parada.Latitud,
                parada.Longitud,
                parada.ZonaAproximada,
                parada.Orden,
                Estado = parada.Estado.ToString()
            })
            .ToListAsync(cancellationToken);
        var paradasPublicas = paradas.Select(parada => new
        {
            parada.Id,
            parada.SolicitudId,
            Latitud = DatosGeograficosPublicos.AproximarCoordenada(parada.Latitud),
            Longitud = DatosGeograficosPublicos.AproximarCoordenada(parada.Longitud),
            parada.ZonaAproximada,
            parada.Orden,
            parada.Estado
        });

        object? miSolicitud = null;
        object? avisoBloqueos = null;
        if (!trayecto.EsConductor)
        {
            var solicitudActiva = await db.Solicitudes
                .Where(s => s.TrayectoId == trayectoId && s.ViajeroId == usuarioId &&
                    (s.Estado == EstadoSolicitud.Aceptada || s.Estado == EstadoSolicitud.Pendiente))
                .Select(s => new { s.Id, s.Estado })
                .SingleOrDefaultAsync(cancellationToken);

            if (solicitudActiva is not null)
            {
                miSolicitud = new
                {
                    solicitudActiva.Id,
                    Estado = solicitudActiva.Estado.ToString()
                };
            }

            if (trayecto.Publicado && !trayecto.Cancelado && !trayecto.EventoCancelado &&
                trayecto.Salida > DateTimeOffset.UtcNow)
            {
                var yaSolicito = solicitudActiva?.Estado == EstadoSolicitud.Pendiente;
                if (solicitudActiva?.Estado != EstadoSolicitud.Aceptada &&
                    (yaSolicito || (trayecto.PlazasLibres > 0 && trayecto.ConductorActivo)))
                {
                    var coincidencias = await ReglasBloqueo.CoincidenciasPropiasAsync(registro, db, usuarioId, trayectoId,
                        yaSolicito, cancellationToken);
                    if (coincidencias.Length > 0)
                    {
                        http.Response.Headers.CacheControl = "no-store";
                        avisoBloqueos = new
                        {
                            Cantidad = coincidencias.Length,
                            ConfirmarEnDetalle = yaSolicito,
                            Aviso = ReglasBloqueo.EmitirAviso(http, usuarioId, trayectoId, coincidencias)
                        };
                    }
                }
            }
        }

        return Results.Ok(new
        {
            trayecto.Id,
            trayecto.ConductorId,
            trayecto.Salida,
            trayecto.PlazasLibres,
            trayecto.Sentido,
            trayecto.EventoId,
            trayecto.AdmiteParadas,
            trayecto.OrigenZona,
            OrigenLatitud = DatosGeograficosPublicos.AproximarCoordenada(trayecto.OrigenLatitud),
            OrigenLongitud = DatosGeograficosPublicos.AproximarCoordenada(trayecto.OrigenLongitud),
            DestinoLatitud = DatosGeograficosPublicos.AproximarCoordenada(trayecto.DestinoLatitud),
            DestinoLongitud = DatosGeograficosPublicos.AproximarCoordenada(trayecto.DestinoLongitud),
            RutaGeoJson = DatosGeograficosPublicos.AproximarGeoJson(trayecto.RutaGeoJson),
            trayecto.DuracionEstimadaMinutos,
            trayecto.Cancelado,
            trayecto.EventoCancelado,
            trayecto.GrupoId,
            Paradas = paradasPublicas,
            AvisoBloqueos = avisoBloqueos,
            MiSolicitud = miSolicitud
        });
    }

    internal static Task<bool> EventoCanceladoAsync(
        TajamarDbContext db, int? eventoId, CancellationToken cancellationToken) =>
        eventoId is { } id
            ? db.Eventos.AnyAsync(e => e.Id == id && e.Cancelado, cancellationToken)
            : Task.FromResult(false);
}
