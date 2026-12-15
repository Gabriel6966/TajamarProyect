using System.Globalization;
using System.Text.Encodings.Web;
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

    // Sin escapar acentos ni símbolos: ocupa menos y los datos personales se detectan tal como se escriben.
    private static readonly JsonSerializerOptions OpcionesJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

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
          },
          {
            "type": "function",
            "function": {
              "name": "buscar_normas",
              "description": "Busca en la documentación de TajaCar cómo funciona la aplicación y sus normas: eventos, agenda, avisos, Telegram, hackatones y equipos, coche compartido, cuenta, denuncias, bloqueos, privacidad, accesibilidad y qué puede hacer TajaBot. Úsala para preguntas de cómo funciona algo o qué reglas hay.",
              "parameters": {
                "type": "object",
                "properties": {
                  "consulta": { "type": "string", "description": "Palabras clave en español, por ejemplo: capitán abandona equipo, plazo solicitud coche, avisos Telegram." }
                },
                "required": ["consulta"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "preparar_evento",
              "description": "Prepara el borrador de un evento nuevo. NO lo publica: la persona lo revisa en pantalla y lo publica ella con un botón. Úsala solo si pide crear un evento y ya tienes nombre, dirección, fecha, hora y web. Si falta algún dato, pídeselo antes.",
              "parameters": {
                "type": "object",
                "properties": {
                  "nombre": { "type": "string" },
                  "direccion": { "type": "string" },
                  "fecha": { "type": "string", "description": "AAAA-MM-DD, fecha futura." },
                  "hora": { "type": "string", "description": "HH:mm, hora de Madrid." },
                  "web": { "type": "string", "description": "Dirección web que empiece por http o https." }
                },
                "required": ["nombre", "direccion", "fecha", "hora", "web"]
              }
            }
          }
        ]
        """)!;

    internal static async Task<string> EjecutarAsync(
        string? nombre, string? argumentos, int usuarioId, TajamarDbContext db, BorradorPendiente borrador,
        CancellationToken cancellationToken)
    {
        object resultado = nombre switch
        {
            "buscar_eventos" => await BuscarEventosAsync(argumentos, usuarioId, db, cancellationToken),
            "consultar_hackatones" => await ConsultarHackatonesAsync(usuarioId, db, cancellationToken),
            "buscar_normas" => BuscarNormas(argumentos),
            "preparar_evento" => PrepararEvento(argumentos, borrador),
            _ => new { error = "Herramienta desconocida." }
        };
        // Lo último antes de salir hacia la IA: se ocultan correos, teléfonos, documentos e IBAN.
        return FiltroPrivacidad.Enmascarar(JsonSerializer.Serialize(resultado, OpcionesJson));
    }

    private static object BuscarNormas(string? argumentos)
    {
        string? consulta = null;
        try
        {
            consulta = (JsonNode.Parse(string.IsNullOrWhiteSpace(argumentos) ? "{}" : argumentos) as JsonObject)?["consulta"]
                is JsonValue valor && valor.TryGetValue<string>(out var texto) ? texto : null;
        }
        catch (JsonException)
        {
            // Sin consulta válida no hay fragmentos.
        }

        var fragmentos = BaseConocimiento.Buscar(consulta);
        if (fragmentos.Count == 0)
        {
            return new { fragmentos = Array.Empty<object>(), aviso = "No hay nada sobre eso en la documentación. Di que no lo sabes." };
        }

        return new
        {
            fragmentos = fragmentos
                .Select(f => new { documento = f.Documento, apartado = f.Apartado, texto = f.Texto })
                .ToArray()
        };
    }

    private static object PrepararEvento(string? argumentos, BorradorPendiente borrador)
    {
        var (preparado, error) = PreparadorEventos.Preparar(argumentos, DateTimeOffset.UtcNow);
        if (preparado is null)
        {
            return new { error };
        }

        borrador.Evento = preparado;
        return new
        {
            estado = "borrador_preparado",
            aviso = "El borrador ya está en pantalla. La persona debe revisarlo y pulsar Publicar. Todavía NO está publicado: no digas que lo está."
        };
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
