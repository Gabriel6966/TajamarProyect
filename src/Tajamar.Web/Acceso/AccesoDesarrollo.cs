using System.Globalization;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Acceso;

internal static class AccesoDesarrollo
{
    internal const string PoliticaUsuarioActivo = Permisos.UsuarioActivo;

    internal static void Registrar(IServiceCollection servicios)
    {
        servicios.AddAuthentication(BearerTokenDefaults.AuthenticationScheme).AddBearerToken();
        Permisos.Registrar(servicios);
    }

    internal static async Task<IResult> IniciarSesionAsync(
        SesionPrueba sesion, HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        if (http.Connection.RemoteIpAddress is not { } direccion || !IPAddress.IsLoopback(direccion))
        {
            return Results.NotFound();
        }

        if (!await db.UsuariosPrueba.AnyAsync(usuario =>
                usuario.Id == sesion.UsuarioId && usuario.Activo && usuario.IdUsuarioTajamar == null, cancellationToken))
        {
            return Results.Forbid();
        }

        var claim = new Claim(ClaimTypes.NameIdentifier, sesion.UsuarioId.ToString(CultureInfo.InvariantCulture));
        var identidad = new ClaimsIdentity([claim], BearerTokenDefaults.AuthenticationScheme);
        return Results.SignIn(new ClaimsPrincipal(identidad));
    }

    internal static int ObtenerUsuarioId(ClaimsPrincipal usuario) =>
        Usuario.DesdeSesion(usuario)?.Id
        ?? throw new InvalidOperationException("La sesión no contiene un identificador de usuario válido.");

    internal sealed record SesionPrueba(int UsuarioId);
}
