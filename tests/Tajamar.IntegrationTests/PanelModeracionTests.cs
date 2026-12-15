using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class PanelModeracionTests
{
    private const string RutaPanel = "/admin.html";
    private const string RutaCola = "/api/admin/denuncias";
    private const string RutaSesion = "/api/acceso/sesion";
    private const string ProveedorPruebas = "https://apicharlasalumnostajamartesting2026.azurewebsites.net";
    private const string ClaveSimulada = "clave-sintetica-T013";
    private const int IdExternoAdministrador = 901300;

    [Fact]
    public async Task SoloLaSesionDeAdministradorActivoAbreLaVistaYElServidorRevalidaCadaAcceso()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var visitante = CrearCliente(aplicacion);
        using var alumno = CrearCliente(aplicacion);
        using var administrador = CrearCliente(aplicacion);

        await VerificarDenegacionAsync(visitante, HttpStatusCode.Unauthorized);
        await CambiarSesionAsync(alumno, HttpMethod.Post, "alumno-t013");
        await VerificarDenegacionAsync(alumno, HttpStatusCode.Forbidden);
        Assert.False(await EsAdministradorAsync(visitante));
        Assert.False(await EsAdministradorAsync(alumno));

        await CambiarSesionAsync(administrador, HttpMethod.Post, "admin-t013");
        using var panel = await administrador.GetAsync(RutaPanel);
        Assert.Equal(HttpStatusCode.OK, panel.StatusCode);
        Assert.True(await EsAdministradorAsync(administrador));
        Assert.Equal("text/html", panel.Content.Headers.ContentType?.MediaType);
        Assert.True(panel.Headers.CacheControl?.NoStore);
        Assert.Contains("Administración y moderación", await panel.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        using var peticionCabeceras = new HttpRequestMessage(HttpMethod.Head, RutaPanel);
        using var cabeceras = await administrador.SendAsync(peticionCabeceras);
        Assert.Equal(HttpStatusCode.OK, cabeceras.StatusCode);
        Assert.True(cabeceras.Headers.CacheControl?.NoStore);
        Assert.Empty(await cabeceras.Content.ReadAsByteArrayAsync());
        using var cola = await administrador.GetAsync(RutaCola);
        Assert.Equal(HttpStatusCode.OK, cola.StatusCode);
        Assert.True(cola.Headers.CacheControl?.NoStore);
        using var recursoPrivado = await visitante.GetAsync("/Moderacion/admin.html");
        Assert.Equal(HttpStatusCode.NotFound, recursoPrivado.StatusCode);

        var cuentas = db.UsuariosPrueba.Where(cuenta => cuenta.IdUsuarioTajamar == IdExternoAdministrador);
        Assert.Equal(1, await cuentas.ExecuteUpdateAsync(cambios => cambios.SetProperty(cuenta => cuenta.Activo, false)));
        await VerificarDenegacionAsync(administrador, HttpStatusCode.Forbidden);
        Assert.Equal(1, await cuentas.ExecuteUpdateAsync(cambios => cambios.SetProperty(cuenta => cuenta.Activo, true)));

        var pasada = DateTimeOffset.UtcNow.AddMinutes(-1);
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE [SesionesAcceso] SET [ExpiraEn] = {pasada}
            WHERE [UsuarioId] IN (SELECT [Id] FROM [UsuariosPrueba] WHERE [IdUsuarioTajamar] = {IdExternoAdministrador})
            """));
        await VerificarDenegacionAsync(administrador, HttpStatusCode.Unauthorized);
        await CambiarSesionAsync(administrador, HttpMethod.Post, "admin-t013");
        using var trasVolverAEntrar = await administrador.GetAsync(RutaPanel);
        Assert.Equal(HttpStatusCode.OK, trasVolverAEntrar.StatusCode);
        await CambiarSesionAsync(administrador, HttpMethod.Delete);
        await VerificarDenegacionAsync(administrador, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ElPilotoNoPublicaLaVistaAdministrativa()
    {
        await using var baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, piloto: true);
        using var cliente = CrearCliente(aplicacion);

        using var portada = await cliente.GetAsync("/index.html");
        Assert.Equal(HttpStatusCode.OK, portada.StatusCode);
        using var panel = await cliente.GetAsync(RutaPanel);
        Assert.Equal(HttpStatusCode.NotFound, panel.StatusCode);
    }

    private static async Task<bool> EsAdministradorAsync(HttpClient cliente)
    {
        using var respuesta = await cliente.GetAsync("/api/acceso/rol");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var documento = await System.Text.Json.JsonDocument.ParseAsync(await respuesta.Content.ReadAsStreamAsync());
        return documento.RootElement.GetProperty("esAdministrador").GetBoolean();
    }

    private static HttpClient CrearCliente(AplicacionPruebas aplicacion) =>
        aplicacion.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });

    private static async Task VerificarDenegacionAsync(HttpClient cliente, HttpStatusCode estado)
    {
        foreach (var metodo in new[] { HttpMethod.Get, HttpMethod.Head })
        {
            using var peticion = new HttpRequestMessage(metodo, RutaPanel);
            using var respuesta = await cliente.SendAsync(peticion);
            Assert.Equal(estado, respuesta.StatusCode);
            Assert.Empty(await respuesta.Content.ReadAsByteArrayAsync());
        }
        using var cola = await cliente.GetAsync(RutaCola);
        Assert.Equal(estado, cola.StatusCode);
    }

    private static async Task CambiarSesionAsync(HttpClient cliente, HttpMethod metodo, string? usuario = null)
    {
        using var peticion = new HttpRequestMessage(metodo, RutaSesion);
        if (usuario is not null)
        {
            peticion.Content = JsonContent.Create(new { userName = usuario, password = ClaveSimulada });
        }
        var csrf = Assert.IsType<RespuestaCsrf>(await cliente.GetFromJsonAsync<RespuestaCsrf>("/api/acceso/csrf"));
        peticion.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        using var respuesta = await cliente.SendAsync(peticion);
        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
    }

    private sealed record RespuestaCsrf(string Token);
    private sealed record Credenciales(string UserName, string Password);

    private sealed class AplicacionPruebas(string conexion, bool piloto = false) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(piloto ? "Development" : "Production")
                .UseSetting("ConnectionStrings:Tajamar", conexion)
                .UseSetting("AccesoTajamar:UrlBase", piloto ? "" : ProveedorPruebas)
                .UseSetting("Telegram:Token", "");
            builder.ConfigureTestServices(servicios => servicios.ConfigureAll<HttpClientFactoryOptions>(opciones =>
                opciones.HttpMessageHandlerBuilderActions.Add(cliente => cliente.PrimaryHandler = new ProveedorSimulado())));
        }
    }

    private sealed class ProveedorSimulado : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion,
            CancellationToken cancellationToken)
        {
            Assert.Equal(ProveedorPruebas, peticion.RequestUri!.GetLeftPart(UriPartial.Authority));
            if (peticion.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/Auth/Login", peticion.RequestUri.AbsolutePath);
                var credenciales = await peticion.Content!.ReadFromJsonAsync<Credenciales>(cancellationToken);
                if (credenciales?.Password != ClaveSimulada || credenciales.UserName is not ("admin-t013" or "alumno-t013"))
                {
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                }

                var administrador = credenciales.UserName == "admin-t013";
                return Json(new
                {
                    response = credenciales.UserName, idrole = administrador ? 3 : 7,
                    role = administrador ? "ADMINISTRADOR" : "ALUMNO"
                });
            }

            Assert.Equal(HttpMethod.Get, peticion.Method);
            Assert.Equal("/api/Usuarios/Perfil", peticion.RequestUri.AbsolutePath);
            Assert.Equal("Bearer", peticion.Headers.Authorization?.Scheme);
            var permiso = peticion.Headers.Authorization?.Parameter;
            Assert.True(permiso is "admin-t013" or "alumno-t013");
            var esAdministrador = permiso == "admin-t013";
            return Json(new
            {
                usuario = new
                {
                    idUsuario = esAdministrador ? IdExternoAdministrador : IdExternoAdministrador + 1,
                    nombre = "Cuenta ficticia T013", estadoUsuario = true, idRole = esAdministrador ? 3 : 7,
                    role = esAdministrador ? "ADMINISTRADOR" : "ALUMNO"
                }
            });
        }

        private static HttpResponseMessage Json<T>(T datos) =>
            new(HttpStatusCode.OK) { Content = JsonContent.Create(datos) };
    }
}
