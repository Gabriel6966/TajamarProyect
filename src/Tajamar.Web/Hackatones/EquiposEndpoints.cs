using System.Data;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Hackatones;

// Crear, entrar, salir y buscar; un equipo por usuario y hackatón.
internal static class EquiposEndpoints
{
    // Lista los equipos abiertos con plazas libres que buscan las habilidades indicadas.
    internal static async Task<IResult> ListarAsync(
        int hackatonId, string[]? habilidad, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var estado = await db.Hackatones
            .Where(h => h.Id == hackatonId)
            .Select(h => (EstadoHackaton?)h.Estado)
            .SingleOrDefaultAsync(cancellationToken);
        if (estado is null)
        {
            return Results.NotFound();
        }

        // Un hackatón cerrado, vencido o con evento cancelado/finalizado no admite búsqueda de vacantes.
        if (estado != EstadoHackaton.Abierto || !await InscripcionesHackaton.EstanAbiertasAsync(db, hackatonId, cancellationToken))
        {
            return Results.Ok(Array.Empty<EquipoVista>());
        }

        var equipos = AbiertosConPlazas(db, hackatonId);
        foreach (var buscada in Normalizar(habilidad))
        {
            var esperada = buscada;
            equipos = equipos.Where(e =>
                db.EquipoHabilidades.Any(h => h.EquipoId == e.Id && h.Habilidad == esperada));
        }

        return Results.Ok(await ProyectarAsync(db, equipos, cancellationToken));
    }

    // Crea un equipo en un hackatón abierto y registra al creador como capitán (1 plaza ocupada).
    internal static async Task<IResult> CrearAsync(
        int hackatonId, NuevoEquipo peticion, HttpContext http, TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        // Con el acceso real la sesión va en una cookie y hay que comprobar el token CSRF.
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var hackaton = await db.Hackatones.SingleOrDefaultAsync(h => h.Id == hackatonId, cancellationToken);
        if (hackaton is null)
        {
            return Results.NotFound();
        }

        if (!await Permisos.EstaActivoAsync(db, usuarioId, cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        // Inscripciones abiertas: estado, plazo vigente y evento vinculado no finalizado ni cancelado.
        if (!await InscripcionesHackaton.EstanAbiertasAsync(db, hackatonId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "El hackatón no admite inscripciones: plazo cerrado o evento finalizado o cancelado." });
        }

        var nombre = peticion.Nombre?.Trim();
        var descripcion = string.IsNullOrWhiteSpace(peticion.Descripcion) ? null : peticion.Descripcion.Trim();
        var habilidades = Normalizar(peticion.Habilidades);
        var capacidad = peticion.CapacidadMaxima ?? hackaton.MaxMiembrosEquipo;

        if (string.IsNullOrEmpty(nombre) || nombre.Length > 120 || descripcion is { Length: > 2000 })
        {
            return Results.BadRequest(new { Mensaje = "El nombre es obligatorio (máximo 120) y la descripción no supera 2000 caracteres." });
        }

        if (habilidades.Any(h => h.Length > 60))
        {
            return Results.BadRequest(new { Mensaje = "Cada habilidad admite como máximo 60 caracteres." });
        }

        if (capacidad < hackaton.MinMiembrosEquipo || capacidad > hackaton.MaxMiembrosEquipo)
        {
            return Results.BadRequest(new { Mensaje = $"La capacidad debe estar entre {hackaton.MinMiembrosEquipo} y {hackaton.MaxMiembrosEquipo}." });
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await db.BloquearHackatonAsync(hackatonId, cancellationToken);
        if (!await InscripcionesHackaton.HayAforoDisponibleAsync(db, hackatonId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "El hackatón ha alcanzado su aforo total de participantes." });
        }

        if (await db.MiembrosEquipo.AnyAsync(
                m => m.HackatonId == hackatonId && m.UsuarioId == usuarioId && m.Estado == EstadoMiembroEquipo.Activo,
                cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "Ya perteneces a un equipo de este hackatón." });
        }

        if (await db.Equipos.AnyAsync(e => e.HackatonId == hackatonId && e.Nombre == nombre, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "Ya existe un equipo con ese nombre en el hackatón." });
        }

        var equipo = new Equipo
        {
            HackatonId = hackatonId,
            Nombre = nombre,
            Descripcion = descripcion,
            CapacidadMaxima = capacidad
        };
        db.Equipos.Add(equipo);
        await db.SaveChangesAsync(cancellationToken);

        db.MiembrosEquipo.Add(new MiembroEquipo
        {
            EquipoId = equipo.Id,
            HackatonId = hackatonId,
            UsuarioId = usuarioId,
            Rol = RolMiembroEquipo.Capitan
        });
        db.EquipoHabilidades.AddRange(habilidades.Select(h => new EquipoHabilidad { EquipoId = equipo.Id, Habilidad = h }));
        var conversacion = new Conversacion { EquipoId = equipo.Id };
        conversacion.Miembros.Add(new MiembroConversacion { UsuarioId = usuarioId });
        db.Conversaciones.Add(conversacion);
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        return Results.Created($"/api/hackatones/{hackatonId}/equipos/{equipo.Id}", new EquipoVista(
            equipo.Id, hackatonId, equipo.Nombre, equipo.Descripcion, equipo.CapacidadMaxima,
            equipo.Estado.ToString(), equipo.CapacidadMaxima - 1, habilidades));
    }

    // Un miembro activo abandona su equipo antes del cierre de inscripciones: su membresía pasa
    // a Baja, se libera una plaza y el equipo vuelve a Abierto si estaba Completo. Si era el
    // capitán, el rol pasa al miembro más antiguo; si no queda nadie, el equipo se disuelve.
    internal static async Task<IResult> AbandonarAsync(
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

        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var equipo = await db.BloquearEquipoAsync(equipoId, cancellationToken);
        if (equipo is null || equipo.HackatonId != hackatonId)
        {
            return Results.NotFound();
        }

        if (!await InscripcionesHackaton.EstanAbiertasAsync(db, hackatonId, cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "Las inscripciones del hackatón ya están cerradas." });
        }

        var miembros = await db.MiembrosEquipo
            .Where(m => m.EquipoId == equipoId && m.Estado == EstadoMiembroEquipo.Activo)
            .OrderBy(m => m.FechaAlta).ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);
        var propio = miembros.SingleOrDefault(m => m.UsuarioId == usuarioId);
        if (propio is null)
        {
            return Results.Conflict(new { Mensaje = "No perteneces a este equipo." });
        }

        propio.Estado = EstadoMiembroEquipo.Baja;
        var restantes = miembros.Where(m => m.UsuarioId != usuarioId).ToList();
        if (restantes.Count == 0)
        {
            equipo.Estado = EstadoEquipo.Disuelto;
        }
        else
        {
            if (equipo.Estado == EstadoEquipo.Completo)
            {
                equipo.Estado = EstadoEquipo.Abierto;
            }

            if (propio.Rol == RolMiembroEquipo.Capitan)
            {
                restantes[0].Rol = RolMiembroEquipo.Capitan;
            }
        }

        var conversacion = await db.Conversaciones.SingleOrDefaultAsync(c => c.EquipoId == equipoId, cancellationToken);
        if (conversacion is not null)
        {
            var miembroChat = await db.MiembrosConversacion.SingleOrDefaultAsync(
                m => m.ConversacionId == conversacion.Id && m.UsuarioId == usuarioId, cancellationToken);
            if (miembroChat is not null)
            {
                db.MiembrosConversacion.Remove(miembroChat);
            }

            if (restantes.Count == 0)
            {
                conversacion.EscrituraCerrada = true;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        var vista = await ProyectarAsync(db, db.Equipos.Where(e => e.Id == equipoId), cancellationToken);
        return Results.Ok(vista.Single());
    }

    // Equipos en estado Abierto con al menos una plaza libre.
    private static IQueryable<Equipo> AbiertosConPlazas(TajamarDbContext db, int hackatonId) =>
        db.Equipos.Where(e => e.HackatonId == hackatonId && e.Estado == EstadoEquipo.Abierto &&
            e.CapacidadMaxima > db.MiembrosEquipo.Count(
                m => m.EquipoId == e.Id && m.Estado == EstadoMiembroEquipo.Activo));

    // Proyecta los equipos con sus plazas libres y habilidades buscadas.
    internal static async Task<IReadOnlyList<EquipoVista>> ProyectarAsync(
        TajamarDbContext db, IQueryable<Equipo> equipos, CancellationToken cancellationToken)
    {
        var lista = await equipos.OrderBy(e => e.Id).ToListAsync(cancellationToken);
        if (lista.Count == 0)
        {
            return [];
        }

        var ids = lista.Select(e => e.Id).ToArray();
        var ocupadas = await db.MiembrosEquipo
            .Where(m => ids.Contains(m.EquipoId) && m.Estado == EstadoMiembroEquipo.Activo)
            .GroupBy(m => m.EquipoId)
            .Select(grupo => new { EquipoId = grupo.Key, Total = grupo.Count() })
            .ToDictionaryAsync(x => x.EquipoId, x => x.Total, cancellationToken);
        var habilidades = await db.EquipoHabilidades
            .Where(h => ids.Contains(h.EquipoId))
            .OrderBy(h => h.Habilidad)
            .ToListAsync(cancellationToken);

        return lista.Select(e => new EquipoVista(
            e.Id, e.HackatonId, e.Nombre, e.Descripcion, e.CapacidadMaxima, e.Estado.ToString(),
            e.CapacidadMaxima - ocupadas.GetValueOrDefault(e.Id),
            habilidades.Where(h => h.EquipoId == e.Id).Select(h => h.Habilidad).ToArray())).ToArray();
    }

    private static string[] Normalizar(string[]? habilidades) =>
        habilidades?.Select(h => h.Trim())
            .Where(h => h.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];
}

// Vista de un equipo con sus plazas libres y habilidades buscadas.
internal sealed record EquipoVista(
    int Id, int HackatonId, string Nombre, string? Descripcion, int CapacidadMaxima, string Estado,
    int PlazasLibres, IReadOnlyList<string> Habilidades);

internal sealed record NuevoEquipo(string? Nombre, string? Descripcion, int? CapacidadMaxima, string[]? Habilidades);
