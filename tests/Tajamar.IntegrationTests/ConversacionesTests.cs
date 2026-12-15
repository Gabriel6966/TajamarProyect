using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class ConversacionesTests : IAsyncLifetime
{
    private const int LongitudMaximaMensaje = 1000;
    private BaseSqlTemporal baseTemporal = null!;
    private int conductorId;
    private int viajeroId;
    private int terceroId;
    private int conversacionId;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var conductor = new UsuarioPrueba { Nombre = "Conductor chat", Activo = true };
        var viajero = new UsuarioPrueba { Nombre = "Viajero chat", Activo = true };
        var tercero = new UsuarioPrueba { Nombre = "Tercero chat", Activo = true };
        db.UsuariosPrueba.AddRange(conductor, viajero, tercero);
        await db.SaveChangesAsync();

        conductorId = conductor.Id;
        viajeroId = viajero.Id;
        terceroId = tercero.Id;

        var trayecto = new Trayecto
        {
            ConductorId = conductorId,
            Capacidad = 2,
            Publicado = true,
            Salida = DateTimeOffset.UtcNow.AddDays(1)
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();

        var solicitud = new Solicitud
        {
            TrayectoId = trayecto.Id,
            ViajeroId = viajeroId,
            Estado = EstadoSolicitud.Pendiente
        };
        db.Solicitudes.Add(solicitud);
        await db.SaveChangesAsync();

        var conversacion = new Conversacion
        {
            SolicitudId = solicitud.Id
        };
        conversacion.Miembros.Add(new MiembroConversacion { UsuarioId = conductorId });
        conversacion.Miembros.Add(new MiembroConversacion { UsuarioId = viajeroId });
        db.Conversaciones.Add(conversacion);
        await db.SaveChangesAsync();

        conversacionId = conversacion.Id;
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task RechazaMensajesVaciosODemasiadoLargosSinPersistirlos()
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, viajeroId);

        var rutaMensajes = $"/api/conversaciones/{conversacionId}/mensajes";

        using var vacio = await cliente.PostAsJsonAsync(rutaMensajes, new { Texto = "   " });
        Assert.Equal(HttpStatusCode.BadRequest, vacio.StatusCode);

        var demasiadoLargo = new string('a', LongitudMaximaMensaje + 1);
        using var excedido = await cliente.PostAsJsonAsync(rutaMensajes, new { Texto = demasiadoLargo });
        Assert.Equal(HttpStatusCode.BadRequest, excedido.StatusCode);

        var limiteExacto = new string('b', LongitudMaximaMensaje);
        using var valido = await cliente.PostAsJsonAsync(rutaMensajes, new { Texto = $"  {limiteExacto}  " });
        Assert.Equal(HttpStatusCode.Created, valido.StatusCode);

        await using var db = baseTemporal.AbrirContexto();
        var guardado = await db.Mensajes.SingleAsync(m => m.ConversacionId == conversacionId);
        Assert.Equal(limiteExacto, guardado.Texto);
    }

    [Fact]
    public async Task PaginaElHistorialEnOrdenAscendenteYOcultaConversacionATerceros()
    {
        await using (var db = baseTemporal.AbrirContexto())
        {
            for (var i = 1; i <= 5; i++)
            {
                db.Mensajes.Add(new Mensaje
                {
                    ConversacionId = conversacionId,
                    AutorId = i % 2 == 0 ? conductorId : viajeroId,
                    Texto = $"Mensaje {i}"
                });
            }
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var participante = aplicacion.CreateClient();
        await IniciarSesionAsync(participante, viajeroId);

        var primeraPagina = Assert.IsType<RespuestaConversacionPaginada>(
            await participante.GetFromJsonAsync<RespuestaConversacionPaginada>(
                $"/api/conversaciones/{conversacionId}?limite=2"));
        Assert.True(primeraPagina.HayMasAnteriores);
        Assert.Equal(new[] { "Mensaje 4", "Mensaje 5" }, primeraPagina.Mensajes.Select(m => m.Texto));
        Assert.Equal(primeraPagina.Mensajes[0].Id, primeraPagina.SiguienteCursorId);
        Assert.Contains("Trayecto #", primeraPagina.Etiqueta);
        Assert.Contains("Conductor chat", primeraPagina.Etiqueta);
        Assert.Equal("Conductor chat", primeraPagina.Autores?[conductorId]);
        Assert.Equal("Viajero chat", primeraPagina.Autores?[viajeroId]);

        var segundaPagina = Assert.IsType<RespuestaConversacionPaginada>(
            await participante.GetFromJsonAsync<RespuestaConversacionPaginada>(
                $"/api/conversaciones/{conversacionId}?antesDeId={primeraPagina.SiguienteCursorId}&limite=2"));
        Assert.True(segundaPagina.HayMasAnteriores);
        Assert.Equal(new[] { "Mensaje 2", "Mensaje 3" }, segundaPagina.Mensajes.Select(m => m.Texto));
        Assert.Equal(segundaPagina.Mensajes[0].Id, segundaPagina.SiguienteCursorId);

        var ultimaPagina = Assert.IsType<RespuestaConversacionPaginada>(
            await participante.GetFromJsonAsync<RespuestaConversacionPaginada>(
                $"/api/conversaciones/{conversacionId}?antesDeId={segundaPagina.SiguienteCursorId}&limite=2"));
        Assert.False(ultimaPagina.HayMasAnteriores);
        Assert.Null(ultimaPagina.SiguienteCursorId);
        Assert.Equal(new[] { "Mensaje 1" }, ultimaPagina.Mensajes.Select(m => m.Texto));

        using var tercero = aplicacion.CreateClient();
        await IniciarSesionAsync(tercero, terceroId);
        using var lecturaAjena = await tercero.GetAsync($"/api/conversaciones/{conversacionId}?limite=2");
        Assert.Equal(HttpStatusCode.NotFound, lecturaAjena.StatusCode);
    }

    [Theory]
    [InlineData("limite=0")]
    [InlineData("limite=101")]
    [InlineData("antesDeId=0")]
    public async Task RechazaParametrosDePaginacionInvalidos(string consulta)
    {
        await using var aplicacion = CrearAplicacion();
        using var cliente = aplicacion.CreateClient();
        await IniciarSesionAsync(cliente, conductorId);

        using var respuesta = await cliente.GetAsync($"/api/conversaciones/{conversacionId}?{consulta}");
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    private AplicacionPruebas CrearAplicacion()
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        aplicacion.UseKestrel(0);
        return aplicacion;
    }

    private static async Task IniciarSesionAsync(HttpClient cliente, int usuarioId)
    {
        using var respuesta = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { UsuarioId = usuarioId });
        respuesta.EnsureSuccessStatusCode();
        var sesion = Assert.IsType<RespuestaSesion>(await respuesta.Content.ReadFromJsonAsync<RespuestaSesion>());
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion.AccessToken);
    }

    private sealed record RespuestaSesion(string AccessToken);

    private sealed record RespuestaConversacionPaginada(
        int Id,
        int? SolicitudId,
        int? TrayectoId,
        string? Etiqueta,
        Dictionary<int, string>? Autores,
        bool EscrituraCerrada,
        bool HayMasAnteriores,
        int? SiguienteCursorId,
        IReadOnlyList<RespuestaMensaje> Mensajes);

    private sealed record RespuestaMensaje(int Id, int AutorId, string Texto, DateTimeOffset EnviadoEn);

    private sealed class AplicacionPruebas(string cadenaConexion) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development").UseSetting("ConnectionStrings:Tajamar", cadenaConexion);
        }
    }
}
