using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Acceso;

internal static class AccesoEndpoints
{
    internal static void Mapear(WebApplication app)
    {
        var acceso = app.MapGroup("/api/acceso").AllowAnonymous();
        acceso.AddEndpointFilter(async (contexto, siguiente) =>
        {
            var http = contexto.HttpContext;
            if (!http.Request.IsHttps)
            {
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            }

            http.Response.Headers.CacheControl = "no-store";
            return await siguiente(contexto);
        });
        acceso.MapGet("/csrf", (HttpContext http, IAntiforgery antiforgery) =>
            Results.Ok(new { Token = antiforgery.GetAndStoreTokens(http).RequestToken }));
        // Solo sirve para decidir si se muestra el enlace de administración. La autorización real sigue en el servidor.
        acceso.MapGet("/rol", (HttpContext http) => Results.Ok(new
        {
            EsAdministrador = Usuario.DesdeSesion(http.User)?.Rol == RolUsuario.Administrador
        }));
        acceso.MapPost("/sesion", EntrarAsync);
        acceso.MapDelete("/sesion", SalirAsync);
    }

    internal static async ValueTask<object?> ExigirCsrfAsync(
        EndpointFilterInvocationContext contexto, EndpointFilterDelegate siguiente)
    {
        var http = contexto.HttpContext;
        var antiforgery = http.RequestServices.GetRequiredService<IAntiforgery>();
        return await antiforgery.IsRequestValidAsync(http)
            ? await siguiente(contexto)
            : Results.BadRequest();
    }

    private static async Task<IResult> EntrarAsync(HttpContext http, IAntiforgery antiforgery,
        ClienteTajamar cliente, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
        {
            return Results.BadRequest();
        }

        if (!http.Request.HasJsonContentType())
        {
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        Credenciales? credenciales;
        try
        {
            credenciales = await http.Request.ReadFromJsonAsync<Credenciales>(cancellationToken);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return Results.BadRequest();
        }

        if (credenciales is null || string.IsNullOrWhiteSpace(credenciales.UserName) ||
            string.IsNullOrEmpty(credenciales.Password))
        {
            return Results.BadRequest();
        }

        var resultado = await cliente.ValidarAsync(credenciales.UserName, credenciales.Password, cancellationToken);
        if (resultado.Estado == EstadoAccesoTajamar.NoDisponible)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (resultado.Estado != EstadoAccesoTajamar.Validado ||
            !await AccesoReal.IniciarSesionAsync(http, db, resultado, cancellationToken))
        {
            return Results.Unauthorized();
        }

        return Results.NoContent();
    }

    private static async Task<IResult> SalirAsync(HttpContext http, IAntiforgery antiforgery,
        TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (!await antiforgery.IsRequestValidAsync(http))
        {
            return Results.BadRequest();
        }

        await AccesoReal.CerrarSesionAsync(http, db, cancellationToken);
        return Results.NoContent();
    }

    private sealed record Credenciales(string? UserName, string? Password);
}
