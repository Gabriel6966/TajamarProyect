using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Moderacion;

namespace Tajamar.Web.Reservas;

internal static class ParadasEndpoints
{
    internal static async Task<IResult> ProponerAsync(
        int trayectoId,
        int solicitudId,
        NuevaParada propuesta,
        ClaimsPrincipal usuario,
        RegistroBloqueos registro,
        TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        var zona = propuesta.ZonaAproximada?.Trim();
        if (propuesta.Latitud is < -90 or > 90 ||
            propuesta.Longitud is < -180 or > 180 ||
            string.IsNullOrWhiteSpace(zona) ||
            zona.Length > 120)
        {
            return Results.BadRequest(new { Mensaje = "Los datos de la parada no son válidos." });
        }

        var coordenada = new Coordenada(propuesta.Latitud, propuesta.Longitud);
        if (!LimitesComunidadMadrid.Contiene(coordenada))
        {
            return Results.BadRequest(new
            {
                Mensaje = "La parada debe estar dentro de la Comunidad de Madrid."
            });
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);
        if (trayecto is null)
        {
            return Results.NotFound();
        }

        var solicitud = await db.Solicitudes.SingleOrDefaultAsync(
            item => item.Id == solicitudId && item.TrayectoId == trayectoId,
            cancellationToken);
        if (solicitud is null)
        {
            return Results.NotFound();
        }

        if (solicitud.ViajeroId != usuarioId)
        {
            return Results.Forbid();
        }

        if (solicitud.Estado is not (EstadoSolicitud.Pendiente or EstadoSolicitud.Aceptada) ||
            !trayecto.Publicado ||
            trayecto.Cancelado ||
            trayecto.Salida <= DateTimeOffset.UtcNow)
        {
            return Results.Conflict(new { Mensaje = "La solicitud o el trayecto ya no están activos." });
        }

        if (await TrayectosEndpoints.EventoCanceladoAsync(db, trayecto.EventoId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "El evento vinculado al trayecto ha sido cancelado." });
        }

        if (!trayecto.AdmiteParadas)
        {
            return Results.Conflict(new { Mensaje = "Este trayecto no admite paradas." });
        }

        if (solicitud.Estado == EstadoSolicitud.Pendiente &&
            await ReglasBloqueo.ComprobarParadaPendienteAsync(registro, db, usuarioId, trayecto.ConductorId,
                cancellationToken) is { } conflicto)
        {
            return conflicto;
        }

        var parada = new Parada
        {
            TrayectoId = trayectoId,
            SolicitudId = solicitudId,
            Latitud = coordenada.Latitud,
            Longitud = coordenada.Longitud,
            ZonaAproximada = zona
        };
        db.Paradas.Add(parada);
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        return Results.Created($"/api/trayectos/{trayectoId}", new
        {
            parada.Id,
            Estado = parada.Estado.ToString()
        });
    }

    internal static Task<IResult> AceptarAsync(
        int trayectoId,
        int paradaId,
        ClaimsPrincipal usuario,
        RegistroBloqueos registro,
        TajamarDbContext db,
        RutasServicio rutas,
        ActualizacionesReservas actualizaciones,
        CancellationToken cancellationToken) =>
        ResolverAsync(
            trayectoId,
            paradaId,
            aceptar: true,
            usuario,
            db,
            rutas,
            actualizaciones,
            cancellationToken,
            registro);

    internal static Task<IResult> RechazarAsync(
        int trayectoId,
        int paradaId,
        ClaimsPrincipal usuario,
        TajamarDbContext db,
        RutasServicio rutas,
        ActualizacionesReservas actualizaciones,
        CancellationToken cancellationToken) =>
        ResolverAsync(
            trayectoId,
            paradaId,
            aceptar: false,
            usuario,
            db,
            rutas,
            actualizaciones,
            cancellationToken);

    private static async Task<IResult> ResolverAsync(
        int trayectoId,
        int paradaId,
        bool aceptar,
        ClaimsPrincipal usuario,
        TajamarDbContext db,
        RutasServicio rutas,
        ActualizacionesReservas actualizaciones,
        CancellationToken cancellationToken,
        RegistroBloqueos? registro = null)
    {
        var snapshot = await (
                from propuesta in db.Paradas.AsNoTracking()
                join viaje in db.Trayectos.AsNoTracking() on propuesta.TrayectoId equals viaje.Id
                join solicitud in db.Solicitudes.AsNoTracking() on propuesta.SolicitudId equals solicitud.Id
                where propuesta.Id == paradaId && propuesta.TrayectoId == trayectoId
                select new SnapshotParada(
                    propuesta.Id,
                    propuesta.SolicitudId,
                    propuesta.Latitud,
                    propuesta.Longitud,
                    propuesta.Estado,
                    solicitud.Estado,
                    solicitud.ViajeroId,
                    viaje.ConductorId,
                    viaje.Publicado,
                    viaje.Cancelado,
                    viaje.EventoId,
                    viaje.Salida,
                    viaje.AdmiteParadas,
                    viaje.OrigenLatitud,
                    viaje.OrigenLongitud,
                    viaje.DestinoLatitud,
                    viaje.DestinoLongitud))
            .SingleOrDefaultAsync(cancellationToken);

        if (snapshot is null)
        {
            return Results.NotFound();
        }

        if (snapshot.ConductorId != AccesoDesarrollo.ObtenerUsuarioId(usuario))
        {
            return Results.Forbid();
        }

        if (!aceptar)
        {
            return await RechazarAsync(trayectoId, paradaId, usuario, db, cancellationToken);
        }

        if (snapshot.Estado != EstadoParada.Propuesta ||
            snapshot.SolicitudEstado is not (EstadoSolicitud.Pendiente or EstadoSolicitud.Aceptada) ||
            !snapshot.Publicado ||
            snapshot.Cancelado ||
            !snapshot.AdmiteParadas ||
            snapshot.Salida <= DateTimeOffset.UtcNow)
        {
            return Results.Conflict(new { Mensaje = "La propuesta o el trayecto ya no están activos." });
        }

        if (await TrayectosEndpoints.EventoCanceladoAsync(db, snapshot.EventoId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "El evento vinculado al trayecto ha sido cancelado." });
        }

        if (snapshot.SolicitudEstado == EstadoSolicitud.Pendiente && registro is not null &&
            await ReglasBloqueo.HayBloqueoAsync(registro, snapshot.ConductorId, snapshot.ViajeroId, cancellationToken))
        {
            return ReglasBloqueo.InteraccionNoDisponible();
        }

        var paradasAceptadas = await db.Paradas
            .AsNoTracking()
            .Where(parada => parada.TrayectoId == trayectoId && parada.Estado == EstadoParada.Aceptada)
            .OrderBy(parada => parada.Orden ?? int.MaxValue)
            .ThenBy(parada => parada.Id)
            .Select(parada => new PuntoAceptado(parada.Id, parada.Latitud, parada.Longitud, parada.Orden))
            .ToListAsync(cancellationToken);

        var ocupantes = await db.ReservasConfirmadas
            .AnyAsync(solicitud => solicitud.TrayectoId == trayectoId, cancellationToken);
        if (!ocupantes)
        {
            return Results.Conflict(new { Mensaje = "El trayecto todavía no tiene ocupantes." });
        }

        var puntosRuta = ConstruirPuntosRuta(snapshot, paradasAceptadas);
        var resultadoRuta = puntosRuta is null
            ? new ResultadoRuta(
                EstadoCalculoRuta.DatosInvalidos,
                Mensaje: "El trayecto no tiene todas las coordenadas necesarias para recalcular la ruta.")
            : await rutas.CalcularRutaAsync(puntosRuta, cancellationToken);

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);
        if (trayecto is null)
        {
            return Results.NotFound();
        }

        if (trayecto.ConductorId != AccesoDesarrollo.ObtenerUsuarioId(usuario))
        {
            return Results.Forbid();
        }

        var parada = await db.Paradas.SingleOrDefaultAsync(
            item => item.Id == paradaId && item.TrayectoId == trayectoId,
            cancellationToken);
        if (parada is null)
        {
            return Results.NotFound();
        }

        var solicitudes = db.Solicitudes.Where(solicitud => solicitud.TrayectoId == trayectoId);
        var solicitudParada = await solicitudes.SingleOrDefaultAsync(
            solicitud => solicitud.Id == parada.SolicitudId,
            cancellationToken);
        if (parada.Estado != EstadoParada.Propuesta ||
            solicitudParada is null ||
            solicitudParada.Estado is not (EstadoSolicitud.Pendiente or EstadoSolicitud.Aceptada) ||
            !trayecto.Publicado ||
            trayecto.Cancelado ||
            !trayecto.AdmiteParadas ||
            trayecto.Salida <= DateTimeOffset.UtcNow)
        {
            return Results.Conflict(new { Mensaje = "La propuesta o el trayecto ya no están activos." });
        }

        if (await TrayectosEndpoints.EventoCanceladoAsync(db, trayecto.EventoId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "El evento vinculado al trayecto ha sido cancelado." });
        }

        if (solicitudParada.Estado == EstadoSolicitud.Pendiente && registro is not null &&
            await ReglasBloqueo.ComprobarParadaPendienteAsync(registro, db, trayecto.ConductorId, solicitudParada.ViajeroId,
                cancellationToken) is { } conflicto)
        {
            return conflicto;
        }

        var paradasAceptadasAhora = await db.Paradas
            .Where(item => item.TrayectoId == trayectoId && item.Estado == EstadoParada.Aceptada)
            .OrderBy(item => item.Orden ?? int.MaxValue)
            .ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);
        if (!paradasAceptadasAhora.Select(item => item.Id)
                .SequenceEqual(paradasAceptadas.Select(item => item.Id)))
        {
            return Results.Conflict(new
            {
                Mensaje = "La ruta cambió mientras se calculaba. Vuelve a aceptar la propuesta."
            });
        }

        if (!await db.ReservasConfirmadas.AnyAsync(
                solicitud => solicitud.TrayectoId == trayectoId,
                cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "El trayecto todavía no tiene ocupantes." });
        }

        for (var index = 0; index < paradasAceptadasAhora.Count; index++)
        {
            paradasAceptadasAhora[index].Orden = index + 1;
        }

        parada.Orden = paradasAceptadasAhora.Count + 1;
        parada.Estado = EstadoParada.Aceptada;
        if (resultadoRuta.Estado == EstadoCalculoRuta.Calculada)
        {
            trayecto.RutaGeoJson = resultadoRuta.RutaGeoJson;
            trayecto.DuracionEstimadaMinutos = resultadoRuta.DuracionEstimadaMinutos;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        await actualizaciones.PublicarRutaActualizadaAsync(trayectoId, resultadoRuta.Estado.ToString());
        return Results.Ok(new
        {
            parada.Id,
            Estado = parada.Estado.ToString(),
            EstadoRuta = resultadoRuta.Estado.ToString(),
            trayecto.DuracionEstimadaMinutos
        });
    }

    private static async Task<IResult> RechazarAsync(
        int trayectoId,
        int paradaId,
        ClaimsPrincipal usuario,
        TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);
        if (trayecto is null)
        {
            return Results.NotFound();
        }

        var parada = await db.Paradas.SingleOrDefaultAsync(
            item => item.Id == paradaId && item.TrayectoId == trayectoId,
            cancellationToken);
        if (parada is null)
        {
            return Results.NotFound();
        }

        if (trayecto.ConductorId != AccesoDesarrollo.ObtenerUsuarioId(usuario))
        {
            return Results.Forbid();
        }

        var solicitud = await db.Solicitudes.SingleOrDefaultAsync(
            item => item.Id == parada.SolicitudId && item.TrayectoId == trayectoId,
            cancellationToken);
        if (parada.Estado != EstadoParada.Propuesta ||
            solicitud is null ||
            solicitud.Estado is not (EstadoSolicitud.Pendiente or EstadoSolicitud.Aceptada) ||
            !trayecto.Publicado ||
            trayecto.Cancelado ||
            trayecto.Salida <= DateTimeOffset.UtcNow)
        {
            return Results.Conflict(new { Mensaje = "La propuesta o el trayecto ya no están activos." });
        }

        parada.Estado = EstadoParada.Rechazada;
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        return Results.Ok(new
        {
            parada.Id,
            Estado = parada.Estado.ToString(),
            EstadoRuta = (string?)null,
            trayecto.DuracionEstimadaMinutos
        });
    }

    private static IReadOnlyList<Coordenada>? ConstruirPuntosRuta(
        SnapshotParada trayecto,
        IReadOnlyList<PuntoAceptado> paradasAceptadas)
    {
        var origenLatitud = trayecto.OrigenLatitud;
        var origenLongitud = trayecto.OrigenLongitud;
        var destinoLatitud = trayecto.DestinoLatitud;
        var destinoLongitud = trayecto.DestinoLongitud;
        if (!origenLatitud.HasValue || !origenLongitud.HasValue ||
            !destinoLatitud.HasValue || !destinoLongitud.HasValue)
        {
            return null;
        }

        return
        [
            new Coordenada(origenLatitud.Value, origenLongitud.Value),
            .. paradasAceptadas.Select(parada => new Coordenada(parada.Latitud, parada.Longitud)),
            new Coordenada(trayecto.ParadaLatitud, trayecto.ParadaLongitud),
            new Coordenada(destinoLatitud.Value, destinoLongitud.Value)
        ];
    }

    internal sealed record NuevaParada(decimal Latitud, decimal Longitud, string? ZonaAproximada);

    private sealed record SnapshotParada(
        int Id,
        int SolicitudId,
        decimal ParadaLatitud,
        decimal ParadaLongitud,
        EstadoParada Estado,
        EstadoSolicitud SolicitudEstado,
        int ViajeroId,
        int ConductorId,
        bool Publicado,
        bool Cancelado,
        int? EventoId,
        DateTimeOffset Salida,
        bool AdmiteParadas,
        decimal? OrigenLatitud,
        decimal? OrigenLongitud,
        decimal? DestinoLatitud,
        decimal? DestinoLongitud);

    private sealed record PuntoAceptado(int Id, decimal Latitud, decimal Longitud, int? Orden);
}
