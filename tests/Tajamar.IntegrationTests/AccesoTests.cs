using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class AccesoTests : IAsyncLifetime
{
    private const string RutaSesion = "/api/desarrollo/sesion";
    private const string EsquemaPruebas = "IdentidadPruebas";
    private BaseSqlTemporal baseTemporal = null!;
    private int viajeroId;
    private int terceroId;
    private int trayectoId;
    private string RutaSolicitudes => $"/api/trayectos/{trayectoId}/solicitudes";

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var conductor = new UsuarioPrueba { Nombre = "Conductor de prueba", Activo = true };
        var viajero = new UsuarioPrueba { Nombre = "Viajero de prueba", Activo = true };
        var tercero = new UsuarioPrueba { Nombre = "Tercero de prueba", Activo = true };
        db.UsuariosPrueba.AddRange(conductor, viajero, tercero);
        await db.SaveChangesAsync();
        viajeroId = viajero.Id;
        terceroId = tercero.Id;

        var trayecto = new Trayecto
        {
            ConductorId = conductor.Id,
            Capacidad = 1,
            Publicado = true,
            Salida = DateTimeOffset.UtcNow.AddDays(1)
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();
        trayectoId = trayecto.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task UsaElMismoActorDeLaSesionParaSolicitarYEnviar()
    {
        await using var aplicacion = CrearAplicacion();
        using var anonimo = aplicacion.CreateClient();
        using var solicitudAnonima = await anonimo.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.Unauthorized, solicitudAnonima.StatusCode);

        using var viajero = aplicacion.CreateClient();
        await IniciarSesionAsync(viajero);
        var solicitud = await CrearSolicitudAsync(viajero, new { UsuarioId = terceroId, ViajeroId = terceroId });
        var rutaMensajes = $"/api/conversaciones/{solicitud.ConversacionId}/mensajes";
        using var mensajeAnonimo = await anonimo.PostAsJsonAsync(rutaMensajes, new { Texto = "Sin sesión" });
        Assert.Equal(HttpStatusCode.Unauthorized, mensajeAnonimo.StatusCode);

        using var mensaje = await viajero.PostAsJsonAsync(rutaMensajes, new { Texto = "Con sesión", AutorId = terceroId });
        Assert.Equal(HttpStatusCode.Created, mensaje.StatusCode);

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(viajeroId, (await db.Solicitudes.SingleAsync()).ViajeroId);
        var guardado = await db.Mensajes.SingleAsync();
        Assert.Equal(solicitud.ConversacionId, guardado.ConversacionId);
        Assert.Equal(viajeroId, guardado.AutorId);
    }

    [Fact]
    public async Task DeniegaLecturaYEscrituraConUnaSesionAnteriorALaDesactivacion()
    {
        await using var aplicacion = CrearAplicacion();
        using var viajero = aplicacion.CreateClient();
        await IniciarSesionAsync(viajero);
        var solicitud = await CrearSolicitudAsync(viajero);
        var rutaConversacion = $"/api/conversaciones/{solicitud.ConversacionId}";
        using var lecturaActiva = await viajero.GetAsync(rutaConversacion);
        Assert.Equal(HttpStatusCode.OK, lecturaActiva.StatusCode);

        await DesactivarViajeroAsync();

        using var anonimo = aplicacion.CreateClient();
        using var inicio = await anonimo.PostAsJsonAsync(RutaSesion, new { UsuarioId = viajeroId });
        using var lectura = await viajero.GetAsync(rutaConversacion);
        using var escritura = await viajero.PostAsJsonAsync($"{rutaConversacion}/mensajes", new { Texto = "Cuenta inactiva" });
        Assert.Equal(HttpStatusCode.Forbidden, inicio.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, lectura.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, escritura.StatusCode);

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoSolicitud.Pendiente, (await db.Solicitudes.SingleAsync()).Estado);
        Assert.False(await db.Mensajes.AnyAsync());
    }

    [Theory]
    [InlineData("Alumno", true, false)]
    [InlineData("Profesor", true, false)]
    [InlineData("Administrador", true, true)]
    [InlineData("Administrador", false, false)]
    [InlineData("Desconocido", true, false)]
    [InlineData("2", true, false)]
    [InlineData(null, true, false)]
    public async Task EvaluaPermisosDeUsuarioYAdministradorConRolesDelServidor(
        string? rol, bool cuentaActiva, bool permiteAdministrar)
    {
        if (!cuentaActiva)
        {
            await DesactivarViajeroAsync();
        }

        await using var aplicacion = CrearAplicacion();
        await using var alcance = aplicacion.Services.CreateAsyncScope();
        var principal = CrearPrincipal(viajeroId, rol);
        var contexto = new DefaultHttpContext { RequestServices = alcance.ServiceProvider, User = principal };
        var autorizacion = alcance.ServiceProvider.GetRequiredService<IAuthorizationService>();

        Assert.Equal(permiteAdministrar, (await autorizacion.AuthorizeAsync(principal, contexto, "Administrador")).Succeeded);
        Assert.Equal(cuentaActiva, (await autorizacion.AuthorizeAsync(principal, contexto, "UsuarioPruebaActivo")).Succeeded);
    }

    [Fact]
    public async Task IgnoraElRolEnviadoAlIniciarSesionDeDesarrollo()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        using var respuesta = await cliente.PostAsJsonAsync(RutaSesion, new { UsuarioId = viajeroId, Rol = "Administrador" });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var sesion = Assert.IsType<RespuestaSesion>(await respuesta.Content.ReadFromJsonAsync<RespuestaSesion>());
        var opciones = aplicacion.Services.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>()
            .Get(BearerTokenDefaults.AuthenticationScheme);
        var ticket = Assert.IsType<AuthenticationTicket>(opciones.BearerTokenProtector.Unprotect(sesion.AccessToken));
        Assert.DoesNotContain(ticket.Principal.Claims, claim => claim.Type == ClaimTypes.Role);
    }

    [Theory]
    [InlineData("Alumno")]
    [InlineData("Profesor")]
    public async Task PermiteAccionesOrdinariasAlUsuarioActivoQueEsParticipante(string rol)
    {
        await using var aplicacion = CrearAplicacion(principal: CrearPrincipal(viajeroId, rol));
        using var viajero = aplicacion.CreateClient();
        var solicitud = await CrearSolicitudAsync(viajero);
        using var lectura = await viajero.GetAsync($"/api/conversaciones/{solicitud.ConversacionId}");
        Assert.Equal(HttpStatusCode.OK, lectura.StatusCode);
    }

    [Fact]
    public async Task ElRolAdministradorNoConcedeTitularidadNiMembresia()
    {
        await using var aplicacion = CrearAplicacion();
        using var viajero = aplicacion.CreateClient();
        await IniciarSesionAsync(viajero);
        var solicitud = await CrearSolicitudAsync(viajero);

        await using var aplicacionAdmin = CrearAplicacion(principal: CrearPrincipal(terceroId, "Administrador"));
        using var administrador = aplicacionAdmin.CreateClient();
        using var decision = await administrador.PostAsync($"{RutaSolicitudes}/{solicitud.SolicitudId}/aceptar", content: null);
        using var lectura = await administrador.GetAsync($"/api/conversaciones/{solicitud.ConversacionId}");
        using var escritura = await administrador.PostAsJsonAsync(
            $"/api/conversaciones/{solicitud.ConversacionId}/mensajes", new { Texto = "Sin membresía" });
        Assert.Equal(HttpStatusCode.Forbidden, decision.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, lectura.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, escritura.StatusCode);

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoSolicitud.Pendiente, (await db.Solicitudes.SingleAsync()).Estado);
        Assert.False(await db.Mensajes.AnyAsync());
    }

    [Theory]
    [InlineData("Development", "127.0.0.1", StatusCodes.Status200OK)]
    [InlineData("Production", "127.0.0.1", StatusCodes.Status404NotFound)]
    [InlineData("Development", "192.0.2.1", StatusCodes.Status404NotFound)]
    public async Task LimitaLaSesionDeDesarrolloADevelopmentYLoopback(string entorno, string direccion, int estadoEsperado)
    {
        await using var aplicacion = CrearAplicacion(entorno: entorno, conKestrel: false);
        var servidor = aplicacion.Server;
        using var cliente = new HttpClient(servidor.CreateHandler(contexto =>
            contexto.Connection.RemoteIpAddress = IPAddress.Parse(direccion)))
        {
            BaseAddress = servidor.BaseAddress
        };
        using var respuesta = await cliente.PostAsJsonAsync(RutaSesion, new { UsuarioId = viajeroId });
        Assert.Equal(estadoEsperado, (int)respuesta.StatusCode);
    }

    private AplicacionPruebas CrearAplicacion(
        ClaimsPrincipal? principal = null, string entorno = "Development", bool conKestrel = true)
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, entorno, principal);
        if (conKestrel)
        {
            aplicacion.UseKestrel(0);
        }

        return aplicacion;
    }

    private async Task IniciarSesionAsync(HttpClient cliente)
    {
        using var respuesta = await cliente.PostAsJsonAsync(RutaSesion, new { UsuarioId = viajeroId });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var sesion = Assert.IsType<RespuestaSesion>(await respuesta.Content.ReadFromJsonAsync<RespuestaSesion>());
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion.AccessToken);
    }

    private async Task<RespuestaSolicitud> CrearSolicitudAsync(HttpClient cliente, object? datos = null)
    {
        using var cuerpo = datos is null ? null : JsonContent.Create(datos);
        using var respuesta = await cliente.PostAsync(RutaSolicitudes, cuerpo);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return Assert.IsType<RespuestaSolicitud>(await respuesta.Content.ReadFromJsonAsync<RespuestaSolicitud>());
    }

    private async Task DesactivarViajeroAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        var viajero = await db.UsuariosPrueba.SingleAsync(usuario => usuario.Id == viajeroId);
        viajero.Activo = false;
        await db.SaveChangesAsync();
    }

    private static ClaimsPrincipal CrearPrincipal(int usuarioId, string? rol)
    {
        var identidad = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, usuarioId.ToString(CultureInfo.InvariantCulture))], EsquemaPruebas);
        if (rol is not null)
        {
            identidad.AddClaim(new Claim(ClaimTypes.Role, rol));
        }

        return new ClaimsPrincipal(identidad);
    }

    private sealed record RespuestaSesion(string AccessToken);
    private sealed record RespuestaSolicitud(int SolicitudId, int ConversacionId);

    private sealed class AplicacionPruebas(
        string cadenaConexion, string entorno, ClaimsPrincipal? principal) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(entorno).UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
            if (principal is { } identidadPruebas)
            {
                builder.ConfigureTestServices(servicios =>
                {
                    servicios.AddSingleton(identidadPruebas);
                    servicios.AddAuthentication(EsquemaPruebas)
                        .AddScheme<AuthenticationSchemeOptions, AutenticacionPruebas>(EsquemaPruebas, _ => { });
                });
            }
        }
    }

    private sealed class AutenticacionPruebas(
        IOptionsMonitor<AuthenticationSchemeOptions> opciones, ILoggerFactory logger, UrlEncoder encoder,
        ClaimsPrincipal principal) : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}
