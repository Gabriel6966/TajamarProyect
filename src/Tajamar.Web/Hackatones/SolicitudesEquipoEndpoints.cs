using System.Data;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Hackatones;

// Ciclo de solicitudes de unión: crear, aceptar, rechazar y retirar.
internal static class SolicitudesEquipoEndpoints
{
    // Solicitudes pendientes de un equipo. Solo su capitán puede verlas para poder aceptarlas o
    // rechazarlas; el resto de usuarios no necesita conocer quién quiere entrar.
    internal static async Task<IResult> ListarAsync(
        int hackatonId, int equipoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);

        if (!await db.Equipos.AnyAsync(e => e.Id == equipoId && e.HackatonId == hackatonId, cancellationToken))
        {
            return Results.NotFound();
        }

        if (!await db.MiembrosEquipo.AnyAsync(
                m => m.EquipoId == equipoId && m.UsuarioId == usuarioId &&
                    m.Estado == EstadoMiembroEquipo.Activo && m.Rol == RolMiembroEquipo.Capitan,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var solicitudes = await db.SolicitudesEquipo
            .Where(s => s.EquipoId == equipoId && s.Estado == EstadoSolicitudEquipo.Pendiente)
            .OrderBy(s => s.CreadaEn).ThenBy(s => s.Id)
            .Select(s => new { s.Id, s.UsuarioId, s.CreadaEn })
            .ToListAsync(cancellationToken);

        var usuarioIds = solicitudes.Select(s => s.UsuarioId).Distinct().ToArray();
        var nombres = await db.UsuariosPrueba
            .Where(u => usuarioIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Nombre })
            .ToDictionaryAsync(u => u.Id, u => u.Nombre, cancellationToken);

        return Results.Ok(solicitudes.Select(s => new SolicitudCandidatoVista(
            s.Id, equipoId, s.UsuarioId, nombres.GetValueOrDefault(s.UsuarioId, string.Empty), s.CreadaEn))
            .ToArray());
    }

    // Un usuario activo sin equipo en el hackatón solicita unirse a un equipo abierto con plazas.
    // El índice único filtrado deja una sola solicitud Pendiente por usuario y equipo, también
    // ante envíos simultáneos.
    internal static async Task<IResult> CrearAsync(
        int hackatonId, int equipoId, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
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

        var equipo = await db.Equipos
            .Where(e => e.Id == equipoId && e.HackatonId == hackatonId)
            .Select(e => new { e.Id, e.Estado, e.CapacidadMaxima })
            .SingleOrDefaultAsync(cancellationToken);
        if (equipo is null)
        {
            return Results.NotFound();
        }

        // Inscripciones abiertas: estado, plazo vigente y evento vinculado no finalizado ni cancelado.
        if (!await InscripcionesHackaton.EstanAbiertasAsync(db, hackatonId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "El hackatón no admite solicitudes: plazo cerrado o evento finalizado o cancelado." });
        }

        if (await db.MiembrosEquipo.AnyAsync(
                m => m.HackatonId == hackatonId && m.UsuarioId == usuarioId && m.Estado == EstadoMiembroEquipo.Activo,
                cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "Ya perteneces a un equipo de este hackatón." });
        }

        if (equipo.Estado != EstadoEquipo.Abierto)
        {
            return Results.Conflict(new { Mensaje = "El equipo no admite solicitudes." });
        }

        var ocupadas = await db.MiembrosEquipo.CountAsync(
            m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo, cancellationToken);
        if (ocupadas >= equipo.CapacidadMaxima)
        {
            return Results.Conflict(new { Mensaje = "El equipo no tiene plazas libres." });
        }

        if (await db.SolicitudesEquipo.AnyAsync(
                s => s.EquipoId == equipoId && s.UsuarioId == usuarioId && s.Estado == EstadoSolicitudEquipo.Pendiente,
                cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "Ya tienes una solicitud pendiente para este equipo." });
        }

        var solicitud = new SolicitudEquipo
        {
            EquipoId = equipoId,
            UsuarioId = usuarioId,
            Estado = EstadoSolicitudEquipo.Pendiente
        };
        db.SolicitudesEquipo.Add(solicitud);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Otro envío concurrente insertó la solicitud primero: la única pendiente ya existe.
            return Results.Conflict(new { Mensaje = "Ya tienes una solicitud pendiente para este equipo." });
        }

        return Results.Created(
            $"/api/hackatones/{hackatonId}/equipos/{equipoId}/solicitudes/{solicitud.Id}",
            new SolicitudVista(solicitud.Id, equipoId, solicitud.UsuarioId, solicitud.Estado.ToString()));
    }

    internal static Task<IResult> AceptarAsync(
        int hackatonId, int equipoId, int solicitudId, HttpContext http, TajamarDbContext db,
        ActualizacionesHackatones actualizaciones, CancellationToken cancellationToken) =>
        ResolverAsync(
            hackatonId, equipoId, solicitudId, EstadoSolicitudEquipo.Aceptada, http, db, actualizaciones, cancellationToken);

    internal static Task<IResult> RechazarAsync(
        int hackatonId, int equipoId, int solicitudId, HttpContext http, TajamarDbContext db,
        ActualizacionesHackatones actualizaciones, CancellationToken cancellationToken) =>
        ResolverAsync(
            hackatonId, equipoId, solicitudId, EstadoSolicitudEquipo.Rechazada, http, db, actualizaciones, cancellationToken);

    internal static Task<IResult> RetirarAsync(
        int hackatonId, int equipoId, int solicitudId, HttpContext http, TajamarDbContext db,
        ActualizacionesHackatones actualizaciones, CancellationToken cancellationToken) =>
        ResolverAsync(
            hackatonId, equipoId, solicitudId, EstadoSolicitudEquipo.Retirada, http, db, actualizaciones, cancellationToken);

    private static async Task<IResult> ResolverAsync(
        int hackatonId, int equipoId, int solicitudId, EstadoSolicitudEquipo decision,
        HttpContext http, TajamarDbContext db, ActualizacionesHackatones actualizaciones,
        CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        // El bloqueo del equipo se conserva hasta el commit: dos aceptaciones simultáneas sobre
        // la última plaza se serializan y solo una ocupa la plaza.
        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        if (decision == EstadoSolicitudEquipo.Aceptada)
        {
            // Aceptar consume aforo global, también entre equipos distintos.
            await db.BloquearHackatonAsync(hackatonId, cancellationToken);
        }

        var equipo = await db.BloquearEquipoAsync(equipoId, cancellationToken);
        if (equipo is null || equipo.HackatonId != hackatonId)
        {
            return Results.NotFound();
        }

        var solicitud = await db.SolicitudesEquipo.SingleOrDefaultAsync(
            s => s.Id == solicitudId && s.EquipoId == equipoId, cancellationToken);
        if (solicitud is null)
        {
            return Results.NotFound();
        }

        // Retirar es cosa del solicitante; aceptar y rechazar, del capitán del equipo.
        var autorizado = decision == EstadoSolicitudEquipo.Retirada
            ? solicitud.UsuarioId == usuarioId
            : await db.MiembrosEquipo.AnyAsync(
                m => m.EquipoId == equipoId && m.UsuarioId == usuarioId &&
                    m.Estado == EstadoMiembroEquipo.Activo && m.Rol == RolMiembroEquipo.Capitan,
                cancellationToken);
        if (!autorizado || !await Permisos.EstaActivoAsync(db, usuarioId, cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        // Una solicitud ya resuelta no vuelve a consumir plaza ni a duplicar el miembro.
        if (solicitud.Estado != EstadoSolicitudEquipo.Pendiente)
        {
            return Results.Conflict(new SolicitudVista(
                solicitud.Id, equipoId, solicitud.UsuarioId, solicitud.Estado.ToString()));
        }

        IReadOnlyList<AvisoEquipo> cierres = [];
        if (decision == EstadoSolicitudEquipo.Aceptada)
        {
            // Inscripciones abiertas: estado, plazo vigente y evento vinculado no finalizado ni cancelado.
            if (!await InscripcionesHackaton.EstanAbiertasAsync(db, hackatonId, cancellationToken) ||
                equipo.Estado != EstadoEquipo.Abierto)
            {
                return Results.Conflict(new { Mensaje = "El equipo o el hackatón no admiten nuevas incorporaciones." });
            }

            if (!await Permisos.EstaActivoAsync(db, solicitud.UsuarioId, cancellationToken))
            {
                return Results.Conflict(new { Mensaje = "La cuenta del candidato está inactiva." });
            }

            if (await db.MiembrosEquipo.AnyAsync(
                    m => m.HackatonId == hackatonId && m.UsuarioId == solicitud.UsuarioId &&
                        m.Estado == EstadoMiembroEquipo.Activo,
                    cancellationToken))
            {
                return Results.Conflict(new { Mensaje = "El candidato ya pertenece a un equipo de este hackatón." });
            }

            var ocupadas = await db.MiembrosEquipo.CountAsync(
                m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo, cancellationToken);
            if (ocupadas >= equipo.CapacidadMaxima)
            {
                return Results.Conflict(new { Mensaje = "El equipo no tiene plazas libres." });
            }

            if (!await InscripcionesHackaton.HayAforoDisponibleAsync(db, hackatonId, cancellationToken))
            {
                return Results.Conflict(new { Mensaje = "El hackatón ha alcanzado su aforo total de participantes." });
            }

            db.MiembrosEquipo.Add(new MiembroEquipo
            {
                EquipoId = equipoId,
                HackatonId = hackatonId,
                UsuarioId = solicitud.UsuarioId,
                Rol = RolMiembroEquipo.Miembro
            });

            var conversacion = await db.Conversaciones
                .Include(c => c.Miembros)
                .SingleOrDefaultAsync(c => c.EquipoId == equipoId, cancellationToken);
            if (conversacion is null)
            {
                conversacion = new Conversacion { EquipoId = equipoId };
                var actuales = await db.MiembrosEquipo
                    .Where(m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo)
                    .Select(m => m.UsuarioId)
                    .ToListAsync(cancellationToken);
                foreach (var id in actuales.Append(solicitud.UsuarioId).Distinct())
                {
                    conversacion.Miembros.Add(new MiembroConversacion { UsuarioId = id });
                }

                db.Conversaciones.Add(conversacion);
            }
            else if (conversacion.Miembros.All(m => m.UsuarioId != solicitud.UsuarioId))
            {
                conversacion.Miembros.Add(new MiembroConversacion { UsuarioId = solicitud.UsuarioId });
            }

            // Al aceptar (D-03) se cierran las demás solicitudes pendientes del candidato en otros equipos
            // del hackatón; si además se ocupa la última plaza, se cierra el equipo y el resto de sus pendientes.
            var equipoLleno = ocupadas + 1 >= equipo.CapacidadMaxima;
            if (equipoLleno)
            {
                equipo.Estado = EstadoEquipo.Completo;
            }

            cierres = await CerrarPendientesAsync(db, hackatonId, equipoId, equipoLleno, solicitud, cancellationToken);
        }

        solicitud.Estado = decision;
        solicitud.ResueltaEn = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        if (decision == EstadoSolicitudEquipo.Aceptada)
        {
            await actualizaciones.PublicarAceptacionAsync(solicitud, equipoId, cierres);
        }

        return Results.Ok(new SolicitudVista(solicitud.Id, equipoId, solicitud.UsuarioId, solicitud.Estado.ToString()));
    }

    // Cierra las solicitudes pendientes del recién aceptado en otros equipos del mismo hackatón y,
    // si el equipo se llena, también las demás pendientes del equipo, dejando un aviso por cierre.
    private static async Task<IReadOnlyList<AvisoEquipo>> CerrarPendientesAsync(
        TajamarDbContext db, int hackatonId, int equipoId, bool equipoLleno, SolicitudEquipo aceptada,
        CancellationToken cancellationToken)
    {
        var pendientes = await db.SolicitudesEquipo
            .Where(s => s.Estado == EstadoSolicitudEquipo.Pendiente && s.Id != aceptada.Id &&
                ((equipoLleno && s.EquipoId == equipoId) ||
                 (s.UsuarioId == aceptada.UsuarioId &&
                  db.Equipos.Any(e => e.Id == s.EquipoId && e.HackatonId == hackatonId))))
            .ToListAsync(cancellationToken);
        if (pendientes.Count == 0)
        {
            return [];
        }

        var ahora = DateTimeOffset.UtcNow;
        var avisos = new List<AvisoEquipo>(pendientes.Count);
        foreach (var pendiente in pendientes)
        {
            pendiente.Estado = EstadoSolicitudEquipo.Cerrada;
            pendiente.ResueltaEn = ahora;
            avisos.Add(new AvisoEquipo { SolicitudId = pendiente.Id, DestinatarioId = pendiente.UsuarioId });
        }

        db.AvisosEquipo.AddRange(avisos);
        return avisos;
    }
}

// Vista de una solicitud de unión con su estado actual.
internal sealed record SolicitudVista(int Id, int EquipoId, int UsuarioId, string Estado);

// Solicitud pendiente vista por el capitán del equipo, con el nombre del candidato.
internal sealed record SolicitudCandidatoVista(
    int Id, int EquipoId, int UsuarioId, string Nombre, DateTimeOffset CreadaEn);
