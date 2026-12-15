using System.Globalization;
using System.Text.Json.Nodes;
using Tajamar.Web.Eventos;

namespace Tajamar.Web.Asistente;

// Lo que TajaBot propone al crear un evento. Nunca se guarda desde aquí: la persona lo revisa en pantalla
// y lo publica ella con el mismo endpoint y las mismas reglas que el formulario.
internal sealed record BorradorEvento(string Nombre, string Direccion, string Fecha, string Hora, string Web);

// Recoge el borrador que prepara el agente durante una pregunta.
internal sealed class BorradorPendiente
{
    public BorradorEvento? Evento { get; set; }
}

internal static class PreparadorEventos
{
    internal static (BorradorEvento? Borrador, string? Error) Preparar(string? argumentos, DateTimeOffset ahora)
    {
        JsonObject? datos;
        try
        {
            datos = JsonNode.Parse(string.IsNullOrWhiteSpace(argumentos) ? "{}" : argumentos) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return (null, "Los datos del evento no son válidos.");
        }

        var nombre = Texto(datos, "nombre");
        var direccion = Texto(datos, "direccion");
        var fecha = Texto(datos, "fecha");
        var hora = Texto(datos, "hora");
        var web = Texto(datos, "web");

        var faltan = new List<string>();
        if (string.IsNullOrEmpty(nombre))
        {
            faltan.Add("nombre");
        }

        if (string.IsNullOrEmpty(direccion))
        {
            faltan.Add("dirección");
        }

        if (string.IsNullOrEmpty(fecha))
        {
            faltan.Add("fecha");
        }

        if (string.IsNullOrEmpty(hora))
        {
            faltan.Add("hora");
        }

        if (string.IsNullOrEmpty(web))
        {
            faltan.Add("web");
        }

        if (faltan.Count > 0)
        {
            return (null, $"Faltan datos: {string.Join(", ", faltan)}. Pídeselos a la persona; no los inventes.");
        }

        if (nombre!.Length > 200 || direccion!.Length > 300)
        {
            return (null, "El nombre admite hasta 200 caracteres y la dirección hasta 300.");
        }

        if (!EventosEndpoints.EsWebValida(web!))
        {
            return (null, "La web debe empezar por http o https.");
        }

        if (!DateOnly.TryParseExact(fecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ||
            !TimeOnly.TryParseExact(hora, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var momento))
        {
            return (null, "La fecha debe ser AAAA-MM-DD y la hora HH:mm.");
        }

        var madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        var local = dia.ToDateTime(momento, DateTimeKind.Unspecified);
        if (madrid.IsInvalidTime(local))
        {
            return (null, "Esa hora no existe por el cambio de hora. Pide otra.");
        }

        if (new DateTimeOffset(local, madrid.GetUtcOffset(local)) <= ahora)
        {
            return (null, "La fecha ya ha pasado. Pide una fecha futura.");
        }

        return (new BorradorEvento(nombre!, direccion!, dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            momento.ToString("HH:mm", CultureInfo.InvariantCulture), web!), null);
    }

    private static string? Texto(JsonObject? datos, string clave) =>
        datos?[clave] is JsonValue valor && valor.TryGetValue<string>(out var texto) ? texto.Trim() : null;
}
