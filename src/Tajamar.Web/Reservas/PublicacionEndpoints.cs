using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Reservas;

internal static class PublicacionEndpoints
{
    internal static async Task<IResult> CrearAsync(
        NuevaPublicacion publicacion,
        ClaimsPrincipal usuario,
        TajamarDbContext db,
        RutasServicio rutas,
        CancellationToken cancellationToken)
    {
        var origenZona = publicacion.OrigenZona?.Trim();
        if (publicacion.Capacidad <= 0 ||
            publicacion.Salida <= DateTimeOffset.UtcNow ||
            !Enum.IsDefined(typeof(SentidoTrayecto), publicacion.Sentido) ||
            publicacion.EventoId is <= 0 ||
            string.IsNullOrWhiteSpace(origenZona) ||
            origenZona.Length > 120 ||
            publicacion.OrigenLatitud is null ||
            publicacion.OrigenLongitud is null ||
            publicacion.DestinoLatitud is null ||
            publicacion.DestinoLongitud is null)
        {
            return Results.BadRequest(new { Mensaje = "Los datos del trayecto no son válidos." });
        }

        if (publicacion.EventoId is { } eventoId)
        {
            var evento = await db.Eventos.AsNoTracking()
                .SingleOrDefaultAsync(e => e.Id == eventoId, cancellationToken);
            if (evento is null)
            {
                return Results.BadRequest(new { Mensaje = "El evento no existe." });
            }

            if (evento.Cancelado || evento.Finalizado || evento.FechaHora < EventosEndpoints.InicioDeHoy())
            {
                return Results.Conflict(new { Mensaje = "El evento está cancelado o ya ha finalizado." });
            }
        }

        var origen = new Coordenada(publicacion.OrigenLatitud.Value, publicacion.OrigenLongitud.Value);
        var destino = new Coordenada(publicacion.DestinoLatitud.Value, publicacion.DestinoLongitud.Value);
        if (!LimitesComunidadMadrid.Contiene(origen) || !LimitesComunidadMadrid.Contiene(destino))
        {
            return Results.BadRequest(new
            {
                Mensaje = "El origen y el destino deben estar dentro de la Comunidad de Madrid."
            });
        }

        var resultadoRuta = await rutas.CalcularRutaAsync([origen, destino], cancellationToken);
        var trayecto = new Trayecto
        {
            ConductorId = AccesoDesarrollo.ObtenerUsuarioId(usuario),
            Capacidad = publicacion.Capacidad,
            Salida = publicacion.Salida,
            Publicado = true,
            Sentido = publicacion.Sentido,
            EventoId = publicacion.EventoId,
            AdmiteParadas = publicacion.AdmiteParadas,
            OrigenZona = origenZona,
            OrigenLatitud = origen.Latitud,
            OrigenLongitud = origen.Longitud,
            DestinoLatitud = destino.Latitud,
            DestinoLongitud = destino.Longitud,
            RutaGeoJson = resultadoRuta.Estado == EstadoCalculoRuta.Calculada ? resultadoRuta.RutaGeoJson : null,
            DuracionEstimadaMinutos = resultadoRuta.Estado == EstadoCalculoRuta.Calculada
                ? resultadoRuta.DuracionEstimadaMinutos
                : null
        };

        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/trayectos/{trayecto.Id}", new
        {
            trayecto.Id,
            trayecto.Publicado,
            Sentido = trayecto.Sentido.ToString(),
            trayecto.OrigenZona,
            trayecto.AdmiteParadas,
            RutaGeoJson = DatosGeograficosPublicos.AproximarGeoJson(trayecto.RutaGeoJson),
            trayecto.DuracionEstimadaMinutos
        });
    }

    internal static async Task<IResult> CancelarAsync(
        int trayectoId,
        ClaimsPrincipal usuario,
        TajamarDbContext db,
        ActualizacionesReservas actualizaciones,
        CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);
        if (trayecto is null)
        {
            return Results.NotFound();
        }

        if (trayecto.ConductorId != usuarioId)
        {
            return Results.Forbid();
        }

        if (trayecto.Cancelado || !trayecto.Publicado)
        {
            return Results.Conflict(new { Mensaje = "El trayecto ya no está publicado." });
        }

        var solicitudesAfectadas = await db.Solicitudes
            .Where(s => s.TrayectoId == trayectoId &&
                (s.Estado == EstadoSolicitud.Pendiente || s.Estado == EstadoSolicitud.Aceptada))
            .ToListAsync(cancellationToken);

        foreach (var solicitud in solicitudesAfectadas)
        {
            solicitud.Estado = EstadoSolicitud.Cancelada;
            db.AvisosCierre.Add(new AvisoCierre
            {
                SolicitudId = solicitud.Id,
                DestinatarioId = solicitud.ViajeroId
            });
        }

        var solicitudesDelTrayecto = db.Solicitudes
            .Where(s => s.TrayectoId == trayectoId)
            .Select(s => s.Id);
        await db.Conversaciones
            .Where(c => c.TrayectoId == trayectoId ||
                (c.SolicitudId.HasValue && solicitudesDelTrayecto.Contains(c.SolicitudId.Value)))
            .ExecuteUpdateAsync(
                cambios => cambios.SetProperty(c => c.EscrituraCerrada, true),
                cancellationToken);

        trayecto.Publicado = false;
        trayecto.Cancelado = true;
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        var destinatarios = solicitudesAfectadas
            .Select(s => s.ViajeroId)
            .Append(trayecto.ConductorId)
            .Distinct()
            .ToArray();
        await actualizaciones.PublicarTrayectoCanceladoAsync(trayectoId, destinatarios);

        return Results.Ok(new
        {
            TrayectoId = trayectoId,
            trayecto.Cancelado,
            SolicitudesCerradas = solicitudesAfectadas.Count
        });
    }

    internal sealed record NuevaPublicacion(
        int Capacidad,
        DateTimeOffset Salida,
        SentidoTrayecto Sentido,
        int? EventoId,
        bool AdmiteParadas,
        string? OrigenZona,
        decimal? OrigenLatitud,
        decimal? OrigenLongitud,
        decimal? DestinoLatitud,
        decimal? DestinoLongitud);
}
