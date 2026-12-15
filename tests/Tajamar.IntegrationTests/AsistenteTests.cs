using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tajamar.Web.Asistente;
using Tajamar.Web.Datos;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class AsistenteTests : IAsyncLifetime
{
    private BaseSqlTemporal baseTemporal = null!;
    private int usuarioId;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();
        var usuario = new UsuarioPrueba { Nombre = "Nombre Reservado", Activo = true };
        db.UsuariosPrueba.Add(usuario);
        await db.SaveChangesAsync();
        usuarioId = usuario.Id;
        db.Eventos.Add(new Evento
        {
            CreadorId = usuarioId,
            Nombre = "Charla de agentes",
            Direccion = "Aula de prueba",
            Web = "https://ejemplo.test/charla",
            FechaHora = DateTimeOffset.UtcNow.AddDays(3)
        });
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task ConsultaLosEventosConSuHerramientaYNoEnviaNombresDePersonas()
    {
        var groq = new GroqSimulado(
            """{"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"c1","type":"function","function":{"name":"buscar_eventos","arguments":"{}"}}]}}]}""",
            """{"choices":[{"message":{"role":"assistant","content":"Hay una charla de agentes."}}]}""");
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, "clave-de-prueba", groq);
        using var cliente = await ClienteConSesionAsync(aplicacion);

        using var respuesta = await cliente.PostAsJsonAsync("/api/asistente", new { Texto = "¿Qué charlas hay?" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var datos = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Hay una charla de agentes.", datos.GetProperty("respuesta").GetString());
        Assert.Equal(2, groq.Cuerpos.Count);
        Assert.Contains("Charla de agentes", groq.Cuerpos[1]);
        Assert.DoesNotContain(groq.Cuerpos, cuerpo => cuerpo.Contains("Nombre Reservado"));
    }

    [Fact]
    public async Task BuscaLasNormasEnLaDocumentacionYSeLasDaAlModelo()
    {
        var groq = new GroqSimulado(
            """{"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"c1","type":"function","function":{"name":"buscar_normas","arguments":"{\"consulta\":\"capitan abandona equipo\"}"}}]}}]}""",
            """{"choices":[{"message":{"role":"assistant","content":"El cargo pasa al miembro más antiguo."}}]}""");
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, "clave-de-prueba", groq);
        using var cliente = await ClienteConSesionAsync(aplicacion);

        using var respuesta = await cliente.PostAsJsonAsync("/api/asistente", new { Texto = "¿Qué pasa si el capitán se va?" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(2, groq.Cuerpos.Count);
        Assert.Contains("buscar_normas", groq.Cuerpos[0]);
        Assert.Contains("Abandonar un equipo", groq.Cuerpos[1]);
    }

    [Fact]
    public async Task OcultaLosDatosPersonalesDeLaPreguntaAntesDeEnviarlosALaIA()
    {
        var groq = new GroqSimulado(
            """{"choices":[{"message":{"role":"assistant","content":"Hay una charla de agentes."}}]}""");
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, "clave-de-prueba", groq);
        using var cliente = await ClienteConSesionAsync(aplicacion);

        using var respuesta = await cliente.PostAsJsonAsync(
            "/api/asistente", new { Texto = "Soy ana@ejemplo.com, mi móvil es 612 345 678. ¿Qué charlas hay?" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var datos = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(datos.GetProperty("datosOcultados").GetBoolean());
        var enviado = Assert.Single(groq.Cuerpos);
        Assert.DoesNotContain("ana@ejemplo.com", enviado);
        Assert.DoesNotContain("612 345 678", enviado);
        Assert.Contains("[correo]", enviado);
    }

    [Fact]
    public async Task PreparaElBorradorDeUnEventoPeroNoLoPublica()
    {
        var groq = new GroqSimulado(
            """{"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"c1","type":"function","function":{"name":"preparar_evento","arguments":"{\"nombre\":\"Taller de Docker\",\"direccion\":\"Aula 3\",\"fecha\":\"2099-03-10\",\"hora\":\"18:00\",\"web\":\"https://ejemplo.test/docker\"}"}}]}}]}""",
            """{"choices":[{"message":{"role":"assistant","content":"Te he preparado el borrador."}}]}""");
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, "clave-de-prueba", groq);
        using var cliente = await ClienteConSesionAsync(aplicacion);

        using var respuesta = await cliente.PostAsJsonAsync("/api/asistente", new { Texto = "Crea el evento Taller de Docker" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var datos = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        var borrador = datos.GetProperty("borrador");
        Assert.Equal("Taller de Docker", borrador.GetProperty("nombre").GetString());
        Assert.Equal("2099-03-10", borrador.GetProperty("fecha").GetString());
        Assert.Equal("18:00", borrador.GetProperty("hora").GetString());
        Assert.Contains("borrador_preparado", groq.Cuerpos[1]);

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(1, await db.Eventos.CountAsync());
    }

    [Fact]
    public async Task NoPreparaElBorradorSiLosDatosNoSonValidos()
    {
        var groq = new GroqSimulado(
            """{"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[{"id":"c1","type":"function","function":{"name":"preparar_evento","arguments":"{\"nombre\":\"Taller\",\"direccion\":\"Aula 3\",\"fecha\":\"2099-03-10\",\"hora\":\"18:00\",\"web\":\"ftp://ejemplo.test\"}"}}]}}]}""",
            """{"choices":[{"message":{"role":"assistant","content":"La web debe empezar por http o https."}}]}""");
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, "clave-de-prueba", groq);
        using var cliente = await ClienteConSesionAsync(aplicacion);

        using var respuesta = await cliente.PostAsJsonAsync("/api/asistente", new { Texto = "Crea un evento" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var datos = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(!datos.TryGetProperty("borrador", out var borrador) || borrador.ValueKind == JsonValueKind.Null);
        Assert.Contains("La web debe empezar por http o https.", groq.Cuerpos[1]);

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(1, await db.Eventos.CountAsync());
    }

    [Fact]
    public async Task SinClaveAvisaYNoLlamaAGroq()
    {
        var groq = new GroqSimulado();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, "", groq);
        using var cliente = await ClienteConSesionAsync(aplicacion);

        using var respuesta = await cliente.PostAsJsonAsync("/api/asistente", new { Texto = "Hola" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        Assert.Empty(groq.Cuerpos);
    }

    private async Task<HttpClient> ClienteConSesionAsync(AplicacionPruebas aplicacion)
    {
        aplicacion.UseKestrel(0);
        var cliente = aplicacion.CreateClient();
        using var respuesta = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = usuarioId });
        respuesta.EnsureSuccessStatusCode();
        var sesion = await respuesta.Content.ReadFromJsonAsync<Sesion>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.AccessToken);
        return cliente;
    }

    private sealed record Sesion(string AccessToken);

    private sealed class GroqSimulado(params string[] respuestas) : HttpMessageHandler
    {
        public List<string> Cuerpos { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var cuerpo = await request.Content!.ReadAsStringAsync(cancellationToken);
            Cuerpos.Add(cuerpo);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(respuestas[Cuerpos.Count - 1], Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class AplicacionPruebas(string cadenaConexion, string clave, GroqSimulado groq)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development")
                .UseSetting("ConnectionStrings:Tajamar", cadenaConexion)
                .UseSetting("Groq:ApiKey", clave);
            builder.ConfigureTestServices(servicios =>
                servicios.AddHttpClient<ClienteGroq>().ConfigurePrimaryHttpMessageHandler(() => groq));
        }
    }
}
