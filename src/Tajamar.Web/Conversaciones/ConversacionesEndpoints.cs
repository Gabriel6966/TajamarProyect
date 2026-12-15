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
        var filas = await (
                from c in DelParticipante(db, usuarioId)
                where !ocultas.Contains(c.Id)
                join sol in db.Solicitudes.AsNoTracking() on c.SolicitudId equals (int?)sol.Id into sols
                from sol in sols.DefaultIfEmpty()
                join trayecto in db.Trayectos.AsNoTracking()
                    on (c.TrayectoId ?? (int?)sol.TrayectoId) equals (int?)trayecto.Id into trayectos
                from trayecto in trayectos.DefaultIfEmpty()
                join equipo in db.Equipos.AsNoTracking() on c.EquipoId equals (int?)equipo.Id into equipos
                from equipo in equipos.DefaultIfEmpty()
                orderby c.Id descending
                select new
                {
                    ConversacionId = c.Id,
                    c.TrayectoId,
                    c.SolicitudId,
                    c.EquipoId,
                    SolicitudTrayectoId = sol != null ? (int?)sol.TrayectoId : null,
                    TrayectoZona = trayecto != null ? trayecto.OrigenZona : null,
                    OtroUsuarioId = sol != null && trayecto != null
                        ? (int?)(trayecto.ConductorId == usuarioId ? sol.ViajeroId : trayecto.ConductorId)
                        : null,
                    EquipoNombre = equipo != null ? equipo.Nombre : null
                })
            .ToListAsync(cancellationToken);

        var otrosIds = filas
            .Where(f => f.OtroUsuarioId.HasValue)
            .Select(f => f.OtroUsuarioId!.Value)
            .Distinct()
            .ToArray();
        var nombresOtros = otrosIds.Length == 0
            ? new Dictionary<int, string>()
            : await db.UsuariosPrueba.AsNoTracking()
                .Where(u => otrosIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Nombre, cancellationToken);

        var conversaciones = filas.Select(f =>
        {
            var otroParticipante = f.OtroUsuarioId is { } oid && nombresOtros.TryGetValue(oid, out var nombre)
                ? nombre
                : null;
            return new
            {
                f.ConversacionId,
                f.TrayectoId,
                f.SolicitudId,
                f.EquipoId,
                f.SolicitudTrayectoId,
                f.TrayectoZona,
                OtroParticipante = otroParticipante,
                f.EquipoNombre,
                Etiqueta = FormatearEtiqueta(
                    f.ConversacionId, f.TrayectoId, f.SolicitudId, f.SolicitudTrayectoId,
                    f.TrayectoZona, otroParticipante, f.EquipoId, f.EquipoNombre)
            };
        });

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
                from solicitud in db.Solicitudes.AsNoTracking()
                join trayecto in db.Trayectos.AsNoTracking() on solicitud.TrayectoId equals trayecto.Id
                where solicitud.Id == solicitudId
                select new
                {
                    solicitud.TrayectoId,
                    EsConductor = trayecto.ConductorId == usuarioId,
                    trayecto.OrigenZona,
                    OtroUsuarioId = trayecto.ConductorId == usuarioId ? solicitud.ViajeroId : trayecto.ConductorId
                })
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        string? trayectoZona = reserva?.OrigenZona;
        if (trayectoZona is null && conversacion.TrayectoId is { } grupoTrayectoId)
        {
            trayectoZona = await db.Trayectos.AsNoTracking()
                .Where(t => t.Id == grupoTrayectoId)
                .Select(t => t.OrigenZona)
                .SingleOrDefaultAsync(cancellationToken);
        }

        string? otroParticipante = null;
        if (reserva is not null)
        {
            otroParticipante = autores.TryGetValue(reserva.OtroUsuarioId, out var nombreAutor)
                ? nombreAutor
                : await db.UsuariosPrueba.AsNoTracking()
                    .Where(u => u.Id == reserva.OtroUsuarioId)
                    .Select(u => u.Nombre)
                    .SingleOrDefaultAsync(cancellationToken);
        }

        string? equipoNombre = conversacion.EquipoId is { } eid
            ? await db.Equipos.AsNoTracking()
                .Where(e => e.Id == eid)
                .Select(e => e.Nombre)
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        var etiqueta = FormatearEtiqueta(
            conversacion.Id, conversacion.TrayectoId, conversacion.SolicitudId, reserva?.TrayectoId,
            trayectoZona, otroParticipante, conversacion.EquipoId, equipoNombre);

        return Results.Ok(new
        {
            conversacion.Id,
            conversacion.SolicitudId,
            SolicitudTrayectoId = reserva?.TrayectoId,
            EsConductor = reserva?.EsConductor ?? false,
            conversacion.TrayectoId,
            conversacion.EquipoId,
            TrayectoZona = trayectoZona,
            OtroParticipante = otroParticipante,
            EquipoNombre = equipoNombre,
            Etiqueta = etiqueta,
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

    private static string FormatearEtiqueta(
        int conversacionId,
        int? trayectoId,
        int? solicitudId,
        int? solicitudTrayectoId,
        string? trayectoZona,
        string? otroParticipante,
        int? equipoId,
        string? equipoNombre)
    {
        var zona = string.IsNullOrWhiteSpace(trayectoZona) ? null : $" ({trayectoZona.Trim()})";
        if (solicitudId is not null)
        {
            var viaje = solicitudTrayectoId is { } tid ? $"Trayecto #{tid}{zona}" : $"Solicitud #{solicitudId}";
            return string.IsNullOrWhiteSpace(otroParticipante)
                ? $"Privado · {viaje}"
                : $"Privado · {viaje} · {otroParticipante}";
        }

        if (trayectoId is { } gid)
        {
            return $"Chat grupal · Trayecto #{gid}{zona}";
        }

        if (equipoId is { } eid)
        {
            return string.IsNullOrWhiteSpace(equipoNombre)
                ? $"Chat equipo #{eid}"
                : $"Chat equipo · {equipoNombre}";
        }

        return $"Chat #{conversacionId}";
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
