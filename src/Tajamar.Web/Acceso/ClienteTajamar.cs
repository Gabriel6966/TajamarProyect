using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tajamar.Web.Acceso;

internal sealed class ClienteTajamar(HttpClient http)
{
    internal const string Nombre = "AccesoTajamar";
    internal const string UrlAutorizada = "https://apicharlasalumnostajamartesting2026.azurewebsites.net";

    internal async Task<ResultadoAccesoTajamar> ValidarAsync(
        string userName, string password, CancellationToken cancellationToken)
    {
        try
        {
            using var login = await http.PostAsJsonAsync("/api/Auth/Login", new { userName, password }, cancellationToken);
            if (login.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new(EstadoAccesoTajamar.Rechazado);
            }

            if (!login.IsSuccessStatusCode)
            {
                return new(EstadoAccesoTajamar.NoDisponible);
            }

            var token = (await login.Content.ReadFromJsonAsync<RespuestaLogin>(cancellationToken))?.Response;
            if (string.IsNullOrEmpty(token) || token.Any(caracter => !char.IsAsciiLetterOrDigit(caracter) &&
                    caracter is not ('-' or '.' or '_' or '~' or '+' or '/' or '=')))
            {
                return new(EstadoAccesoTajamar.NoDisponible);
            }

            using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/Usuarios/Perfil");
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var perfil = await http.SendAsync(peticion, cancellationToken);
            if (perfil.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new(EstadoAccesoTajamar.Rechazado);
            }

            if (!perfil.IsSuccessStatusCode)
            {
                return new(EstadoAccesoTajamar.NoDisponible);
            }

            var usuario = (await perfil.Content.ReadFromJsonAsync<RespuestaPerfil>(cancellationToken))?.Usuario;
            if (usuario is not { IdUsuario: > 0, EstadoUsuario: bool activo })
            {
                return new(EstadoAccesoTajamar.NoDisponible);
            }

            if (!activo)
            {
                return new(EstadoAccesoTajamar.Rechazado);
            }

            var nombre = NombreVisibleUsuario.Normalizar(
                usuario.Nombre.ValueKind == JsonValueKind.String ? usuario.Nombre.GetString() : null);
            if (string.Equals(nombre, userName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                nombre = null;
            }

            return new(EstadoAccesoTajamar.Validado, usuario.IdUsuario.Value, nombre);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidOperationException)
        {
            return new(EstadoAccesoTajamar.NoDisponible);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(EstadoAccesoTajamar.NoDisponible);
        }
    }

    private sealed record RespuestaLogin(string? Response);
    private sealed record RespuestaPerfil(PerfilUsuario? Usuario);
    private sealed record PerfilUsuario(
        [property: JsonNumberHandling(JsonNumberHandling.Strict)] int? IdUsuario, bool? EstadoUsuario,
        JsonElement Nombre);
}

internal enum EstadoAccesoTajamar { Validado, Rechazado, NoDisponible }

internal readonly record struct ResultadoAccesoTajamar(
    EstadoAccesoTajamar Estado, int IdExterno = 0, string? NombreVisible = null);
