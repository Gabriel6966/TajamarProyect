using System.Globalization;
using System.Security.Claims;

namespace Tajamar.Web.Acceso;

internal enum RolUsuario
{
    Alumno = 0,
    Profesor = 1,
    Administrador = 2
}

internal readonly record struct Usuario(int Id, RolUsuario? Rol)
{
    internal static Usuario? DesdeSesion(ClaimsPrincipal principal)
    {
        var identidad = principal.Identities.FirstOrDefault(candidata => candidata.IsAuthenticated);
        if (identidad is null ||
            !int.TryParse(identidad.FindFirst(ClaimTypes.NameIdentifier)?.Value,
                NumberStyles.Integer, CultureInfo.InvariantCulture, out var usuarioId))
        {
            return null;
        }

        RolUsuario? rol = identidad.FindFirst(identidad.RoleClaimType)?.Value switch
        {
            nameof(RolUsuario.Alumno) => RolUsuario.Alumno,
            nameof(RolUsuario.Profesor) => RolUsuario.Profesor,
            nameof(RolUsuario.Administrador) => RolUsuario.Administrador,
            _ => null
        };
        return new Usuario(usuarioId, rol);
    }
}
