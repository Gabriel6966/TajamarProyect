using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class AccesoTests : IAsyncLifetime
{
    private BaseSqlTemporal baseTemporal = null!;
    private int activoId;
    private int inactivoId;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var activo = new UsuarioPrueba { Nombre = "Alumna activa", Activo = true };
        var inactivo = new UsuarioPrueba { Nombre = "Alumno inactivo", Activo = false };
        db.UsuariosPrueba.AddRange(activo, inactivo);
        await db.SaveChangesAsync();

        activoId = activo.Id;
        inactivoId = inactivo.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task UsuarioActivoPuedeIniciarSesionYConsultarRecursoProtegido()
    {
        await using var aplicacion = CrearAplicacion("Development");
        using var cliente = aplicacion.CreateClient();

        using var sesionResp = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = activoId });
        Assert.Equal(HttpStatusCode.OK, sesionResp.StatusCode);
        var sesion = Assert.IsType<RespuestaSesion>(await sesionResp.Content.ReadFromJsonAsync<RespuestaSesion>());
        Assert.False(string.IsNullOrWhiteSpace(sesion.AccessToken));

        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion.AccessToken);

        using var perfilResp = await cliente.GetAsync("/api/acceso/sesion");
        Assert.Equal(HttpStatusCode.OK, perfilResp.StatusCode);
        var perfil = Assert.IsType<PerfilSesion>(await perfilResp.Content.ReadFromJsonAsync<PerfilSesion>());
        Assert.Equal(activoId, perfil.UsuarioId);
        Assert.Equal("Alumna activa", perfil.Nombre);

        using var trayectosResp = await cliente.GetAsync("/api/trayectos");
        Assert.Equal(HttpStatusCode.OK, trayectosResp.StatusCode);
    }

    [Theory]
    [InlineData(0, HttpStatusCode.BadRequest)]
    [InlineData(-5, HttpStatusCode.BadRequest)]
    [InlineData(999999, HttpStatusCode.Forbidden)]
    public async Task RechazaUsuarioInvalidoOInexistenteSinEmitirToken(int usuarioId, HttpStatusCode esperado)
    {
        await using var aplicacion = CrearAplicacion("Development");
        using var cliente = aplicacion.CreateClient();

        using var respuesta = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = usuarioId });

        Assert.Equal(esperado, respuesta.StatusCode);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("accessToken", cuerpo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeniegaAccesoAUsuarioInactivoInclusoConTokenPrevio()
    {
        await using var aplicacion = CrearAplicacion("Development");
        using var cliente = aplicacion.CreateClient();

        using var intentoInactivo = await cliente.PostAsJsonAsync(
            "/api/desarrollo/sesion",
            new { UsuarioId = inactivoId });
        Assert.Equal(HttpStatusCode.Forbidden, intentoInactivo.StatusCode);

        using var sesionResp = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = activoId });
        sesionResp.EnsureSuccessStatusCode();
        var sesion = Assert.IsType<RespuestaSesion>(await sesionResp.Content.ReadFromJsonAsync<RespuestaSesion>());
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion.AccessToken);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var usuario = await db.UsuariosPrueba.SingleAsync(u => u.Id == activoId);
            usuario.Activo = false;
            await db.SaveChangesAsync();
        }

        using var perfilDenegado = await cliente.GetAsync("/api/acceso/sesion");
        Assert.Equal(HttpStatusCode.Forbidden, perfilDenegado.StatusCode);

        using var trayectosDenegado = await cliente.GetAsync("/api/trayectos");
        Assert.Equal(HttpStatusCode.Forbidden, trayectosDenegado.StatusCode);
    }

    [Fact]
    public async Task DeniegaOperacionesProtegidasSinAutenticacion()
    {
        await using var aplicacion = CrearAplicacion("Development");
        using var cliente = aplicacion.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/acceso/sesion")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/trayectos")).StatusCode);
    }

    [Fact]
    public async Task DeshabilitaSesionDeDesarrolloEnProduccion()
    {
        await using var aplicacion = CrearAplicacion("Production");
        using var cliente = aplicacion.CreateClient();

        using var sesionProd = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = activoId });
        Assert.Equal(HttpStatusCode.NotFound, sesionProd.StatusCode);

        using var loginHtml = await cliente.GetAsync("/login.html");
        Assert.Equal(HttpStatusCode.OK, loginHtml.StatusCode);
    }

    private AplicacionPruebas CrearAplicacion(string entorno)
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, entorno);
        aplicacion.UseKestrel(0);
        return aplicacion;
    }

    private sealed record RespuestaSesion(string AccessToken);
    private sealed record PerfilSesion(int UsuarioId, string Nombre);

    private sealed class AplicacionPruebas(string cadenaConexion, string entorno) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(entorno).UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
        }
    }
}
