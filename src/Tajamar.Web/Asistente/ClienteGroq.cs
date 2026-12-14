using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tajamar.Web.Asistente;

public sealed record RespuestaGroq(JsonObject? Mensaje, bool LimiteAlcanzado = false);

// Llamada a la API de Groq (formato compatible con OpenAI). La clave solo vive en el servidor.
public sealed class ClienteGroq(HttpClient http, IConfiguration configuracion, ILogger<ClienteGroq> logger)
{
    private const string ModeloPorDefecto = "openai/gpt-oss-20b";

    public bool Configurado => !string.IsNullOrWhiteSpace(configuracion["Groq:ApiKey"]);

    public async Task<RespuestaGroq> CompletarAsync(
        JsonArray mensajes, JsonArray herramientas, bool permitirHerramientas, CancellationToken cancellationToken)
    {
        var modelo = configuracion["Groq:Modelo"];
        var cuerpo = new JsonObject
        {
            ["model"] = string.IsNullOrWhiteSpace(modelo) ? ModeloPorDefecto : modelo,
            ["messages"] = mensajes.DeepClone(),
            ["tools"] = herramientas.DeepClone(),
            ["tool_choice"] = permitirHerramientas ? "auto" : "none",
            ["temperature"] = 0.2,
            ["max_completion_tokens"] = 1024
        };

        try
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
            {
                Content = JsonContent.Create(cuerpo)
            };
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", configuracion["Groq:ApiKey"]);
            using var respuesta = await http.SendAsync(peticion, cancellationToken);
            if (!respuesta.IsSuccessStatusCode)
            {
                logger.LogWarning("Groq devolvió el estado HTTP {Estado}.", (int)respuesta.StatusCode);
                return new RespuestaGroq(null, respuesta.StatusCode == HttpStatusCode.TooManyRequests);
            }

            var datos = JsonNode.Parse(await respuesta.Content.ReadAsStringAsync(cancellationToken));
            return datos?["choices"] is JsonArray { Count: > 0 } opciones
                ? new RespuestaGroq(opciones[0]?["message"] as JsonObject)
                : new RespuestaGroq(null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Groq no respondió a tiempo.");
            return new RespuestaGroq(null);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidOperationException)
        {
            logger.LogWarning(error, "No se pudo consultar Groq.");
            return new RespuestaGroq(null);
        }
    }
}
