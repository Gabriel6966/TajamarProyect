using System.Globalization;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Reservas;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Acceso;

internal static class AccesoDesarrollo
{
    internal const string PoliticaUsuarioActivo = "UsuarioPruebaActivo";

    internal static void Registrar(IServiceCollection servicios)
    {
        servicios.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
        servicios.AddAuthorizationBuilder().AddPolicy(PoliticaUsuarioActivo, politica => politica
            .RequireAuthenticatedUser()
            .RequireAssertion(UsuarioSigueActivoAsync));
    }

    internal static async Task<IResult> IniciarSesionAsync(
        SesionPrueba sesion, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (http.Connection.RemoteIpAddress is not { } direccion || !IPAddress.IsLoopback(direccion))
        {
            return Results.NotFound();
        }

        if (sesion.UsuarioId <= 0)
        {
            return Results.BadRequest(new { Mensaje = "El identificador de usuario debe ser mayor que cero." });
        }

        if (!await EstaActivoAsync(db, sesion.UsuarioId, cancellationToken))
        {
            return Results.Forbid();
        }

        var claim = new Claim(ClaimTypes.NameIdentifier, sesion.UsuarioId.ToString(CultureInfo.InvariantCulture));
        var identidad = new ClaimsIdentity([claim], BearerTokenDefaults.AuthenticationScheme);
        return Results.SignIn(new ClaimsPrincipal(identidad));
    }

    internal static async Task<IResult> ConsultarSesionActualAsync(
        ClaimsPrincipal usuario, TajamarDbContext db, CancellationToken cancellationToken)
    {
        var usuarioId = ObtenerUsuarioId(usuario);
        var nombre = await db.UsuariosPrueba
            .Where(item => item.Id == usuarioId && item.Activo)
            .Select(item => item.Nombre)
            .SingleOrDefaultAsync(cancellationToken);

        return nombre is null
            ? Results.Forbid()
            : Results.Ok(new { UsuarioId = usuarioId, Nombre = nombre });
    }

    internal static int ObtenerUsuarioId(ClaimsPrincipal usuario) =>
        int.Parse(usuario.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

    private static async Task<bool> UsuarioSigueActivoAsync(AuthorizationHandlerContext contexto)
    {
        if (contexto.Resource is not HttpContext http ||
            !int.TryParse(contexto.User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId))
        {
            return false;
        }

        var db = http.RequestServices.GetRequiredService<TajamarDbContext>();
        return await EstaActivoAsync(db, usuarioId, http.RequestAborted);
    }

    private static Task<bool> EstaActivoAsync(
        TajamarDbContext db, int usuarioId, CancellationToken cancellationToken) =>
        db.UsuariosPrueba.AnyAsync(usuario => usuario.Id == usuarioId && usuario.Activo, cancellationToken);

    internal sealed record SesionPrueba(int UsuarioId);
}
