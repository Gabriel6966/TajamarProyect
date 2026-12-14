using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Conversaciones;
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

    internal static async Task<bool> IniciarSesionAsync(HttpContext http, TajamarDbContext db,
        ResultadoAccesoTajamar acceso, CancellationToken cancellationToken)
    {
        var usuario = await BuscarOCrearUsuarioAsync(db, acceso.IdExterno, cancellationToken);
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        // Mantener el bloqueo hasta guardar la sesión ordena el inicio con la desactivación de esa cuenta.
        if (!await Permisos.BloquearCuentaActivaAsync(db, usuario.Id, cancellationToken))
        {
            return false;
        }

        await db.UsuariosPrueba.Where(cuenta => cuenta.Id == usuario.Id)
            .ExecuteUpdateAsync(cambios => cambios.SetProperty(cuenta => cuenta.Nombre,
                acceso.NombreVisible ?? NombreVisibleUsuario.Marcador), cancellationToken);

        var sesion = new SesionAcceso
        {
            Id = Guid.NewGuid(),
            UsuarioId = usuario.Id,
            ExpiraEn = DateTimeOffset.UtcNow.Add(DuracionSesion),
            RolAutorizado = acceso.RolAutorizado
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

    internal static Task<bool> DesactivarUsuarioAsync(TajamarDbContext db, ConexionesAcceso conexiones,
        int usuarioId, string? motivoPublico = null, CancellationToken cancellationToken = default) =>
        DesactivarUsuarioConRelojAsync(db, conexiones, usuarioId, TimeProvider.System, motivoPublico, cancellationToken);

    internal static async Task<bool> DesactivarUsuarioConRelojAsync(TajamarDbContext db, ConexionesAcceso conexiones,
        int usuarioId, TimeProvider reloj, string? motivoPublico, CancellationToken cancellationToken)
    {
        while (true)
        {
            var previstas = await ReservasPorDesactivacion.Elegibles(db, usuarioId, reloj.GetUtcNow())
                .ToArrayAsync(cancellationToken);
            var trayectos = previstas.Select(r => r.TrayectoId).ToHashSet();
            var conductores = previstas.Select(r => r.ConductorId).ToHashSet();

            await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
            // Los flujos de movilidad obtienen el bloqueo del trayecto antes del de la cuenta.
            foreach (var trayectoId in trayectos.Order())
            {
                await db.BloquearTrayectoAsync(trayectoId, cancellationToken);
            }

            if (!await DesactivarCuentaConBloqueosAsync(db, usuarioId, conductores, cancellationToken))
            {
                return false;
            }

            var ahora = reloj.GetUtcNow();
            var afectadas = await ReservasPorDesactivacion.Elegibles(db, usuarioId, ahora).ToArrayAsync(cancellationToken);
            if (afectadas.Any(r => !trayectos.Contains(r.TrayectoId) || !conductores.Contains(r.ConductorId)))
            {
                // Una solicitud se adelantó a la baja. Se vuelve a tomar el conjunto de bloqueos en orden.
                continue;
            }

            var cambios = await ReservasPorDesactivacion.AplicarAsync(db, afectadas, ahora, cancellationToken);
            await ConversacionesPorDesactivacion.AplicarCancelacionesAsync(
                db, usuarioId, cambios.SolicitudesCanceladas, cancellationToken);
            await db.SesionesAcceso.Where(sesion => sesion.UsuarioId == usuarioId).ExecuteDeleteAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // Tras iniciar el commit, la cancelación de la petición no interrumpe el corte de las conexiones.
            await transaccion.CommitAsync(CancellationToken.None);
            await conexiones.AvisarYCerrarAsync(usuarioId, motivoPublico);
            await conexiones.AvisarConductoresDeReservasAsync(db, cambios.Avisos);
            return true;
        }
    }

    private static async Task<bool> DesactivarCuentaConBloqueosAsync(TajamarDbContext db, int usuarioId,
        IReadOnlySet<int> conductores, CancellationToken cancellationToken)
    {
        // Los avisos referencian al conductor. Un único orden evita el cruce entre dos bajas simultáneas.
        foreach (var cuentaId in conductores.Append(usuarioId).Distinct().Order())
        {
            if (cuentaId == usuarioId)
            {
                var filas = await db.UsuariosPrueba.Where(usuario => usuario.Id == usuarioId)
                    .ExecuteUpdateAsync(cambios => cambios.SetProperty(usuario => usuario.Activo, false), cancellationToken);
                if (filas == 0)
                {
                    return false;
                }
            }
            else
            {
                await db.UsuariosPrueba
                    .FromSql($"SELECT * FROM [UsuariosPrueba] WITH (ROWLOCK, UPDLOCK) WHERE [Id] = {cuentaId}")
                    .Select(usuario => usuario.Id).SingleAsync(cancellationToken);
            }
        }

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

        var rol = sesion.RolAutorizado == RolUsuario.Administrador ? RolUsuario.Administrador : RolUsuario.Alumno;
        var identidad = new ClaimsIdentity(
        [
            new Claim(ClaimSesion, id.ToString("D")),
            new Claim(ClaimTypes.NameIdentifier, sesion.UsuarioId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Role, rol.ToString())
        ], Esquema);
        contexto.ReplacePrincipal(new ClaimsPrincipal(identidad));
    }

    internal static Guid? ObtenerIdSesion(ClaimsPrincipal? principal) =>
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

        var nuevo = new UsuarioPrueba
        {
            IdUsuarioTajamar = idExterno, Nombre = NombreVisibleUsuario.Marcador, Activo = true
        };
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
