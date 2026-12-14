using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Microsoft.AspNetCore.WebUtilities;
using Tajamar.Web.Datos;
using Tajamar.Web.Moderacion;
using Tajamar.Web.Notificaciones;
using Tajamar.Web.Reservas;
using Xunit;
using SameSiteCookie = Microsoft.Net.Http.Headers.SameSiteMode;

namespace Tajamar.IntegrationTests;

public sealed class AccesoRealTests : IAsyncLifetime
{
    private const string UrlProveedor = "https://apicharlasalumnostajamartesting2026.azurewebsites.net";
    private const string RutaSesion = "/api/acceso/sesion";
    private const string RutaCsrf = "/api/acceso/csrf";
    private const string RutaAdminDenuncias = "/api/admin/denuncias";
    private const string CookieSesion = "__Host-Tajamar.Sesion";
    private const string CabeceraCsrf = "X-CSRF-TOKEN";
    private const string UsuarioSimulado = "usuario-simulado";
    private const string ClaveSimulada = "clave-simulada";
    private const string TokenSimulado = "token-simulado";
    private const int IdExterno = 820;
    private BaseSqlTemporal baseTemporal = null!;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task UsaLaMismaIdentidadEnReservasYChatYRevocaLaSesionAlSalir()
    {
        var recursos = await CrearRecursosAsync();
        var simulador = new SimuladorTajamar(IdExterno);
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, simulador);
        using var cliente = CrearCliente(aplicacion);
        using var entrada = await EntrarAsync(cliente);
        Assert.Equal(HttpStatusCode.NoContent, entrada.StatusCode);
        Assert.Empty(await entrada.Content.ReadAsStringAsync());
        Assert.True(entrada.Headers.CacheControl?.NoStore);

        var cookie = ObtenerCookie(entrada, CookieSesion);
        Assert.Equal("/", cookie.Path.ToString());
        Assert.Equal(SameSiteCookie.Strict, cookie.SameSite);
        Assert.True(cookie.Secure && cookie.HttpOnly);
        Assert.False(cookie.Domain.HasValue);
        Assert.Null(cookie.Expires);
        var opciones = aplicacion.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get("AccesoReal");
        var ticket = Assert.IsType<AuthenticationTicket>(opciones.TicketDataFormat.Unprotect(cookie.Value.ToString()));
        var referencia = Assert.Single(ticket.Principal.Claims);
        Assert.Equal("tajamar:sesion", referencia.Type);
        Assert.True(Guid.TryParse(referencia.Value, out _));
        Assert.Equal(1, await ContarSesionesAsync());

        await VerificarEstadoAsync(cliente.GetAsync(recursos.SolicitudPropia), HttpStatusCode.OK);
        await VerificarEstadoAsync(cliente.GetAsync(recursos.ChatPropio), HttpStatusCode.OK);
        await VerificarEstadoAsync(cliente.GetAsync(recursos.SolicitudAjena), HttpStatusCode.NotFound);
        await VerificarEstadoAsync(cliente.GetAsync(recursos.ChatAjeno), HttpStatusCode.NotFound);

        var cookieAnterior = $"{cookie.Name}={cookie.Value}";
        var consulta = await aplicacion.Server.SendAsync(contexto =>
        {
            contexto.Request.Scheme = "https";
            contexto.Request.Method = HttpMethods.Get;
            contexto.Request.Path = recursos.ChatPropio;
            contexto.Request.Headers.Cookie = cookieAnterior;
        });
        Assert.Equal(recursos.UsuarioId.ToString(), consulta.User.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.True(consulta.User.IsInRole("Alumno"));
        Assert.False(consulta.User.IsInRole("Administrador"));

        using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await using (var conexion = CrearConexion(aplicacion, cookieAnterior))
        {
            await conexion.StartAsync(plazo.Token);
        }

        using var salidaSinCsrf = await cliente.DeleteAsync(RutaSesion);
        Assert.Equal(HttpStatusCode.BadRequest, salidaSinCsrf.StatusCode);
        Assert.Equal(1, await ContarSesionesAsync());
        using var salida = await EnviarConCsrfAsync(cliente, HttpMethod.Delete);
        Assert.Equal(HttpStatusCode.NoContent, salida.StatusCode);
        Assert.True(ObtenerCookie(salida, CookieSesion).Expires < DateTimeOffset.UtcNow);
        Assert.Equal(0, await ContarSesionesAsync());

        using var repeticion = CrearCliente(aplicacion, cookies: false);
        repeticion.DefaultRequestHeaders.Add("Cookie", cookieAnterior);
        await VerificarEstadoAsync(repeticion.GetAsync(recursos.SolicitudPropia), HttpStatusCode.Unauthorized);
        await VerificarEstadoAsync(repeticion.GetAsync(recursos.ChatPropio), HttpStatusCode.Unauthorized);
        await using var reconexion = CrearConexion(aplicacion, cookieAnterior);
        var rechazo = await Assert.ThrowsAsync<HttpRequestException>(() => reconexion.StartAsync(plazo.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, rechazo.StatusCode);
        Assert.Equal(2, simulador.Llamadas);

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(2, await db.Solicitudes.CountAsync(solicitud => solicitud.Estado == EstadoSolicitud.Aceptada));
        Assert.Equal(2, await db.Conversaciones.CountAsync(chat => !chat.EscrituraCerrada));
        Assert.Equal("Historial simulado", (await db.Mensajes.SingleAsync()).Texto);
    }

    [Theory]
    [InlineData("credenciales", HttpStatusCode.Unauthorized, 1)]
    [InlineData("inactiva", HttpStatusCode.Unauthorized, 2)]
    [InlineData("perfil-admin-inactivo", HttpStatusCode.Unauthorized, 2)]
    [InlineData("perfil-ausente", HttpStatusCode.ServiceUnavailable, 2)]
    [InlineData("perfil-malformado", HttpStatusCode.ServiceUnavailable, 2)]
    [InlineData("id-invalido", HttpStatusCode.ServiceUnavailable, 2)]
    [InlineData("estado-ausente", HttpStatusCode.ServiceUnavailable, 2)]
    [InlineData("token-ausente", HttpStatusCode.ServiceUnavailable, 1)]
    [InlineData("token-invalido", HttpStatusCode.ServiceUnavailable, 1)]
    [InlineData("token-rechazado", HttpStatusCode.Unauthorized, 2)]
    [InlineData("token-caducado", HttpStatusCode.Unauthorized, 2)]
    [InlineData("caida", HttpStatusCode.ServiceUnavailable, 1)]
    [InlineData("sin-conexion", HttpStatusCode.ServiceUnavailable, 1)]
    [InlineData("timeout", HttpStatusCode.ServiceUnavailable, 1)]
    public async Task RechazaErroresDelProveedorSinSesionNiAlternativaLocal(
        string escenario, HttpStatusCode esperado, int llamadas)
    {
        await using var db = baseTemporal.AbrirContexto();
        var piloto = new UsuarioPrueba { Nombre = "Piloto simulado", Activo = true };
        db.UsuariosPrueba.Add(piloto);
        await db.SaveChangesAsync();

        var simulador = new SimuladorTajamar(piloto.Id, escenario);
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, simulador, "Development");
        using var cliente = CrearCliente(aplicacion);
        using var respuesta = await EntrarAsync(cliente);
        Assert.Equal(esperado, respuesta.StatusCode);
        Assert.False(respuesta.Headers.Contains("Set-Cookie"));
        Assert.Empty(await respuesta.Content.ReadAsStringAsync());
        await VerificarEstadoAsync(cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = piloto.Id }),
            HttpStatusCode.NotFound);
        await VerificarEstadoAsync(cliente.GetAsync("/api/conversaciones/1"), HttpStatusCode.Unauthorized);
        Assert.Equal(llamadas, simulador.Llamadas);
        Assert.Equal(0, await ContarSesionesAsync());
        Assert.Equal(piloto.Id, (await db.UsuariosPrueba.SingleAsync()).Id);
    }

    [Fact]
    public async Task VinculaUnaSolaCuentaConVariosAccesosSinReutilizarLaCuentaDelPiloto()
    {
        await using var db = baseTemporal.AbrirContexto();
        var piloto = new UsuarioPrueba { Nombre = "Piloto simulado", Activo = true };
        db.UsuariosPrueba.Add(piloto);
        await db.SaveChangesAsync();
        var simulador = new SimuladorTajamar(piloto.Id);
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, simulador);

        // Arranca el host antes de lanzar accesos concurrentes de distintos navegadores.
        _ = aplicacion.Server;
        var accesos = Enumerable.Range(0, 4).Select(async _ =>
        {
            using var cliente = CrearCliente(aplicacion);
            await VerificarEstadoAsync(EntrarAsync(cliente), HttpStatusCode.NoContent);
        });
        await Task.WhenAll(accesos);

        var nuevo = await db.UsuariosPrueba.SingleAsync(usuario => usuario.IdUsuarioTajamar == piloto.Id);
        Assert.NotEqual(piloto.Id, nuevo.Id);
        Assert.Equal("Usuario de Tajamar", nuevo.Nombre);
        var anterior = await db.UsuariosPrueba.AsNoTracking().SingleAsync(usuario => usuario.Id == piloto.Id);
        Assert.Null(anterior.IdUsuarioTajamar);
        Assert.Equal("Piloto simulado", anterior.Nombre);
        Assert.Equal(2, await db.UsuariosPrueba.CountAsync());

        using var repeticion = CrearCliente(aplicacion);
        await VerificarEstadoAsync(EntrarAsync(repeticion), HttpStatusCode.NoContent);
        var usuariosDeSesion = await db.Database.SqlQueryRaw<int>("SELECT [UsuarioId] AS [Value] FROM [SesionesAcceso]")
            .ToListAsync();
        Assert.Equal(5, usuariosDeSesion.Count);
        Assert.All(usuariosDeSesion, id => Assert.Equal(nuevo.Id, id));

        nuevo.Activo = false;
        await db.SaveChangesAsync();
        await VerificarEstadoAsync(repeticion.GetAsync("/api/conversaciones/1"), HttpStatusCode.Forbidden);
        using var nuevaEntrada = CrearCliente(aplicacion);
        await VerificarEstadoAsync(EntrarAsync(nuevaEntrada), HttpStatusCode.Unauthorized);
        Assert.Equal(5, await ContarSesionesAsync());
    }

    [Fact]
    public async Task PublicaYBuscaTrayectosConLaCuentaDeTajamarExigiendoCsrf()
    {
        var simulador = new SimuladorTajamar(IdExterno);
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, simulador);
        using var cliente = CrearCliente(aplicacion);
        await VerificarEstadoAsync(EntrarAsync(cliente), HttpStatusCode.NoContent);
        var trayecto = new
        {
            Capacidad = 2,
            Salida = DateTimeOffset.UtcNow.AddDays(2),
            Sentido = 0,
            AdmiteParadas = false,
            OrigenZona = "Vallecas",
            OrigenLatitud = 40.3895m,
            OrigenLongitud = -3.6601m,
            DestinoLatitud = 40.3969m,
            DestinoLongitud = -3.6665m
        };

        await VerificarEstadoAsync(cliente.PostAsJsonAsync("/api/trayectos", trayecto), HttpStatusCode.BadRequest);

        var csrf = Assert.IsType<RespuestaCsrf>(await cliente.GetFromJsonAsync<RespuestaCsrf>(RutaCsrf));
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/trayectos")
        {
            Content = JsonContent.Create(trayecto)
        };
        peticion.Headers.Add(CabeceraCsrf, csrf.Token);
        await VerificarEstadoAsync(cliente.SendAsync(peticion), HttpStatusCode.Created);
        await VerificarEstadoAsync(cliente.GetAsync("/api/trayectos"), HttpStatusCode.OK);

        await using var db = baseTemporal.AbrirContexto();
        Assert.Single(await db.Trayectos.ToListAsync());
    }

    [Fact]
    public async Task RequiereHttpsYCsrfAntesDeEnviarCredenciales()
    {
        var simulador = new SimuladorTajamar(IdExterno);
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, simulador);
        using var sinHttps = aplicacion.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            AllowAutoRedirect = false
        });
        await VerificarEstadoAsync(sinHttps.GetAsync(RutaCsrf), HttpStatusCode.Forbidden);
        await VerificarEstadoAsync(sinHttps.PostAsync(RutaSesion, CrearCredenciales()), HttpStatusCode.Forbidden);
        using var cliente = CrearCliente(aplicacion);
        await VerificarEstadoAsync(cliente.PostAsync(RutaSesion, CrearCredenciales()), HttpStatusCode.BadRequest);

        using var csrf = await cliente.GetAsync(RutaCsrf);
        var cookie = ObtenerCookie(csrf, "__Host-Tajamar.Csrf");
        Assert.True(cookie.HttpOnly && cookie.Secure);
        Assert.Equal(SameSiteCookie.Strict, cookie.SameSite);
        using var peticion = new HttpRequestMessage(HttpMethod.Post, RutaSesion) { Content = CrearCredenciales() };
        peticion.Headers.Add(CabeceraCsrf, "csrf-invalido");
        await VerificarEstadoAsync(cliente.SendAsync(peticion), HttpStatusCode.BadRequest);
        Assert.Equal(0, simulador.Llamadas);
        Assert.Equal(0, await ContarSesionesAsync());
    }

    [Fact]
    public async Task VinculaCadaDispositivoALaSesionYRevocaSoloElDispositivoQueCierra()
    {
        const string ruta = "/api/push";
        const string direccionPrimero = "https://fcm.googleapis.com/fcm/send/primero-simulado";
        const string direccionSegundo = "https://fcm.googleapis.com/fcm/send/segundo-simulado";
        var recursos = await CrearRecursosAsync();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, new SimuladorTajamar(IdExterno));
        using var primero = CrearCliente(aplicacion);
        using var segundo = CrearCliente(aplicacion);
        using var entradaPrimero = await EntrarAsync(primero);
        using var entradaSegundo = await EntrarAsync(segundo);
        Assert.Equal(HttpStatusCode.NoContent, entradaPrimero.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, entradaSegundo.StatusCode);

        using var navegador = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var punto = navegador.ExportParameters(false).Q;
        byte[] publica = [4, .. punto.X!, .. punto.Y!];
        var claves = new
        {
            p256dh = WebEncoders.Base64UrlEncode(publica),
            auth = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(16))
        };
        var cuerpoPrimero = new { direccion = direccionPrimero, claves };
        var cuerpoSegundo = new { direccion = direccionSegundo, claves };
        var csrfPrimero = Assert.IsType<RespuestaCsrf>(await primero.GetFromJsonAsync<RespuestaCsrf>(RutaCsrf));
        var csrfSegundo = Assert.IsType<RespuestaCsrf>(await segundo.GetFromJsonAsync<RespuestaCsrf>(RutaCsrf));

        static async Task<HttpResponseMessage> EnviarConCsrfAsync(HttpClient cliente, string csrf, string destino, object datos)
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Post, destino) { Content = JsonContent.Create(datos) };
            peticion.Headers.Add(CabeceraCsrf, csrf);
            return await cliente.SendAsync(peticion);
        }

        await VerificarEstadoAsync(primero.PostAsJsonAsync(ruta, cuerpoPrimero), HttpStatusCode.BadRequest);
        await VerificarEstadoAsync(EnviarConCsrfAsync(primero, csrfPrimero.Token, ruta, new { direccion = direccionPrimero }),
            HttpStatusCode.BadRequest);
        await VerificarEstadoAsync(EnviarConCsrfAsync(primero, csrfPrimero.Token, ruta, cuerpoPrimero),
            HttpStatusCode.NoContent);
        await VerificarEstadoAsync(EnviarConCsrfAsync(primero, csrfPrimero.Token, ruta, cuerpoPrimero),
            HttpStatusCode.NoContent);
        await VerificarEstadoAsync(EnviarConCsrfAsync(segundo, csrfSegundo.Token, ruta, cuerpoSegundo),
            HttpStatusCode.NoContent);
        await VerificarEstadoAsync(EnviarConCsrfAsync(segundo, csrfSegundo.Token, ruta, cuerpoPrimero),
            HttpStatusCode.Conflict);

        using var estadoAjeno = await segundo.PostAsJsonAsync(ruta + "/estado", new { direccion = direccionPrimero });
        Assert.False((await estadoAjeno.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("activo").GetBoolean());
        await VerificarEstadoAsync(EnviarConCsrfAsync(segundo, csrfSegundo.Token, ruta + "/baja", cuerpoPrimero),
            HttpStatusCode.NoContent);

        await using var db = baseTemporal.AbrirContexto();
        var suscripciones = await db.SuscripcionesPush.AsNoTracking().ToListAsync();
        Assert.Equal(2, suscripciones.Count);
        var suscripcionPrimero = Assert.Single(suscripciones, s => s.Direccion == direccionPrimero);
        var suscripcionSegundo = Assert.Single(suscripciones, s => s.Direccion == direccionSegundo);
        Assert.All(suscripciones, suscripcion =>
        {
            Assert.Equal(recursos.UsuarioId, suscripcion.UsuarioId);
            Assert.NotNull(suscripcion.SesionAccesoId);
            var material = Assert.IsType<string>(suscripcion.MaterialNavegadorProtegido);
            Assert.DoesNotContain(claves.auth, material, StringComparison.Ordinal);
        });
        Assert.NotEqual(suscripcionPrimero.SesionAccesoId, suscripcionSegundo.SesionAccesoId);

        var protector = aplicacion.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Tajamar.Push.Trayectos.Entrega.v1").ToTimeLimitedDataProtector();
        string EmitirTicket(SuscripcionPush suscripcion, TimeSpan duracion) =>
            protector.Protect($"{suscripcion.SesionAccesoId:D}:{suscripcion.Id}", duracion);

        static async Task<HttpResponseMessage> ConsultarEntregaAsync(HttpClient cliente, string ticket)
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/push/trayectos/entrega");
            peticion.Headers.Add("X-Tajamar-Push", ticket);
            return await cliente.SendAsync(peticion);
        }

        var ticketPrimero = EmitirTicket(suscripcionPrimero, TimeSpan.FromMinutes(2));
        var ticketSegundo = EmitirTicket(suscripcionSegundo, TimeSpan.FromMinutes(2));
        using var autorizada = await ConsultarEntregaAsync(primero, ticketPrimero);
        Assert.Equal(HttpStatusCode.NoContent, autorizada.StatusCode);
        Assert.True(autorizada.Headers.CacheControl?.NoStore);
        await VerificarEstadoAsync(ConsultarEntregaAsync(segundo, ticketPrimero), HttpStatusCode.NotFound);
        var caducado = EmitirTicket(suscripcionPrimero, TimeSpan.FromMinutes(-2));
        await VerificarEstadoAsync(ConsultarEntregaAsync(primero, caducado), HttpStatusCode.NotFound);

        using var logout = new HttpRequestMessage(HttpMethod.Delete, RutaSesion);
        logout.Headers.Add(CabeceraCsrf, csrfPrimero.Token);
        await VerificarEstadoAsync(primero.SendAsync(logout), HttpStatusCode.NoContent);
        await VerificarEstadoAsync(ConsultarEntregaAsync(primero, ticketPrimero), HttpStatusCode.Unauthorized);
        await VerificarEstadoAsync(ConsultarEntregaAsync(segundo, ticketSegundo), HttpStatusCode.NoContent);
        var restante = Assert.Single(await db.SuscripcionesPush.AsNoTracking().ToListAsync());
        Assert.Equal(direccionSegundo, restante.Direccion);

        await VerificarEstadoAsync(EnviarConCsrfAsync(segundo, csrfSegundo.Token, ruta + "/baja", cuerpoSegundo),
            HttpStatusCode.NoContent);
        Assert.Empty(await db.SuscripcionesPush.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("rol-solo-login")]
    [InlineData("rol-solo-perfil")]
    [InlineData("rol-contradictorio")]
    [InlineData("rol-nombre-distinto")]
    [InlineData("rol-codigo-no-numerico")]
    [InlineData("alumno")]
    public async Task ConservaUnaSesionOrdinariaSiElRolAdministrativoNoSeVerifica(string escenario)
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion,
            new SimuladorTajamar(IdExterno, escenario));
        using var cliente = CrearCliente(aplicacion);

        using var datosCliente = JsonContent.Create(new
        {
            userName = UsuarioSimulado, password = ClaveSimulada, idRole = 3, role = "ADMINISTRADOR"
        });
        await VerificarEstadoAsync(EnviarConCsrfAsync(cliente, HttpMethod.Post, datosCliente), HttpStatusCode.NoContent);
        await VerificarEstadoAsync(cliente.GetAsync("/api/eventos"), HttpStatusCode.OK);
        await VerificarEstadoAsync(cliente.GetAsync(RutaAdminDenuncias), HttpStatusCode.Forbidden);

        await using var db = baseTemporal.AbrirContexto();
        var rol = await db.Database.SqlQueryRaw<byte>("SELECT [RolAutorizado] AS [Value] FROM [SesionesAcceso]")
            .SingleAsync();
        Assert.Equal((byte)0, rol);
    }

    [Fact]
    public async Task ElAdministradorSinCursoResuelveYElCierreRevocaSuSesionSql()
    {
        var recursos = await CrearRecursosAsync();
        await using var db = baseTemporal.AbrirContexto();
        var mensaje = await db.Mensajes.SingleAsync();
        var denuncia = new Denuncia
        {
            MensajeId = mensaje.Id, DenuncianteId = recursos.UsuarioId, Categoria = CategoriaDenuncia.Spam,
            Estado = EstadoDenuncia.Pendiente, CreadaEn = DateTimeOffset.UtcNow
        };
        db.Denuncias.Add(denuncia);
        await db.SaveChangesAsync();

        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion,
            new SimuladorTajamar(IdExterno, "perfil-admin-sin-curso"));
        using var cliente = CrearCliente(aplicacion);
        using var entrada = await EntrarAsync(cliente);
        Assert.Equal(HttpStatusCode.NoContent, entrada.StatusCode);
        var cuenta = await db.UsuariosPrueba.SingleAsync(candidata => candidata.Id == recursos.UsuarioId);
        Assert.Equal(IdExterno, cuenta.IdUsuarioTajamar);
        Assert.True(cuenta.Activo);

        var cookie = ObtenerCookie(entrada, CookieSesion);
        var formato = aplicacion.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get("AccesoReal").TicketDataFormat;
        var referencia = Assert.Single(Assert.IsType<AuthenticationTicket>(formato.Unprotect(cookie.Value.ToString()))
            .Principal.Claims);
        Assert.Equal("tajamar:sesion", referencia.Type);
        var sesionId = Guid.Parse(referencia.Value);
        var validez = await db.Database.SqlQuery<int>($"""
            SELECT [UsuarioId] AS [Value] FROM [SesionesAcceso]
            WHERE [Id] = {sesionId} AND [RolAutorizado] = 2
            """).SingleAsync();
        Assert.Equal(cuenta.Id, validez);

        var cola = await cliente.GetFromJsonAsync<JsonElement>(RutaAdminDenuncias);
        Assert.Equal(denuncia.Id, Assert.Single(cola.GetProperty("denuncias").EnumerateArray()).GetProperty("id").GetInt32());
        var ruta = $"{RutaAdminDenuncias}/{denuncia.Id}/resolucion";
        await VerificarEstadoAsync(cliente.PutAsync(ruta, content: null), HttpStatusCode.BadRequest);
        await VerificarEstadoAsync(EnviarConCsrfAsync(cliente, HttpMethod.Put, ruta: ruta), HttpStatusCode.OK);
        var detalle = await cliente.GetFromJsonAsync<JsonElement>($"{RutaAdminDenuncias}/{denuncia.Id}");
        Assert.Equal("Resuelta", detalle.GetProperty("estado").GetString());
        Assert.Equal(EstadoDenuncia.Resuelta,
            await db.Denuncias.Where(fila => fila.Id == denuncia.Id).Select(fila => fila.Estado).SingleAsync());

        await VerificarEstadoAsync(EnviarConCsrfAsync(cliente, HttpMethod.Delete), HttpStatusCode.NoContent);
        using var anterior = CrearCliente(aplicacion, cookies: false);
        anterior.DefaultRequestHeaders.Add("Cookie", $"{cookie.Name}={cookie.Value}");
        await VerificarEstadoAsync(anterior.GetAsync(RutaAdminDenuncias), HttpStatusCode.Unauthorized);
        Assert.Equal(0, await ContarSesionesAsync());
    }

    [Fact]
    public async Task DesactivarLaCuentaRevocaAmbasSesionesDeAdministrador()
    {
        var simulador = new SimuladorTajamar(IdExterno, "perfil-admin-sin-curso");
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, simulador);
        using var primera = CrearCliente(aplicacion);
        using var segunda = CrearCliente(aplicacion);
        await VerificarEstadoAsync(EntrarAsync(primera), HttpStatusCode.NoContent);
        await VerificarEstadoAsync(EntrarAsync(segunda), HttpStatusCode.NoContent);
        await VerificarEstadoAsync(primera.GetAsync(RutaAdminDenuncias), HttpStatusCode.OK);
        await VerificarEstadoAsync(segunda.GetAsync(RutaAdminDenuncias), HttpStatusCode.OK);

        await using var db = baseTemporal.AbrirContexto();
        var usuarioId = await db.UsuariosPrueba.Select(usuario => usuario.Id).SingleAsync();
        var servidor = typeof(Program).Assembly;
        var desactivar = servidor.GetType("Tajamar.Web.Acceso.AccesoReal", throwOnError: true)!
            .GetMethod("DesactivarUsuarioAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        var conexiones = aplicacion.Services.GetRequiredService(
            servidor.GetType("Tajamar.Web.Acceso.ConexionesAcceso", throwOnError: true)!);
        var resultado = (Task<bool>)desactivar.Invoke(null, [db, conexiones, usuarioId, null, CancellationToken.None])!;
        Assert.True(await resultado);

        await VerificarEstadoAsync(primera.GetAsync(RutaAdminDenuncias), HttpStatusCode.Unauthorized);
        await VerificarEstadoAsync(segunda.GetAsync(RutaAdminDenuncias), HttpStatusCode.Unauthorized);
        await VerificarEstadoAsync(EntrarAsync(primera), HttpStatusCode.Unauthorized);
        Assert.False(await db.UsuariosPrueba.Select(usuario => usuario.Activo).SingleAsync());
        Assert.Equal(0, await ContarSesionesAsync());
    }

    [Fact]
    public async Task LaMigracionConservaLaSesionAnteriorConElRolOrdinario()
    {
        await using var anterior = await BaseSqlTemporal.CrearAsync();
        await using var db = anterior.AbrirContexto();
        await db.GetService<IMigrator>().MigrateAsync("20261214213000_CrearChatsEquiposExistentes");
        var pendiente = Assert.Single(await db.Database.GetPendingMigrationsAsync(),
            id => id.EndsWith("_AnadirRolAutorizadoASesionesAcceso", StringComparison.Ordinal));
        var sesionId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [UsuariosPrueba] ([Nombre], [Activo], [IdUsuarioTajamar])
                VALUES (N'Cuenta anterior de prueba', 1, {IdExterno});
            DECLARE @usuario int = SCOPE_IDENTITY();
            INSERT INTO [SesionesAcceso] ([Id], [UsuarioId], [ExpiraEn])
                VALUES ({sesionId}, @usuario, DATEADD(hour, 1, SYSDATETIMEOFFSET()));
            INSERT INTO [SuscripcionesPush] ([UsuarioId], [Direccion], [CreadaEn], [SesionAccesoId])
                VALUES (@usuario, N'https://fcm.googleapis.com/fcm/send/sesion-anterior-simulada',
                    SYSDATETIMEOFFSET(), {sesionId});
            """);
        await db.Database.MigrateAsync();
        Assert.Contains(pendiente, await db.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var rol = await db.Database.SqlQuery<byte>($"""
            SELECT [RolAutorizado] AS [Value] FROM [SesionesAcceso] WHERE [Id] = {sesionId}
            """).SingleAsync();
        Assert.Equal((byte)0, rol);
        Assert.Equal(sesionId, (await db.SuscripcionesPush.SingleAsync()).SesionAccesoId);

        var simulador = new SimuladorTajamar(IdExterno);
        await using var aplicacion = new AplicacionPruebas(anterior.CadenaConexion, simulador);
        using var cliente = CrearCliente(aplicacion, cookies: false);
        const string esquema = "AccesoReal";
        var formato = aplicacion.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(esquema).TicketDataFormat;
        var identidad = new ClaimsIdentity([new Claim("tajamar:sesion", sesionId.ToString("D"))], esquema);
        var propiedades = new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) };
        var cookie = formato.Protect(new AuthenticationTicket(new ClaimsPrincipal(identidad), propiedades, esquema));
        cliente.DefaultRequestHeaders.Add("Cookie", $"{CookieSesion}={cookie}");
        await VerificarEstadoAsync(cliente.GetAsync("/api/eventos"), HttpStatusCode.OK);
        await VerificarEstadoAsync(cliente.GetAsync(RutaAdminDenuncias), HttpStatusCode.Forbidden);
        Assert.Equal(0, simulador.Llamadas);
    }


    [Fact]
    public async Task ReemplazaLaSesionAnteriorYRechazaUnaSesionCaducadaEnSql()
    {
        var recursos = await CrearRecursosAsync();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, new SimuladorTajamar(IdExterno));
        using var cliente = CrearCliente(aplicacion);
        using var inicial = await EntrarAsync(cliente);
        Assert.Equal(HttpStatusCode.NoContent, inicial.StatusCode);
        var anterior = ObtenerCookie(inicial, CookieSesion);
        using var renovada = await EntrarAsync(cliente);
        Assert.Equal(HttpStatusCode.NoContent, renovada.StatusCode);
        Assert.NotEqual(anterior.Value, ObtenerCookie(renovada, CookieSesion).Value);
        Assert.Equal(1, await ContarSesionesAsync());
        using var repeticion = CrearCliente(aplicacion, cookies: false);
        repeticion.DefaultRequestHeaders.Add("Cookie", $"{anterior.Name}={anterior.Value}");
        await VerificarEstadoAsync(repeticion.GetAsync(recursos.ChatPropio), HttpStatusCode.Unauthorized);
        await VerificarEstadoAsync(cliente.GetAsync(recursos.ChatPropio), HttpStatusCode.OK);

        await using var db = baseTemporal.AbrirContexto();
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE [SesionesAcceso] SET [ExpiraEn] = DATEADD(MINUTE, -1, SYSDATETIMEOFFSET())");
        await VerificarEstadoAsync(cliente.GetAsync(recursos.ChatPropio), HttpStatusCode.Unauthorized);
    }

    private async Task<Recursos> CrearRecursosAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        var viajero = new UsuarioPrueba { Nombre = "Viajero simulado", Activo = true, IdUsuarioTajamar = IdExterno };
        var tercero = new UsuarioPrueba { Nombre = "Otro viajero simulado", Activo = true };
        var conductor = new UsuarioPrueba { Nombre = "Conductor simulado", Activo = true };
        db.UsuariosPrueba.AddRange(viajero, tercero, conductor);
        await db.SaveChangesAsync();
        var trayecto = new Trayecto
        {
            ConductorId = conductor.Id, Capacidad = 2, Publicado = true, Salida = DateTimeOffset.UtcNow.AddDays(1)
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();
        var propia = new Solicitud { TrayectoId = trayecto.Id, ViajeroId = viajero.Id, Estado = EstadoSolicitud.Aceptada };
        var ajena = new Solicitud { TrayectoId = trayecto.Id, ViajeroId = tercero.Id, Estado = EstadoSolicitud.Aceptada };
        var chatPropio = new Conversacion { Solicitud = propia };
        var chatAjeno = new Conversacion { Solicitud = ajena };
        chatPropio.Miembros.Add(new MiembroConversacion { UsuarioId = viajero.Id });
        chatAjeno.Miembros.Add(new MiembroConversacion { UsuarioId = tercero.Id });
        db.Conversaciones.AddRange(chatPropio, chatAjeno);
        await db.SaveChangesAsync();
        db.Mensajes.Add(new Mensaje { ConversacionId = chatPropio.Id, AutorId = viajero.Id, Texto = "Historial simulado" });
        await db.SaveChangesAsync();
        return new Recursos(viajero.Id,
            $"/api/trayectos/{trayecto.Id}/solicitudes/{propia.Id}", $"/api/trayectos/{trayecto.Id}/solicitudes/{ajena.Id}",
            $"/api/conversaciones/{chatPropio.Id}", $"/api/conversaciones/{chatAjeno.Id}");
    }

    private async Task<int> ContarSesionesAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        return await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM [SesionesAcceso]").SingleAsync();
    }

    private static HttpClient CrearCliente(AplicacionPruebas aplicacion, bool cookies = true) =>
        aplicacion.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = cookies
        });

    private static HubConnection CrearConexion(AplicacionPruebas aplicacion, string cookie) =>
        new HubConnectionBuilder().WithUrl("https://localhost/hubs/reservas", opciones =>
        {
            opciones.Transports = HttpTransportType.LongPolling;
            opciones.Headers["Cookie"] = cookie;
            opciones.HttpMessageHandlerFactory = _ => aplicacion.Server.CreateHandler();
        }).Build();

    private static SetCookieHeaderValue ObtenerCookie(HttpResponseMessage respuesta, string nombre) =>
        Assert.Single(respuesta.Headers.GetValues("Set-Cookie").Select(valor => SetCookieHeaderValue.Parse(valor)),
            cookie => cookie.Name.Equals(nombre, StringComparison.Ordinal));

    private static JsonContent CrearCredenciales() =>
        JsonContent.Create(new { userName = UsuarioSimulado, password = ClaveSimulada });

    private static async Task<HttpResponseMessage> EntrarAsync(HttpClient cliente) =>
        await EnviarConCsrfAsync(cliente, HttpMethod.Post, CrearCredenciales());

    private static async Task<HttpResponseMessage> EnviarConCsrfAsync(
        HttpClient cliente, HttpMethod metodo, HttpContent? contenido = null, string ruta = RutaSesion)
    {
        using var peticion = new HttpRequestMessage(metodo, ruta) { Content = contenido };
        var csrf = Assert.IsType<RespuestaCsrf>(await cliente.GetFromJsonAsync<RespuestaCsrf>(RutaCsrf));
        peticion.Headers.Add(CabeceraCsrf, csrf.Token);
        return await cliente.SendAsync(peticion);
    }

    private static async Task VerificarEstadoAsync(Task<HttpResponseMessage> peticion, HttpStatusCode esperado)
    {
        using var respuesta = await peticion;
        Assert.Equal(esperado, respuesta.StatusCode);
    }

    private sealed record RespuestaCsrf(string Token);
    private sealed record Recursos(int UsuarioId, string SolicitudPropia, string SolicitudAjena, string ChatPropio, string ChatAjeno);

    private sealed class AplicacionPruebas(string cadenaConexion, SimuladorTajamar simulador, string entorno = "Production")
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(entorno)
                .UseSetting("ConnectionStrings:Tajamar", cadenaConexion)
                .UseSetting("AccesoTajamar:UrlBase", UrlProveedor);
            builder.ConfigureTestServices(servicios => servicios.ConfigureAll<HttpClientFactoryOptions>(opciones =>
                opciones.HttpMessageHandlerBuilderActions.Add(cliente => cliente.PrimaryHandler = simulador)));
        }
    }

    private sealed class SimuladorTajamar(int idExterno, string escenario = "valido") : HttpMessageHandler
    {
        private int llamadas;
        internal int Llamadas => llamadas;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref llamadas);
            Assert.Equal(UrlProveedor, peticion.RequestUri!.GetLeftPart(UriPartial.Authority));
            Assert.Empty(peticion.RequestUri.Query);
            if (peticion.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/Auth/Login", peticion.RequestUri.AbsolutePath);
                Assert.Null(peticion.Headers.Authorization);
                using var datos = JsonDocument.Parse(await peticion.Content!.ReadAsStringAsync(cancellationToken));
                Assert.Equal(2, datos.RootElement.EnumerateObject().Count());
                Assert.Equal(UsuarioSimulado, datos.RootElement.GetProperty("userName").GetString());
                Assert.Equal(ClaveSimulada, datos.RootElement.GetProperty("password").GetString());
                return escenario switch
                {
                    "credenciales" => new(HttpStatusCode.Unauthorized),
                    "caida" => new(HttpStatusCode.ServiceUnavailable),
                    "sin-conexion" => throw new HttpRequestException("Fallo simulado"),
                    "timeout" => throw new TaskCanceledException("Espera agotada simulada"),
                    "token-ausente" => Json("{}"),
                    "token-invalido" => Json("""{"response":"token con espacios"}"""),
                    "alumno" =>
                        Json(JsonSerializer.Serialize(new { response = TokenSimulado, idrole = 7, role = "ALUMNO" })),
                    "rol-solo-login" or "rol-contradictorio" or "rol-nombre-distinto" or "rol-codigo-no-numerico"
                        or "perfil-admin-sin-curso" or "perfil-admin-inactivo" =>
                        Json(JsonSerializer.Serialize(new { response = TokenSimulado, idrole = 3, role = "ADMINISTRADOR" })),
                    _ => Json(JsonSerializer.Serialize(new { response = TokenSimulado, role = "Administrador" }))
                };
            }

            Assert.Equal(HttpMethod.Get, peticion.Method);
            Assert.Equal("/api/Usuarios/Perfil", peticion.RequestUri.AbsolutePath);
            Assert.Equal("Bearer", peticion.Headers.Authorization?.Scheme);
            Assert.Equal(TokenSimulado, peticion.Headers.Authorization?.Parameter);
            return escenario switch
            {
                "perfil-ausente" => Json("{}"),
                "perfil-malformado" => Json("{"),
                "id-invalido" => Json("""{"usuario":{"idUsuario":"820","estadoUsuario":true}}"""),
                "estado-ausente" => Json("""{"usuario":{"idUsuario":820}}"""),
                "token-rechazado" => new(HttpStatusCode.Forbidden),
                "token-caducado" => new(HttpStatusCode.Unauthorized),
                "alumno" =>
                    Json(JsonSerializer.Serialize(new
                    {
                        usuario = new { idUsuario = idExterno, estadoUsuario = true, idRole = 7, role = "ALUMNO" }
                    })),
                "rol-nombre-distinto" =>
                    Json(JsonSerializer.Serialize(new
                    {
                        usuario = new { idUsuario = idExterno, estadoUsuario = true, idRole = 3, role = "ALUMNO" }
                    })),
                "rol-codigo-no-numerico" =>
                    Json(JsonSerializer.Serialize(new
                    {
                        usuario = new { idUsuario = idExterno, estadoUsuario = true, idRole = "3", role = "ADMINISTRADOR" }
                    })),
                "perfil-admin-sin-curso" or "perfil-admin-inactivo" or "rol-solo-perfil" =>
                    Json(JsonSerializer.Serialize(new
                    {
                        usuario = new
                        {
                            idUsuario = idExterno, estadoUsuario = escenario != "perfil-admin-inactivo", nombre = "Cuenta de prueba",
                            idRole = 3, role = "ADMINISTRADOR", idCurso = 0, idCursoUsuario = 0
                        },
                        charlas = Array.Empty<object>()
                    })),
                "rol-solo-login" =>
                    Json(JsonSerializer.Serialize(new { usuario = new { idUsuario = idExterno, estadoUsuario = true } })),
                "rol-contradictorio" =>
                    Json(JsonSerializer.Serialize(new
                    {
                        usuario = new { idUsuario = idExterno, estadoUsuario = true, idRole = 1, role = "ADMINISTRADOR" }
                    })),
                _ => Json(JsonSerializer.Serialize(new
                {
                    usuario = new
                    {
                        idUsuario = idExterno, estadoUsuario = escenario != "inactiva",
                        idCursoUsuario = 1234, role = "Administrador", idRole = 1
                    }
                }))
            };
        }

        private static HttpResponseMessage Json(string cuerpo) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(cuerpo, Encoding.UTF8, "application/json")
        };
    }
}

public sealed class MigracionAccesoRealTests
{
    [Fact]
    public async Task AmpliaElEsquemaExistenteSinReasignarUsuariosReservasNiHistorial()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.GetService<IMigrator>().MigrateAsync("20261208175317_AmpliarModeloCocheCompartido");
        var pendientes = await db.Database.GetPendingMigrationsAsync();
        Assert.EndsWith("_AccesoRealTajamar", pendientes.First());

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO [UsuariosPrueba] ([Nombre], [Activo]) VALUES (N'Conductor simulado', 1);
            DECLARE @conductor int = SCOPE_IDENTITY();
            INSERT INTO [UsuariosPrueba] ([Nombre], [Activo]) VALUES (N'Viajero simulado', 0);
            DECLARE @viajero int = SCOPE_IDENTITY();
            INSERT INTO [Trayectos] ([ConductorId], [Capacidad], [Salida], [Publicado])
                VALUES (@conductor, 2, SYSDATETIMEOFFSET(), 1);
            DECLARE @trayecto int = SCOPE_IDENTITY();
            INSERT INTO [Solicitudes] ([TrayectoId], [ViajeroId], [Estado]) VALUES (@trayecto, @viajero, 1);
            DECLARE @solicitud int = SCOPE_IDENTITY();
            INSERT INTO [Conversaciones] ([SolicitudId], [EscrituraCerrada]) VALUES (@solicitud, 1);
            DECLARE @chat int = SCOPE_IDENTITY();
            INSERT INTO [MiembrosConversacion] ([ConversacionId], [UsuarioId]) VALUES (@chat, @viajero);
            INSERT INTO [Mensajes] ([ConversacionId], [AutorId], [Texto]) VALUES (@chat, @viajero, N'Historial simulado');
            """);

        await db.Database.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
        var pilotos = await db.UsuariosPrueba.OrderBy(usuario => usuario.Id).ToArrayAsync();
        Assert.Equal(2, pilotos.Length);
        Assert.All(pilotos, piloto => Assert.Null(piloto.IdUsuarioTajamar));
        Assert.Equal("Conductor simulado", pilotos[0].Nombre);
        Assert.True(pilotos[0].Activo);
        Assert.Equal("Viajero simulado", pilotos[1].Nombre);
        Assert.False(pilotos[1].Activo);
        var trayecto = await db.Trayectos.SingleAsync();
        var solicitud = await db.Solicitudes.SingleAsync();
        var chat = await db.Conversaciones.SingleAsync();
        var mensaje = await db.Mensajes.SingleAsync();
        Assert.Equal(pilotos[0].Id, trayecto.ConductorId);
        Assert.Equal(pilotos[1].Id, solicitud.ViajeroId);
        Assert.Equal(EstadoSolicitud.Aceptada, solicitud.Estado);
        Assert.Equal(solicitud.Id, chat.SolicitudId);
        Assert.True(chat.EscrituraCerrada);
        Assert.Equal(pilotos[1].Id, (await db.MiembrosConversacion.SingleAsync()).UsuarioId);
        Assert.Equal(chat.Id, mensaje.ConversacionId);
        Assert.Equal(pilotos[1].Id, mensaje.AutorId);
        Assert.Equal("Historial simulado", mensaje.Texto);

        db.UsuariosPrueba.AddRange(
            new UsuarioPrueba { Nombre = "Cuenta simulada", Activo = true, IdUsuarioTajamar = 87 },
            new UsuarioPrueba { Nombre = "Duplicado simulado", Activo = true, IdUsuarioTajamar = 87 });
        var colision = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.IsType<Microsoft.Data.SqlClient.SqlException>(colision.InnerException);
    }
}
