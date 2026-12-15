using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Hackatones;

namespace Tajamar.Web.Asistente;

// Lo que el agente puede hacer: solo consultar. No envía nombres ni identificadores de personas.
internal static class HerramientasAsistente
{
    private const int Maximo = 20;

    internal static JsonArray Definiciones() => (JsonArray)JsonNode.Parse("""
        [
          {
            "type": "function",
            "function": {
              "name": "buscar_eventos",
              "description": "Eventos y charlas: fecha, lugar, web, apuntados y si el usuario asiste.",
              "parameters": {
                "type": "object",
                "properties": {
                  "texto": { "type": "string", "description": "Palabra del nombre o del lugar. Omitir para todos." },
                  "incluir_pasados": { "type": "boolean", "description": "Solo true si el usuario pide expresamente eventos pasados o ya celebrados. Por defecto false." }
                }
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "consultar_hackatones",
              "description": "Hackatones: fecha, lugar, estado, plazo de inscripción, tamaño y número de equipos.",
              "parameters": { "type": "object", "properties": {} }
            }
          }
        ]
        """)!;

    internal static async Task<string> EjecutarAsync(
        string? nombre, string? argumentos, int usuarioId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        object resultado = nombre switch
        {
            "buscar_eventos" => await BuscarEventosAsync(argumentos, usuarioId, db, cancellationToken),
            "consultar_hackatones" => await ConsultarHackatonesAsync(usuarioId, db, cancellationToken),
            _ => new { error = "Herramienta desconocida." }
        };
        return JsonSerializer.Serialize(resultado);
    }

    internal static string FechaEnMadrid(DateTimeOffset instante) =>
        TimeZoneInfo.ConvertTime(instante, TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid"))
            .ToString("dddd d 'de' MMMM 'de' yyyy, HH:mm", CultureInfo.GetCultureInfo("es-ES"));

    private static async Task<object> BuscarEventosAsync(
        string? argumentos, int usuarioId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var (texto, incluirPasados) = Leer(argumentos);
        var hoy = EventosEndpoints.InicioDeHoy();
        var consulta = db.Eventos.AsNoTracking();
        if (!incluirPasados)
        {
            consulta = consulta.Where(e => e.FechaHora >= hoy && !e.Finalizado);
        }

        if (!string.IsNullOrWhiteSpace(texto))
        {
            consulta = consulta.Where(e => e.Nombre.Contains(texto) || e.Direccion.Contains(texto));
        }

        var ordenados = incluirPasados
            ? consulta.OrderByDescending(e => e.FechaHora)
            : consulta.OrderBy(e => e.FechaHora);
        var eventos = await ordenados.Take(Maximo)
            .Select(e => new
            {
                e.Nombre, e.Direccion, e.FechaHora, e.Web, e.EsHackaton, e.Cancelado,
                Apuntados = db.Asistencias.Count(a => a.EventoId == e.Id),
                Asisto = db.Asistencias.Any(a => a.EventoId == e.Id && a.UsuarioId == usuarioId)
            })
            .ToListAsync(cancellationToken);
        return new
        {
            eventos = eventos.Select(e => new
            {
                e.Nombre, lugar = e.Direccion, fecha = FechaEnMadrid(e.FechaHora), e.Web, e.EsHackaton,
                e.Cancelado, e.Apuntados, usuarioAsiste = e.Asisto
            })
        };
    }

    private static async Task<object> ConsultarHackatonesAsync(
        int usuarioId, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var hoy = EventosEndpoints.InicioDeHoy();
        // Los borradores solo los ve quien los organiza.
        var fichas = await (
            from h in db.Hackatones.AsNoTracking()
            join e in db.Eventos on h.EventoId equals e.Id
            where h.Estado != EstadoHackaton.Borrador || h.OrganizadorId == usuarioId
            orderby e.FechaHora descending
            select new
            {
                e.Nombre, e.Direccion, e.FechaHora, e.Finalizado, e.Cancelado, h.Descripcion, h.Estado,
                h.FechaLimiteInscripcion, h.MinMiembrosEquipo, h.MaxMiembrosEquipo,
                Equipos = db.Equipos.Count(q => q.HackatonId == h.Id)
            })
            .Take(Maximo)
            .ToListAsync(cancellationToken);
        return new
        {
            hackatones = fichas.Select(h => new
            {
                h.Nombre,
                lugar = h.Direccion,
                fecha = FechaEnMadrid(h.FechaHora),
                h.Cancelado,
                descripcion = h.Descripcion is { Length: > 300 } larga ? larga[..300] : h.Descripcion,
                estado = InscripcionesHackaton.CalcularEstadoEfectivo(
                    h.Estado, h.FechaLimiteInscripcion, h.FechaHora, h.Finalizado, DateTimeOffset.UtcNow, hoy)
                    .ToString(),
                limiteInscripcion = FechaEnMadrid(h.FechaLimiteInscripcion),
                miembrosPorEquipo = $"{h.MinMiembrosEquipo}-{h.MaxMiembrosEquipo}",
                h.Equipos
            })
        };
    }

    private static (string? Texto, bool IncluirPasados) Leer(string? argumentos)
    {
        try
        {
            var datos = JsonNode.Parse(string.IsNullOrWhiteSpace(argumentos) ? "{}" : argumentos) as JsonObject;
            var texto = datos?["texto"] is JsonValue t && t.TryGetValue<string>(out var valor) ? valor : null;
            var pasados = datos?["incluir_pasados"] is JsonValue p && p.TryGetValue<bool>(out var si) && si;
            return (texto, pasados);
        }
        catch (JsonException)
        {
            return (null, false);
        }
    }
}
