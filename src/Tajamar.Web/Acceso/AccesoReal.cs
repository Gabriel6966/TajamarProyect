using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;

namespace Tajamar.Web.Acceso;

internal static class AccesoReal
{
    private const string Esquema = "AccesoReal";
    private const string ClaimSesion = "tajamar:sesion";
    private static readonly TimeSpan DuracionSesion = TimeSpan.FromHours(8);

    internal static bool RegistrarSiConfigurado(IServiceCollection servicios, IConfiguration configuracion)
    {
        var url = configuracion["AccesoTajamar:UrlBase"];
        if (string.IsNullOrEmpty(url))
        {
            return false;
        }

        if (url != ClienteTajamar.UrlAutorizada && url != ClienteTajamar.UrlAutorizada + "/")
        {
            throw new InvalidOperationException("AccesoTajamar__UrlBase debe usar el entorno de pruebas autorizado de Tajamar.");
        }

        servicios.AddHttpClient(ClienteTajamar.Nombre, http =>
            {
                http.BaseAddress = new Uri(ClienteTajamar.UrlAutorizada);
                http.Timeout = TimeSpan.FromSeconds(10);
                http.MaxResponseContentBufferSize = 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers()
            .AddTypedClient<ClienteTajamar>();

        servicios.AddAntiforgery(opciones =>
        {
            opciones.HeaderName = "X-CSRF-TOKEN";
            opciones.SuppressReadingTokenFromFormBody = true;
            opciones.Cookie.Name = "__Host-Tajamar.Csrf";
            opciones.Cookie.Path = "/";
            opciones.Cookie.HttpOnly = true;
            opciones.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            opciones.Cookie.SameSite = SameSiteMode.Strict;
        });
        servicios.AddAuthentication(Esquema).AddCookie(Esquema, opciones =>
        {
            opciones.Cookie.Name = "__Host-Tajamar.Sesion";
            opciones.Cookie.Path = "/";
            opciones.Cookie.HttpOnly = true;
            opciones.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            opciones.Cookie.SameSite = SameSiteMode.Strict;
            opciones.ExpireTimeSpan = DuracionSesion;
            opciones.SlidingExpiration = false;
            opciones.Events.OnValidatePrincipal = ValidarSesionAsync;
            opciones.Events.OnRedirectToLogin = contexto =>
            {
                contexto.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            opciones.Events.OnRedirectToAccessDenied = contexto =>
            {
                contexto.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        Permisos.Registrar(servicios);
        return true;
    }

    internal static async Task<bool> IniciarSesionAsync(HttpContext http, TajamarDbContext db, int idExterno,
        CancellationToken cancellationToken)
    {
        var usuario = await BuscarOCrearUsuarioAsync(db, idExterno, cancellationToken);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        // Mantener el bloqueo hasta guardar la sesión ordena el inicio con la desactivación de esa cuenta.
        if (!await Permisos.BloquearCuentaActivaAsync(db, usuario.Id, cancellationToken))
        {
            return false;
        }

        var sesion = new SesionAcceso
        {
            Id = Guid.NewGuid(),
            UsuarioId = usuario.Id,
            ExpiraEn = DateTimeOffset.UtcNow.Add(DuracionSesion)
        };

        await RevocarAsync(db, http.User, cancellationToken);
        db.SesionesAcceso.Add(sesion);
        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);

        // El ticket del navegador solo lleva la referencia protegida a la sesión SQL.
        var ticket = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimSesion, sesion.Id.ToString("D"))], Esquema));
        await http.SignInAsync(Esquema, ticket, new AuthenticationProperties { ExpiresUtc = sesion.ExpiraEn });
        return true;
    }

    internal static async Task CerrarSesionAsync(HttpContext http, TajamarDbContext db, CancellationToken cancellationToken)
    {
        await RevocarAsync(db, http.User, cancellationToken);
        await http.SignOutAsync(Esquema);
    }

    internal static async Task<bool> DesactivarUsuarioAsync(TajamarDbContext db, ConexionesAcceso conexiones,
        int usuarioId, string? motivoPublico = null, CancellationToken cancellationToken = default)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var cuentas = await db.UsuariosPrueba.Where(usuario => usuario.Id == usuarioId)
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(usuario => usuario.Activo, false), cancellationToken);
        if (cuentas == 0)
        {
            return false;
        }

        await db.SesionesAcceso.Where(sesion => sesion.UsuarioId == usuarioId).ExecuteDeleteAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        // Tras iniciar el commit, la cancelación de la petición no interrumpe el corte de las conexiones.
        await transaccion.CommitAsync(CancellationToken.None);
        await conexiones.AvisarYCerrarAsync(usuarioId, motivoPublico);
        return true;
    }

    private static async Task ValidarSesionAsync(CookieValidatePrincipalContext contexto)
    {
        var http = contexto.HttpContext;
        if (!http.Request.IsHttps || ObtenerIdSesion(contexto.Principal) is not { } id)
        {
            contexto.RejectPrincipal();
            return;
        }

        var db = http.RequestServices.GetRequiredService<TajamarDbContext>();
        var ahora = DateTimeOffset.UtcNow;
        var sesion = await db.SesionesAcceso.AsNoTracking().SingleOrDefaultAsync(
            candidata => candidata.Id == id && candidata.ExpiraEn > ahora, http.RequestAborted);
        if (sesion is null)
        {
            contexto.RejectPrincipal();
            return;
        }

        var identidad = new ClaimsIdentity(
        [
            new Claim(ClaimSesion, id.ToString("D")),
            new Claim(ClaimTypes.NameIdentifier, sesion.UsuarioId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Role, nameof(RolUsuario.Alumno))
        ], Esquema);
        contexto.ReplacePrincipal(new ClaimsPrincipal(identidad));
    }

    private static Guid? ObtenerIdSesion(ClaimsPrincipal? principal) =>
        Guid.TryParseExact(principal?.FindFirstValue(ClaimSesion), "D", out var id) ? id : null;

    private static Task RevocarAsync(TajamarDbContext db, ClaimsPrincipal principal, CancellationToken cancellationToken) =>
        ObtenerIdSesion(principal) is { } id
            ? db.SesionesAcceso.Where(sesion => sesion.Id == id).ExecuteDeleteAsync(cancellationToken)
            : Task.CompletedTask;

    private static async Task<UsuarioPrueba> BuscarOCrearUsuarioAsync(TajamarDbContext db, int idExterno,
        CancellationToken cancellationToken)
    {
        var vinculados = db.UsuariosPrueba.AsNoTracking().Where(usuario => usuario.IdUsuarioTajamar == idExterno);
        var existente = await vinculados.SingleOrDefaultAsync(cancellationToken);
        if (existente is not null)
        {
            return existente;
        }

        var nuevo = new UsuarioPrueba { IdUsuarioTajamar = idExterno, Nombre = "Usuario de Tajamar", Activo = true };
        db.UsuariosPrueba.Add(nuevo);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return nuevo;
        }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.Entry(nuevo).State = EntityState.Detached;
            existente = await vinculados.SingleOrDefaultAsync(cancellationToken);
            if (existente is null)
            {
                throw;
            }

            return existente;
        }
    }
}
