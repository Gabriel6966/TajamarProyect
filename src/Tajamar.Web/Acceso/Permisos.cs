using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;

namespace Tajamar.Web.Acceso;

internal static class Permisos
{
    internal const string UsuarioActivo = "UsuarioPruebaActivo";
    internal const string Administrador = "Administrador";

    internal static void Registrar(IServiceCollection servicios)
    {
        var usuarioActivo = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(UsuarioSigueActivoAsync)
            .Build();

        servicios.AddAuthorizationBuilder()
            .AddPolicy(UsuarioActivo, usuarioActivo)
            .AddPolicy(Administrador, politica => politica
                .Combine(usuarioActivo)
                .RequireAssertion(contexto => Usuario.DesdeSesion(contexto.User)?.Rol == RolUsuario.Administrador));
    }

    internal static Task<bool> EstaActivoAsync(TajamarDbContext db, int usuarioId, CancellationToken cancellationToken) =>
        db.UsuariosPrueba.AnyAsync(usuario => usuario.Id == usuarioId && usuario.Activo, cancellationToken);

    internal static Task<bool> BloquearCuentaActivaAsync(
        TajamarDbContext db, int usuarioId, CancellationToken cancellationToken) =>
        db.UsuariosPrueba
            .FromSql($"SELECT * FROM [UsuariosPrueba] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {usuarioId}")
            .AnyAsync(usuario => usuario.Activo, cancellationToken);

    private static async Task<bool> UsuarioSigueActivoAsync(AuthorizationHandlerContext contexto)
    {
        if (contexto.Resource is not HttpContext http || Usuario.DesdeSesion(contexto.User) is not { } usuario)
        {
            return false;
        }

        var db = http.RequestServices.GetRequiredService<TajamarDbContext>();
        return await EstaActivoAsync(db, usuario.Id, http.RequestAborted);
    }
}
