using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Moderacion;

namespace Tajamar.Web.Reservas;

internal static class SolicitudesEndpoints
{
    internal static async Task<IResult> CrearAsync(
        int trayectoId, ClaimsPrincipal usuario, HttpContext http, TajamarDbContext db, RegistroBloqueos registro,
        CancellationToken cancellationToken, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AvisoSolicitud? aviso)
    {
        var viajeroId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        // Mantiene la lectura del estado del conductor hasta confirmar la solicitud.
        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);

        if (trayecto is null)
        {
            return Results.NotFound();
        }

        var ocupantes = await ReglasBloqueo.BloquearCuentasDelTrayectoAsync(db, trayecto, viajeroId, cancellationToken);
        if (!await Permisos.EstaActivoAsync(db, trayecto.ConductorId, cancellationToken))
        {
            return Results.NotFound();
        }

        if (trayecto.ConductorId == viajeroId || !await Permisos.EstaActivoAsync(db, viajeroId, cancellationToken))
        {
            return Results.Forbid();
        }

        if (!AdmiteReservas(trayecto))
        {
            return Results.Conflict(new { Mensaje = "El trayecto debe estar publicado y salir en el futuro." });
        }

        if (await TrayectosEndpoints.EventoCanceladoAsync(db, trayecto.EventoId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "El evento vinculado al trayecto ha sido cancelado y no admite nuevas plazas." });
        }

        var solicitudes = db.Solicitudes.Where(s => s.TrayectoId == trayectoId);
        var yaSolicitada = await solicitudes.AnyAsync(s => s.ViajeroId == viajeroId &&
            (s.Estado == EstadoSolicitud.Pendiente || s.Estado == EstadoSolicitud.Aceptada), cancellationToken);

        if (yaSolicitada)
        {
            return Results.Conflict(new { Mensaje = "Ya tienes una solicitud activa para este trayecto." });
        }

        var plazasOcupadas = await db.ContarPlazasOcupadasAsync(trayectoId, cancellationToken);
        if (plazasOcupadas >= trayecto.Capacidad)
        {
            return Results.Conflict(new { Mensaje = "El trayecto está lleno." });
        }

        if (!await ReglasBloqueo.ComprobarSolicitudAsync(http, registro, trayecto, viajeroId, ocupantes,
                aviso?.Aviso, cancellationToken))
        {
            return ReglasBloqueo.InteraccionNoDisponible();
        }

        var solicitud = new Solicitud
        {
            TrayectoId = trayectoId,
            ViajeroId = viajeroId,
            Estado = EstadoSolicitud.Pendiente,
            CreadaEn = DateTimeOffset.UtcNow
        };
        var privado = new Conversacion { Solicitud = solicitud };
        privado.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroId });
        privado.Miembros.Add(new MiembroConversacion { UsuarioId = trayecto.ConductorId });

        db.Conversaciones.Add(privado);
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        return Results.Created($"/api/conversaciones/{privado.Id}", new
        {
            SolicitudId = solicitud.Id,
            ConversacionId = privado.Id,
            Estado = solicitud.Estado.ToString()
        });
    }

    internal static async Task<IResult> ConsultarAsync(
        int trayectoId, int solicitudId, ClaimsPrincipal usuario, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        var solicitud = await (
            from peticion in db.Solicitudes
            join trayecto in db.Trayectos on peticion.TrayectoId equals trayecto.Id
            where trayecto.Id == trayectoId && peticion.Id == solicitudId &&
                (trayecto.ConductorId == usuarioId || peticion.ViajeroId == usuarioId)
            select new
            {
                peticion.Estado,
                GrupoId = peticion.Estado == EstadoSolicitud.Aceptada
                    ? db.Conversaciones.Where(c => c.TrayectoId == trayectoId).Select(c => (int?)c.Id).SingleOrDefault()
                    : null
            }).SingleOrDefaultAsync(cancellationToken);

        return solicitud is null
            ? Results.NotFound()
            : Results.Ok(new Resolucion(solicitudId, solicitud.Estado.ToString(), solicitud.GrupoId));
    }

    internal static Task<IResult> AceptarAsync(
        int trayectoId, int solicitudId, ClaimsPrincipal usuario, TajamarDbContext db, RegistroBloqueos registro,
        ActualizacionesReservas actualizaciones, CancellationToken cancellationToken) =>
        ResolverAsync(trayectoId, solicitudId, EstadoSolicitud.Aceptada, usuario, db, actualizaciones,
            cancellationToken, registro);

    internal static Task<IResult> RechazarAsync(
        int trayectoId, int solicitudId, ClaimsPrincipal usuario, TajamarDbContext db,
        ActualizacionesReservas actualizaciones, CancellationToken cancellationToken) =>
        ResolverAsync(trayectoId, solicitudId, EstadoSolicitud.Rechazada, usuario, db, actualizaciones, cancellationToken);

    internal static Task<IResult> RetirarAsync(
        int trayectoId, int solicitudId, ClaimsPrincipal usuario, TajamarDbContext db,
        ActualizacionesReservas actualizaciones, CancellationToken cancellationToken) =>
        ResolverAsync(trayectoId, solicitudId, EstadoSolicitud.Retirada, usuario, db, actualizaciones, cancellationToken);

    internal static Task<IResult> CancelarAsync(
        int trayectoId, int solicitudId, ClaimsPrincipal usuario, TajamarDbContext db,
        ActualizacionesReservas actualizaciones, CancellationToken cancellationToken) =>
        ResolverAsync(trayectoId, solicitudId, EstadoSolicitud.Cancelada, usuario, db, actualizaciones, cancellationToken);

    private static async Task<IResult> ResolverAsync(
        int trayectoId, int solicitudId, EstadoSolicitud decision, ClaimsPrincipal usuario,
        TajamarDbContext db, ActualizacionesReservas actualizaciones, CancellationToken cancellationToken,
        RegistroBloqueos? registro = null)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(usuario);
        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var trayecto = await db.BloquearTrayectoAsync(trayectoId, cancellationToken);
        if (trayecto is null)
        {
            return Results.NotFound();
        }

        var solicitud = await db.Solicitudes.SingleOrDefaultAsync(
            s => s.Id == solicitudId && s.TrayectoId == trayectoId, cancellationToken);
        if (solicitud is null)
        {
            return Results.NotFound();
        }

        var actorAutorizado = decision is EstadoSolicitud.Retirada or EstadoSolicitud.Cancelada
            ? solicitud.ViajeroId
            : trayecto.ConductorId;
        if (usuarioId != actorAutorizado)
        {
            return Results.Forbid();
        }

        var ocupantes = registro is null ? [] :
            await ReglasBloqueo.BloquearCuentasDelTrayectoAsync(db, trayecto, solicitud.ViajeroId, cancellationToken);
        if (!await Permisos.EstaActivoAsync(db, usuarioId, cancellationToken))
        {
            return Results.Forbid();
        }

        var grupos = db.Conversaciones.Where(c => c.TrayectoId == trayectoId);
        var estadoRequerido = decision == EstadoSolicitud.Cancelada ? EstadoSolicitud.Aceptada : EstadoSolicitud.Pendiente;
        if (solicitud.Estado != estadoRequerido)
        {
            var grupoId = solicitud.Estado == EstadoSolicitud.Aceptada
                ? await grupos.Select(c => (int?)c.Id).SingleOrDefaultAsync(cancellationToken)
                : null;
            return Results.Conflict(new Resolucion(solicitudId, solicitud.Estado.ToString(), grupoId));
        }

        if (decision is EstadoSolicitud.Aceptada or EstadoSolicitud.Rechazada &&
            CaducidadSolicitudes.HaCaducado(solicitud, DateTimeOffset.UtcNow))
        {
            return Results.Conflict(new
            {
                Mensaje = "La solicitud ha caducado: pasaron 24 horas sin respuesta."
            });
        }

        Conversacion? grupo = null;
        IReadOnlyList<AvisoCierre> cierres = [];
        IReadOnlyList<AvisoIncorporacionTrayecto> avisosIncorporacion = [];
        if (decision == EstadoSolicitud.Aceptada)
        {
            if (!AdmiteReservas(trayecto))
            {
                return Results.Conflict(new { Mensaje = "El trayecto debe estar publicado y salir en el futuro." });
            }

            if (await TrayectosEndpoints.EventoCanceladoAsync(db, trayecto.EventoId, cancellationToken))
            {
                return Results.Conflict(new { Mensaje = "El evento vinculado al trayecto ha sido cancelado y no admite nuevas plazas." });
            }

            if (!await Permisos.EstaActivoAsync(db, solicitud.ViajeroId, cancellationToken))
            {
                return Results.Conflict(new { Mensaje = "La cuenta del viajero está inactiva." });
            }

            var plazasOcupadas = await db.ContarPlazasOcupadasAsync(trayectoId, cancellationToken);
            if (plazasOcupadas >= trayecto.Capacidad)
            {
                return Results.Conflict(new { Mensaje = "El trayecto está lleno." });
            }

            var destinatarios = await ReglasBloqueo.PrepararAceptacionAsync(registro!, trayecto,
                solicitud.ViajeroId, ocupantes, cancellationToken);
            if (destinatarios is null)
            {
                return ReglasBloqueo.InteraccionNoDisponible();
            }
            if (destinatarios.Length > 0)
            {
                var ahora = DateTimeOffset.UtcNow;
                avisosIncorporacion = await db.UsuariosPrueba
                    .Where(cuenta => cuenta.Activo && destinatarios.Contains(cuenta.Id))
                    .Select(cuenta => new AvisoIncorporacionTrayecto
                    {
                        DestinatarioId = cuenta.Id, SolicitudId = solicitud.Id, CreadoEn = ahora
                    })
                    .ToListAsync(cancellationToken);
                db.AvisosIncorporacionTrayecto.AddRange(avisosIncorporacion);
            }

            grupo = await grupos.SingleOrDefaultAsync(cancellationToken);
            if (grupo is null)
            {
                grupo = new Conversacion { TrayectoId = trayectoId };
                grupo.Miembros.Add(new MiembroConversacion { UsuarioId = trayecto.ConductorId });
                db.Conversaciones.Add(grupo);
            }

            grupo.Miembros.Add(new MiembroConversacion { UsuarioId = solicitud.ViajeroId });
            if (plazasOcupadas + 1 == trayecto.Capacidad)
            {
                cierres = await CerrarPendientesAsync(db, solicitud, cancellationToken);
            }
        }
        else if (decision == EstadoSolicitud.Cancelada)
        {
            await db.MiembrosConversacion
                .Where(m => m.UsuarioId == solicitud.ViajeroId && grupos.Any(g => g.Id == m.ConversacionId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (decision is EstadoSolicitud.Aceptada or EstadoSolicitud.Rechazada or EstadoSolicitud.Retirada)
        {
            await db.Conversaciones.Where(c => c.SolicitudId == solicitudId).ExecuteUpdateAsync(
                cambios => cambios.SetProperty(c => c.EscrituraCerrada, true), cancellationToken);
        }

        solicitud.Estado = decision;
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        if (grupo is not null)
        {
            await actualizaciones.PublicarAceptacionAsync(solicitud, grupo.Id, cierres);
            if (avisosIncorporacion.Count > 0)
            {
                await actualizaciones.PublicarViajeroBloqueadoAceptadoAsync(solicitud.Id, trayectoId, avisosIncorporacion);
                await actualizaciones.EnviarPushIncorporacionAsync(avisosIncorporacion);
            }
        }

        return Results.Ok(new Resolucion(solicitudId, solicitud.Estado.ToString(), grupo?.Id));
    }

    private static async Task<IReadOnlyList<AvisoCierre>> CerrarPendientesAsync(
        TajamarDbContext db, Solicitud aceptada, CancellationToken cancellationToken)
    {
        var pendientes = await db.Solicitudes.Where(s => s.TrayectoId == aceptada.TrayectoId &&
                s.Estado == EstadoSolicitud.Pendiente && s.Id != aceptada.Id)
            .ToListAsync(cancellationToken);
        if (pendientes.Count == 0)
        {
            return [];
        }

        var avisos = new List<AvisoCierre>(pendientes.Count);
        foreach (var pendiente in pendientes)
        {
            pendiente.Estado = EstadoSolicitud.Cerrada;
            avisos.Add(new AvisoCierre { SolicitudId = pendiente.Id, DestinatarioId = pendiente.ViajeroId });
        }

        var ids = avisos.Select(aviso => aviso.SolicitudId).ToArray();
        await db.Conversaciones.Where(c => c.SolicitudId.HasValue && ids.Contains(c.SolicitudId.Value))
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(c => c.EscrituraCerrada, true), cancellationToken);
        db.AvisosCierre.AddRange(avisos);
        return avisos;
    }

    private static bool AdmiteReservas(Trayecto trayecto) =>
        trayecto.Publicado && trayecto.Salida > DateTimeOffset.UtcNow;

    internal sealed record AvisoSolicitud(string? Aviso);
    private sealed record Resolucion(int SolicitudId, string Estado, int? GrupoId);
}
