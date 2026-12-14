using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Reservas;
using Tajamar.Web.Datos;
using Tajamar.Web.Hackatones;
using Tajamar.Web.Moderacion;

namespace Tajamar.Web.Conversaciones;

internal static class ConversacionesEndpoints
{
    internal const int LongitudMaximaMensaje = 1000;
    internal const int LimiteMensajesPorDefecto = 50;
    internal const int LimiteMensajesMaximo = 100;

    internal static async Task<IResult> ListarAsync(
        ClaimsPrincipal usuario, TajamarDbContext db, RegistroBloqueos registro, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var ocultas = await registro.OcultasAsync(usuarioId, cancellationToken);
        var conversaciones = await DelParticipante(db, usuarioId).Where(c => !ocultas.Contains(c.Id))
            .OrderByDescending(conversacion => conversacion.Id)
            .Select(conversacion => new
            {
                ConversacionId = conversacion.Id,
                conversacion.TrayectoId,
                conversacion.SolicitudId,
                conversacion.EquipoId
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(new { Modo = "real", UsuarioId = usuarioId, Conversaciones = conversaciones });
    }

    internal static async Task<IResult> ConsultarAsync(
        int conversacionId, int? antesDeId, int? limite, ClaimsPrincipal usuario,
        TajamarDbContext db, RegistroBloqueos registro, CancellationToken cancellationToken)
    {
        if (antesDeId is <= 0)
        {
            return Results.BadRequest(new { Mensaje = "El cursor de paginación debe ser mayor que cero." });
        }

        if (limite is <= 0 or > LimiteMensajesMaximo)
        {
            return Results.BadRequest(new
            {
                Mensaje = $"El límite debe estar entre 1 y {LimiteMensajesMaximo} mensajes."
            });
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var conversacion = await DelParticipante(db, usuarioId).Where(c => c.Id == conversacionId)
            .Select(c => new
            {
                c.Id,
                c.SolicitudId,
                c.TrayectoId,
                c.EquipoId,
                c.EscrituraCerrada
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (conversacion is null)
        {
            return Results.NotFound();
        }

        var tamanoPagina = limite ?? LimiteMensajesPorDefecto;
        var consultaMensajes = db.Mensajes.Where(m => m.ConversacionId == conversacion.Id);
        if (antesDeId.HasValue)
        {
            consultaMensajes = consultaMensajes.Where(m => m.Id < antesDeId.Value);
        }

        var pagina = await consultaMensajes
            .OrderByDescending(m => m.Id)
            .Take(tamanoPagina + 1)
            .Select(m => new MensajeResumen(m.Id, m.AutorId, m.Texto, m.EnviadoEn))
            .ToListAsync(cancellationToken);

        var hayMasAnteriores = pagina.Count > tamanoPagina;
        if (hayMasAnteriores)
        {
            pagina.RemoveAt(pagina.Count - 1);
        }

        pagina.Reverse();
        int? siguienteCursorId = hayMasAnteriores && pagina.Count > 0 ? pagina[0].Id : null;

        var puedeEnviar = !conversacion.EscrituraCerrada;
        if (puedeEnviar && conversacion.SolicitudId is not null)
        {
            var privado = await PrivadoParaAsync(db, usuarioId, conversacionId, cancellationToken);
            puedeEnviar = privado is not null &&
                !await ReglasBloqueo.HayBloqueoAsync(registro, usuarioId, privado.OtroId, cancellationToken);
        }
        else if (puedeEnviar && conversacion.EquipoId is { } equipoId)
        {
            puedeEnviar = !await db.Equipos.AnyAsync(
                e => e.Id == equipoId && e.Estado == EstadoEquipo.Disuelto, cancellationToken);
        }

        var autorIds = pagina.Select(m => m.AutorId).Distinct().ToArray();
        var autores = autorIds.Length == 0
            ? new Dictionary<int, string>()
            : await db.UsuariosPrueba.AsNoTracking()
                .Where(u => autorIds.Contains(u.Id))
                .Select(u => new { u.Id, u.Nombre })
                .ToDictionaryAsync(u => u.Id, u => u.Nombre, cancellationToken);

        var reserva = conversacion.SolicitudId is { } solicitudId
            ? await (
                from solicitud in db.Solicitudes
                join trayecto in db.Trayectos on solicitud.TrayectoId equals trayecto.Id
                where solicitud.Id == solicitudId
                select new { solicitud.TrayectoId, EsConductor = trayecto.ConductorId == usuarioId })
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        return Results.Ok(new
        {
            conversacion.Id,
            conversacion.SolicitudId,
            SolicitudTrayectoId = reserva?.TrayectoId,
            EsConductor = reserva?.EsConductor ?? false,
            conversacion.TrayectoId,
            conversacion.EquipoId,
            EscrituraCerrada = !puedeEnviar,
            HayMasAnteriores = hayMasAnteriores,
            SiguienteCursorId = siguienteCursorId,
            Autores = autores,
            Mensajes = pagina
        });
    }

    internal static async Task<IResult> EnviarAsync(
        int conversacionId, NuevoMensaje mensaje, ClaimsPrincipal usuario, TajamarDbContext db,
        RegistroBloqueos registro, ActualizacionesReservas actualizaciones,
        ActualizacionesHackatones actualizacionesHackatones, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var autorizadas = DelParticipante(db, usuarioId).Where(c => c.Id == conversacionId);
        var origen = await autorizadas
            .Select(c => new { TrayectoId = c.TrayectoId ?? (int?)c.Solicitud!.TrayectoId, c.EquipoId })
            .SingleOrDefaultAsync(cancellationToken);
        if (origen is null)
        {
            return Results.NotFound();
        }

        // El cierre y los cambios de ocupantes toman el mismo bloqueo que los envíos.
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        if (origen.TrayectoId is { } tid)
        {
            if (await db.BloquearTrayectoAsync(tid, cancellationToken) is null)
            {
                return Results.NotFound();
            }
        }
        else if (origen.EquipoId is { } eid)
        {
            var equipo = await db.BloquearEquipoAsync(eid, cancellationToken);
            if (equipo is null)
            {
                return Results.NotFound();
            }

            if (equipo.Estado == EstadoEquipo.Disuelto)
            {
                return SoloLectura();
            }
        }
        else
        {
            return Results.NotFound();
        }

        var conversacion = await autorizadas.SingleOrDefaultAsync(cancellationToken);
        if (conversacion is null)
        {
            return Results.NotFound();
        }

        if (conversacion.EscrituraCerrada)
        {
            return SoloLectura();
        }

        if (conversacion.SolicitudId is not null)
        {
            var privado = await PrivadoParaAsync(db, usuarioId, conversacionId, cancellationToken);
            if (privado is null)
            {
                return Results.NotFound();
            }

            if (!await ReglasBloqueo.BloquearCuentasAsync(db, usuarioId, [privado.OtroId], cancellationToken))
            {
                return Results.Forbid();
            }

            if (await ReglasBloqueo.HayBloqueoAsync(registro, usuarioId, privado.OtroId, cancellationToken))
            {
                return SoloLectura();
            }
        }
        else if (!await Permisos.BloquearCuentaActivaAsync(db, usuarioId, cancellationToken))
        {
            return Results.Forbid();
        }

        var texto = mensaje.Texto?.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            return Results.BadRequest(new { Mensaje = "Escribe un mensaje." });
        }

        if (texto.Length > LongitudMaximaMensaje)
        {
            return Results.BadRequest(new
            {
                Mensaje = $"El mensaje no puede superar los {LongitudMaximaMensaje} caracteres."
            });
        }

        var nuevo = new Mensaje { ConversacionId = conversacionId, AutorId = usuarioId, Texto = texto };
        db.Mensajes.Add(nuevo);
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        if (origen.EquipoId is { } equipoId)
        {
            await actualizacionesHackatones.PublicarMensajeEquipoAsync(nuevo, equipoId);
        }
        else
        {
            await actualizaciones.PublicarMensajeAsync(nuevo, conversacion.TrayectoId);
        }

        return Results.Created($"/api/conversaciones/{conversacionId}", new
        {
            nuevo.Id,
            nuevo.AutorId,
            nuevo.Texto,
            nuevo.EnviadoEn
        });
    }

    private static IResult SoloLectura() =>
        Results.Conflict(new { Mensaje = "La conversación está en modo de solo lectura." });

    internal static IQueryable<Conversacion> DelParticipante(TajamarDbContext db, int usuarioId) =>
        db.Conversaciones.Where(c => c.Miembros.Any(m => m.UsuarioId == usuarioId));

    internal static Task<PrivadoAutorizado?> PrivadoParaAsync(TajamarDbContext db, int usuarioId, int conversacionId,
        CancellationToken cancellationToken) =>
        (from privado in DelParticipante(db, usuarioId)
         join solicitud in db.Solicitudes on privado.SolicitudId equals (int?)solicitud.Id
         join trayecto in db.Trayectos on solicitud.TrayectoId equals trayecto.Id
         where privado.Id == conversacionId &&
            (trayecto.ConductorId == usuarioId || solicitud.ViajeroId == usuarioId) &&
            trayecto.ConductorId != solicitud.ViajeroId
         select new PrivadoAutorizado(trayecto.Id,
            usuarioId == trayecto.ConductorId ? solicitud.ViajeroId : trayecto.ConductorId))
        .SingleOrDefaultAsync(cancellationToken);

    internal sealed record PrivadoAutorizado(int TrayectoId, int OtroId);
    internal sealed record NuevoMensaje(string? Texto);
    private sealed record MensajeResumen(int Id, int AutorId, string Texto, DateTimeOffset EnviadoEn);
}
