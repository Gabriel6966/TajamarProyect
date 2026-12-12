using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Eventos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class EventosTests : IAsyncLifetime
{
    private BaseSqlTemporal baseTemporal = null!;
    private int creadorId;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var creador = new UsuarioPrueba { Nombre = "Creadora de eventos", Activo = true };
        db.UsuariosPrueba.Add(creador);
        await db.SaveChangesAsync();
        creadorId = creador.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(false, "https://ejemplo.test/evento")]
    [InlineData(true, null)]
    public async Task GuardaEventoConWebYHackatonSinWeb(bool esHackaton, string? web)
    {
        var fecha = new DateTimeOffset(2027, 1, 15, 18, 0, 0, TimeSpan.FromHours(1));
        await using (var db = baseTemporal.AbrirContexto())
        {
            db.Eventos.Add(Nuevo(esHackaton, web, fecha));
            await db.SaveChangesAsync();
        }

        await using var lectura = baseTemporal.AbrirContexto();
        var guardado = await lectura.Eventos.SingleAsync();
        Assert.Equal(fecha, guardado.FechaHora);
        Assert.Equal(web, guardado.Web);
        Assert.False(guardado.Cancelado);
        Assert.False(guardado.Finalizado);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RechazaEventoSinWeb(string? web)
    {
        await using var db = baseTemporal.AbrirContexto();
        db.Eventos.Add(Nuevo(false, web, DateTimeOffset.UtcNow.AddDays(1)));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task RechazaEventoDeUnCreadorInexistente()
    {
        await using var db = baseTemporal.AbrirContexto();
        var evento = Nuevo(true, null, DateTimeOffset.UtcNow.AddDays(1));
        evento.CreadorId = creadorId + 1000;
        db.Eventos.Add(evento);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task PublicaListaYConsultaUnEvento()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);

        using var respuesta = await cliente.PostAsJsonAsync("/api/eventos", Peticion("2027-03-10T18:00:00+01:00"));

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var creado = await respuesta.Content.ReadFromJsonAsync<Creado>();
        Assert.NotNull(creado);
        Assert.False(creado.PosibleDuplicado);
        Assert.Equal(creadorId, creado.Evento.CreadorId);

        var lista = await cliente.GetFromJsonAsync<EventoLeido[]>(
            "/api/eventos?desde=2027-03-01T00:00:00Z&hasta=2027-04-01T00:00:00Z");
        Assert.Equal(creado.Evento.Id, Assert.Single(lista!).Id);
        Assert.Empty((await cliente.GetFromJsonAsync<EventoLeido[]>("/api/eventos?desde=2027-04-01T00:00:00Z"))!);

        var detalle = await cliente.GetFromJsonAsync<EventoLeido>($"/api/eventos/{creado.Evento.Id}");
        Assert.Equal("Charla de prueba", detalle!.Nombre);
        using var inexistente = await cliente.GetAsync($"/api/eventos/{creado.Evento.Id + 1000}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact]
    public async Task AvisaDeDuplicadoSegunElDiaDeMadridYPermitePublicar()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);

        Assert.False(await PublicarAsync(cliente, "2027-01-15T10:00:00+01:00"));
        // 22:30 UTC sigue siendo día 15 en Madrid; 23:30 UTC ya es día 16.
        Assert.True(await PublicarAsync(cliente, "2027-01-15T22:30:00Z"));
        Assert.False(await PublicarAsync(cliente, "2027-01-15T23:30:00Z"));

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(3, await db.Eventos.CountAsync());
    }

    [Fact]
    public async Task RechazaDatosInvalidosSinGuardarEventos()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = await ClienteConSesionAsync(aplicacion);
        var valida = Peticion("2027-03-10T18:00:00+01:00");
        var invalidas = new[]
        {
            valida with { Nombre = "  " },
            valida with { Direccion = new string('x', 301) },
            valida with { FechaHora = null },
            valida with { Web = null },
            valida with { Web = "javascript:alert(1)" },
            valida with { Latitud = 40.4m }
        };

        foreach (var invalida in invalidas)
        {
            using var respuesta = await cliente.PostAsJsonAsync("/api/eventos", invalida);
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }

        await using var db = baseTemporal.AbrirContexto();
        Assert.Empty(await db.Eventos.ToListAsync());
    }

    [Fact]
    public async Task ExigeSesion()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();

        using var respuesta = await cliente.GetAsync("/api/eventos");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    private AplicacionPruebas CrearAplicacion()
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        aplicacion.UseKestrel(0);
        return aplicacion;
    }

    private async Task<HttpClient> ClienteConSesionAsync(AplicacionPruebas aplicacion)
    {
        var cliente = aplicacion.CreateClient();
        using var respuesta = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = creadorId });
        respuesta.EnsureSuccessStatusCode();
        var sesion = await respuesta.Content.ReadFromJsonAsync<Sesion>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion!.AccessToken);
        return cliente;
    }

    private static PeticionEvento Peticion(string fecha) => new(
        "Charla de prueba", "Dirección de prueba", DateTimeOffset.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture),
        "https://ejemplo.test/charla", false, null, null);

    private static async Task<bool> PublicarAsync(HttpClient cliente, string fecha)
    {
        using var respuesta = await cliente.PostAsJsonAsync("/api/eventos", Peticion(fecha));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<Creado>())!.PosibleDuplicado;
    }

    private sealed record Sesion(string AccessToken);

    private sealed record PeticionEvento(
        string? Nombre, string? Direccion, DateTimeOffset? FechaHora, string? Web,
        bool EsHackaton, decimal? Latitud, decimal? Longitud);

    private sealed record EventoLeido(int Id, int CreadorId, string Nombre);

    private sealed record Creado(EventoLeido Evento, bool PosibleDuplicado);

    private sealed class AplicacionPruebas(string cadenaConexion) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development").UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
        }
    }

    private Evento Nuevo(bool esHackaton, string? web, DateTimeOffset fecha) => new()
    {
        CreadorId = creadorId,
        Nombre = "Charla de prueba",
        Direccion = "Dirección de prueba",
        FechaHora = fecha,
        Web = web,
        EsHackaton = esHackaton
    };
}
