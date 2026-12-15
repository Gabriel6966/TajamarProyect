using System.Data;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Acceso;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Hackatones;

// Publicación y consulta de la clasificación final del hackatón.
internal static class ResultadosEndpoints
{
    // El organizador cierra las inscripciones y publica la clasificación asignando una posición
    // única a cada equipo. Al publicarse, el hackatón pasa a Finalizado y se bloquean los cambios.
    internal static async Task<IResult> PublicarAsync(
        int hackatonId, PublicarResultados peticion, HttpContext http, TajamarDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await EventosEndpoints.TokenValidoAsync(http))
        {
            return EventosEndpoints.TokenNoValido();
        }

        var usuarioId = AccesoDesarrollo.ObtenerUsuarioId(http.User);
        var entradas = peticion.Resultados ?? [];
        if (entradas.Count == 0)
        {
            return Results.BadRequest(new { Mensaje = "Debes indicar al menos un resultado." });
        }

        if (entradas.Any(r => r.Posicion <= 0) ||
            entradas.Select(r => r.Posicion).Distinct().Count() != entradas.Count ||
            entradas.Select(r => r.EquipoId).Distinct().Count() != entradas.Count ||
            entradas.Any(r => r.Mencion is { Length: > 300 }))
        {
            return Results.BadRequest(new { Mensaje = "Cada equipo y cada posición aparecen una sola vez, con mención de hasta 300 caracteres." });
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var hackaton = await db.Hackatones.SingleOrDefaultAsync(h => h.Id == hackatonId, cancellationToken);
        if (hackaton is null)
        {
            return Results.NotFound();
        }

        if (!await Permisos.EstaActivoAsync(db, usuarioId, cancellationToken) || hackaton.OrganizadorId != usuarioId)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        // Publicar resultados cierra el hackatón una única vez.
        if (hackaton.Estado == EstadoHackaton.Finalizado)
        {
            return Results.Conflict(new { Mensaje = "El hackatón ya tiene resultados publicados." });
        }

        if (await db.Eventos.Where(e => e.Id == hackaton.EventoId).Select(e => e.Cancelado)
                .SingleAsync(cancellationToken))
        {
            return Results.Conflict(new { Mensaje = "No se pueden publicar resultados de un hackatón cuyo evento está cancelado." });
        }

        var equiposDelHackaton = await db.Equipos
            .Where(e => e.HackatonId == hackatonId)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);
        if (entradas.Any(r => !equiposDelHackaton.Contains(r.EquipoId)))
        {
            return Results.BadRequest(new { Mensaje = "Algún equipo no pertenece al hackatón." });
        }

        // Solo se clasifican equipos que llegan al mínimo de miembros del hackatón.
        var equiposCompletos = await db.MiembrosEquipo
            .Where(m => m.HackatonId == hackatonId && m.Estado == EstadoMiembroEquipo.Activo)
            .GroupBy(m => m.EquipoId)
            .Where(g => g.Count() >= hackaton.MinMiembrosEquipo)
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);
        if (entradas.Any(r => !equiposCompletos.Contains(r.EquipoId)))
        {
            return Results.BadRequest(new { Mensaje = $"Solo se pueden publicar equipos con al menos {hackaton.MinMiembrosEquipo} miembros." });
        }

        db.ResultadosHackaton.AddRange(entradas.Select(r => new ResultadoHackaton
        {
            HackatonId = hackatonId,
            EquipoId = r.EquipoId,
            Posicion = r.Posicion,
            Puntuacion = r.Puntuacion,
            Mencion = string.IsNullOrWhiteSpace(r.Mencion) ? null : r.Mencion.Trim()
        }));
        hackaton.Estado = EstadoHackaton.Finalizado;
        var conversaciones = await db.Conversaciones
            .Where(c => c.EquipoId != null && equiposDelHackaton.Contains(c.EquipoId.Value))
            .ToListAsync(cancellationToken);
        foreach (var conversacion in conversaciones)
        {
            conversacion.EscrituraCerrada = true;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { Mensaje = "Algún equipo o posición entra en conflicto con los resultados ya publicados." });
        }

        await transaccion.CommitAsync(cancellationToken);
        return Results.Ok(await ProyectarAsync(db, hackatonId, cancellationToken));
    }

    // Tabla de resultados ordenada por posición con los integrantes finales de cada equipo.
    internal static async Task<IResult> ConsultarAsync(
        int hackatonId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Hackatones.AnyAsync(h => h.Id == hackatonId, cancellationToken))
        {
            return Results.NotFound();
        }

        return Results.Ok(await ProyectarAsync(db, hackatonId, cancellationToken));
    }

    internal static async Task<IReadOnlyList<ResultadoVista>> ProyectarAsync(
        TajamarDbContext db, int hackatonId, CancellationToken cancellationToken)
    {
        var resultados = await db.ResultadosHackaton
            .Where(r => r.HackatonId == hackatonId)
            .OrderBy(r => r.Posicion)
            .Select(r => new { r.EquipoId, r.Posicion, r.Puntuacion, r.Mencion })
            .ToListAsync(cancellationToken);
        if (resultados.Count == 0)
        {
            return [];
        }

        var equipoIds = resultados.Select(r => r.EquipoId).ToArray();
        var nombres = await db.Equipos
            .Where(e => equipoIds.Contains(e.Id))
            .Select(e => new { e.Id, e.Nombre })
            .ToDictionaryAsync(e => e.Id, e => e.Nombre, cancellationToken);
        var integrantes = await db.MiembrosEquipo
            .Where(m => equipoIds.Contains(m.EquipoId) && m.Estado == EstadoMiembroEquipo.Activo)
            .OrderBy(m => m.FechaAlta).ThenBy(m => m.Id)
            .Select(m => new { m.EquipoId, m.UsuarioId, m.Rol })
            .ToListAsync(cancellationToken);
        var usuarioIds = integrantes.Select(i => i.UsuarioId).Distinct().ToArray();
        var usuarios = await db.UsuariosPrueba
            .Where(u => usuarioIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Nombre })
            .ToDictionaryAsync(u => u.Id, u => u.Nombre, cancellationToken);

        return resultados.Select(r => new ResultadoVista(
            r.Posicion, r.EquipoId, nombres.GetValueOrDefault(r.EquipoId, string.Empty),
            r.Puntuacion, r.Mencion,
            integrantes.Where(i => i.EquipoId == r.EquipoId)
                .Select(i => new IntegranteVista(
                    i.UsuarioId, usuarios.GetValueOrDefault(i.UsuarioId, string.Empty), i.Rol.ToString()))
                .ToArray())).ToArray();
    }
}

// Cuerpo de la publicación: posición, puntuación y mención de cada equipo participante.
internal sealed record PublicarResultados(IReadOnlyList<EntradaResultado>? Resultados);

internal sealed record EntradaResultado(int EquipoId, int Posicion, decimal? Puntuacion, string? Mencion);

// Fila de la tabla de resultados con los integrantes finales del equipo.
internal sealed record ResultadoVista(
    int Posicion, int EquipoId, string EquipoNombre, decimal? Puntuacion, string? Mencion,
    IReadOnlyList<IntegranteVista> Integrantes);

internal sealed record IntegranteVista(int UsuarioId, string Nombre, string Rol);
