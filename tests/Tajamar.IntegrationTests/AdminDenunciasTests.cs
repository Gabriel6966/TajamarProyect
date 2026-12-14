using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tajamar.Web.Moderacion;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class AdminDenunciasTests : IAsyncLifetime
{
    private const string Ruta = "/api/admin/denuncias";
    private const string EsquemaPruebas = "IdentidadT012Pruebas";
    private const string Csrf = "X-CSRF-TOKEN";
    private const string MensajeDenunciado = "Texto de prueba que contiene <b>marcado literal</b>";
    private const string MensajeAjeno = "Otro texto del historial que no se debe devolver";
    private const string Comentario = "Motivo de prueba distinto del mensaje";
    private BaseSqlTemporal baseTemporal = null!;
    private DatosPrueba datos = null!;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var autor = new UsuarioPrueba { Nombre = "Autor de prueba T012", Activo = true };
        var denunciante = new UsuarioPrueba { Nombre = "Denunciante de prueba T012", Activo = true };
        var admin = new UsuarioPrueba { Nombre = "Moderador de prueba T012", Activo = true };
        var segundoAdmin = new UsuarioPrueba { Nombre = "Otro moderador de prueba T012", Activo = true };
        var inactivo = new UsuarioPrueba { Nombre = "Administrador inactivo T012", Activo = false };
        db.UsuariosPrueba.AddRange(autor, denunciante, admin, segundoAdmin, inactivo);
        await db.SaveChangesAsync();

        var trayecto = new Trayecto
        {
            ConductorId = autor.Id, Salida = DateTimeOffset.UtcNow.AddDays(1), Capacidad = 2, Publicado = true
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();
        var chat = new Conversacion { TrayectoId = trayecto.Id, EscrituraCerrada = true };
        chat.Miembros.Add(new MiembroConversacion { UsuarioId = autor.Id });
        chat.Miembros.Add(new MiembroConversacion { UsuarioId = denunciante.Id });
        db.Conversaciones.Add(chat);
        await db.SaveChangesAsync();

        var denunciado = new Mensaje { ConversacionId = chat.Id, AutorId = autor.Id, Texto = MensajeDenunciado };
        var ajeno = new Mensaje { ConversacionId = chat.Id, AutorId = autor.Id, Texto = MensajeAjeno };
        db.Mensajes.AddRange(denunciado, ajeno);
        await db.SaveChangesAsync();

        var pendiente = new Denuncia
        {
            MensajeId = denunciado.Id, DenuncianteId = denunciante.Id, Estado = EstadoDenuncia.Pendiente,
            CreadaEn = DateTimeOffset.UtcNow, Categoria = CategoriaDenuncia.Otro, Comentario = Comentario
        };
        var resuelta = CrearDenuncia(ajeno.Id, denunciante.Id, EstadoDenuncia.Resuelta);
        var otraPendiente = CrearDenuncia(ajeno.Id, denunciante.Id);
        db.Denuncias.AddRange(pendiente, resuelta, otraPendiente);
        await db.SaveChangesAsync();
        datos = new DatosPrueba(admin.Id, segundoAdmin.Id, inactivo.Id, autor.Id, denunciante.Id, chat.Id,
            denunciado.Id, pendiente.Id, resuelta.Id, otraPendiente.Id);
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(null, true, HttpStatusCode.Unauthorized)]
    [InlineData("Alumno", true, HttpStatusCode.Forbidden)]
    [InlineData("Profesor", true, HttpStatusCode.Forbidden)]
    [InlineData("RolSinConfirmar", true, HttpStatusCode.Forbidden)]
    [InlineData("Administrador", false, HttpStatusCode.Forbidden)]
    public async Task RechazaLaConsultaYLaResolucionSinUnAdministradorActivo(string? rol, bool activo,
        HttpStatusCode esperado)
    {
        await using var aplicacion = CrearAplicacion(rol, activo ? datos.AdminId : datos.InactivoId);
        using var cliente = CrearCliente(aplicacion);
        cliente.DefaultRequestHeaders.Add("X-Rol", "Administrador");
        var token = await ObtenerCsrfAsync(cliente);

        using var cola = await cliente.GetAsync(Ruta + "?rol=Administrador");
        using var detalle = await cliente.GetAsync($"{Ruta}/{datos.PendienteId}");
        using var resolucion = await ResolverAsync(cliente, datos.PendienteId, token,
            JsonContent.Create(new { rol = "Administrador", administradorId = datos.AdminId }));
        foreach (var respuesta in new[] { cola, detalle, resolucion })
        {
            Assert.Equal(esperado, respuesta.StatusCode);
            Assert.Empty(await respuesta.Content.ReadAsStringAsync());
        }

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoDenuncia.Pendiente, (await db.Denuncias.FindAsync(datos.PendienteId))?.Estado);
    }

    [Fact]
    public async Task PaginaSoloPendientesYElDetalleExponeSoloElMensajeDenunciado()
    {
        await using var db = baseTemporal.AbrirContexto();
        var mensajes = Enumerable.Range(1, 21).Select(i => new Mensaje
        {
            ConversacionId = datos.ChatId, AutorId = datos.AutorId, Texto = $"Mensaje de cola {i}"
        }).ToArray();
        db.Mensajes.AddRange(mensajes);
        await db.SaveChangesAsync();
        var filas = mensajes.Select(m => CrearDenuncia(m.Id, datos.DenuncianteId)).ToArray();
        db.Denuncias.AddRange(filas);
        await db.SaveChangesAsync();
        var avisosEsperados = filas.Select(f => f.Id).Append(datos.PendienteId).Append(datos.OtraPendienteId)
            .Order().ToArray();

        await using var aplicacion = CrearAplicacion("Administrador", datos.AdminId);
        using var cliente = CrearCliente(aplicacion);
        using var primera = await cliente.GetAsync(Ruta);
        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.True(primera.Headers.CacheControl?.NoStore == true);
        var pagina = await primera.Content.ReadFromJsonAsync<JsonElement>();
        var denuncias = pagina.GetProperty("denuncias").EnumerateArray().ToArray();
        Assert.Equal(avisosEsperados[..20], denuncias.Select(d => d.GetProperty("id").GetInt32()));
        Assert.All(denuncias, d =>
        {
            Assert.Equal("Pendiente", d.GetProperty("estado").GetString());
            Assert.Equal(new[] { "categoria", "creadaEn", "estado", "id" }, NombresPropiedades(d));
        });
        var cursor = pagina.GetProperty("siguienteCursorId").GetInt32();
        Assert.Equal(avisosEsperados[19], cursor);
        var siguiente = await cliente.GetFromJsonAsync<JsonElement>($"{Ruta}?despuesDeId={cursor}");
        Assert.Equal(avisosEsperados[20..],
            siguiente.GetProperty("denuncias").EnumerateArray().Select(d => d.GetProperty("id").GetInt32()));
        Assert.Equal(JsonValueKind.Null, siguiente.GetProperty("siguienteCursorId").ValueKind);

        using var cursorNoValido = await cliente.GetAsync(Ruta + "?despuesDeId=0");
        Assert.Equal(HttpStatusCode.BadRequest, cursorNoValido.StatusCode);
        using var respuesta = await cliente.GetAsync($"{Ruta}/{datos.PendienteId}");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(respuesta.Headers.CacheControl?.NoStore == true);
        var detalle = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "categoria", "comentario", "creadaEn", "estado", "id", "mensaje" },
            NombresPropiedades(detalle));
        Assert.Equal("otro", detalle.GetProperty("categoria").GetString());
        Assert.Equal(Comentario, detalle.GetProperty("comentario").GetString());
        var mensaje = detalle.GetProperty("mensaje");
        Assert.Equal(new[] { "enviadoEn", "id", "texto" }, NombresPropiedades(mensaje));
        Assert.Equal(datos.MensajeId, mensaje.GetProperty("id").GetInt32());
        Assert.Equal(MensajeDenunciado, mensaje.GetProperty("texto").GetString());
        Assert.DoesNotContain(MensajeAjeno, detalle.GetRawText(), StringComparison.Ordinal);

        using var chatAjeno = await cliente.GetAsync($"/api/conversaciones/{datos.ChatId}");
        Assert.Equal(HttpStatusCode.NotFound, chatAjeno.StatusCode);
        var previa = await cliente.GetFromJsonAsync<JsonElement>($"{Ruta}/{datos.ResueltaId}");
        Assert.Equal("Resuelta", previa.GetProperty("estado").GetString());
        using var inexistente = await cliente.GetAsync($"{Ruta}/{int.MaxValue}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact]
    public async Task ResuelveUnaVezConCsrfYDosAdministradoresYConservaElHistorial()
    {
        using var auditoria = new CapturaAuditoria();
        await using var primeraAplicacion = CrearAplicacion("Administrador", datos.AdminId, auditoria);
        await using var segundaAplicacion = CrearAplicacion("Administrador", datos.SegundoAdminId, auditoria);
        using var primero = CrearCliente(primeraAplicacion);
        using var segundo = CrearCliente(segundaAplicacion);
        var tokenPrimero = await ObtenerCsrfAsync(primero);
        var tokenSegundo = await ObtenerCsrfAsync(segundo);

        using var sinCsrf = await ResolverAsync(primero, datos.PendienteId, null);
        using var csrfAjeno = await ResolverAsync(primero, datos.PendienteId, tokenSegundo);
        Assert.Equal(HttpStatusCode.BadRequest, sinCsrf.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, csrfAjeno.StatusCode);
        Assert.Empty(auditoria.Entradas);
        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoDenuncia.Pendiente,
            await db.Denuncias.Where(d => d.Id == datos.PendienteId).Select(d => d.Estado).SingleAsync());

        var respuestas = await Task.WhenAll(ResolverAsync(primero, datos.PendienteId, tokenPrimero),
            ResolverAsync(segundo, datos.PendienteId, tokenSegundo));
        foreach (var respuesta in respuestas)
        {
            using (respuesta)
            {
                Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
                Assert.True(respuesta.Headers.CacheControl?.NoStore == true);
                var resultado = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(datos.PendienteId, resultado.GetProperty("id").GetInt32());
                Assert.Equal("Resuelta", resultado.GetProperty("estado").GetString());
                Assert.Equal(new[] { "estado", "id" }, NombresPropiedades(resultado));
            }
        }

        using var repetida = await ResolverAsync(primero, datos.PendienteId, tokenPrimero);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        using var inexistente = await ResolverAsync(segundo, int.MaxValue, tokenSegundo);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        var recargada = await segundo.GetFromJsonAsync<JsonElement>($"{Ruta}/{datos.PendienteId}");
        Assert.Equal("Resuelta", recargada.GetProperty("estado").GetString());
        var cola = await segundo.GetFromJsonAsync<JsonElement>(Ruta);
        var pendiente = Assert.Single(cola.GetProperty("denuncias").EnumerateArray());
        Assert.Equal(datos.OtraPendienteId, pendiente.GetProperty("id").GetInt32());

        var guardada = await db.Denuncias.SingleAsync(d => d.Id == datos.PendienteId);
        Assert.Equal(EstadoDenuncia.Resuelta, guardada.Estado);
        Assert.Equal(datos.MensajeId, guardada.MensajeId);
        Assert.Equal(datos.DenuncianteId, guardada.DenuncianteId);
        Assert.Equal(Comentario, guardada.Comentario);
        Assert.Equal(2, await db.Mensajes.CountAsync());
        Assert.True(await db.Conversaciones.Where(c => c.Id == datos.ChatId).Select(c => c.EscrituraCerrada).SingleAsync());

        var registro = Assert.Single(auditoria.Entradas);
        Assert.Equal(datos.PendienteId, registro.DenunciaId);
        Assert.Contains(registro.AdministradorId, new[] { datos.AdminId, datos.SegundoAdminId });
        Assert.Equal(TimeSpan.Zero, registro.ResueltaEnUtc.Offset);
        Assert.DoesNotContain(MensajeDenunciado, registro.Mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain(Comentario, registro.Mensaje, StringComparison.Ordinal);
    }

    private static Denuncia CrearDenuncia(int mensajeId, int denuncianteId,
        EstadoDenuncia estado = EstadoDenuncia.Pendiente) => new()
    {
        MensajeId = mensajeId, DenuncianteId = denuncianteId, Categoria = CategoriaDenuncia.Spam,
        CreadaEn = DateTimeOffset.UtcNow, Estado = estado
    };

    private AplicacionPruebas CrearAplicacion(string? rol, int usuarioId, CapturaAuditoria? auditoria = null)
    {
        ClaimsPrincipal? principal = rol is null ? null : new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, usuarioId.ToString(CultureInfo.InvariantCulture)),
                new Claim(ClaimTypes.Role, rol)], EsquemaPruebas));
        return new AplicacionPruebas(baseTemporal.CadenaConexion, new IdentidadPruebas(principal), auditoria);
    }

    private static HttpClient CrearCliente(AplicacionPruebas aplicacion) =>
        aplicacion.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });

    private static async Task<string> ObtenerCsrfAsync(HttpClient cliente) =>
        (await cliente.GetFromJsonAsync<RespuestaCsrf>("/api/acceso/csrf"))!.Token;

    private static async Task<HttpResponseMessage> ResolverAsync(HttpClient cliente, int denunciaId, string? token,
        HttpContent? cuerpo = null)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Put, $"{Ruta}/{denunciaId}/resolucion") { Content = cuerpo };
        if (token is not null)
        {
            peticion.Headers.Add(Csrf, token);
        }
        return await cliente.SendAsync(peticion);
    }

    private static string[] NombresPropiedades(JsonElement documento) =>
        documento.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();

    private sealed record RespuestaCsrf(string Token);
    private sealed record IdentidadPruebas(ClaimsPrincipal? Principal);
    private sealed record DatosPrueba(int AdminId, int SegundoAdminId, int InactivoId, int AutorId,
        int DenuncianteId, int ChatId, int MensajeId, int PendienteId, int ResueltaId, int OtraPendienteId);

    private sealed class AplicacionPruebas(string conexion, IdentidadPruebas identidad, CapturaAuditoria? auditoria)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production").UseSetting("ConnectionStrings:Tajamar", conexion)
                .UseSetting("AccesoTajamar:UrlBase", "https://apicharlasalumnostajamartesting2026.azurewebsites.net");
            builder.ConfigureTestServices(servicios =>
            {
                servicios.AddSingleton(identidad);
                servicios.AddAuthentication(EsquemaPruebas)
                    .AddScheme<AuthenticationSchemeOptions, AutenticacionPruebas>(EsquemaPruebas, _ => { });
                servicios.ConfigureAll<HttpClientFactoryOptions>(opciones =>
                    opciones.HttpMessageHandlerBuilderActions.Add(cliente => cliente.PrimaryHandler = new SinRed()));
                if (auditoria is not null)
                {
                    servicios.AddLogging(opciones => opciones.AddProvider(auditoria));
                }
            });
        }
    }

    private sealed class AutenticacionPruebas(IOptionsMonitor<AuthenticationSchemeOptions> opciones,
        ILoggerFactory registro, UrlEncoder encoder, IdentidadPruebas identidad)
        : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, registro, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(identidad.Principal is { } principal
                ? AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name))
                : AuthenticateResult.NoResult());
    }

    private sealed class SinRed : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("La prueba de administración no realiza peticiones externas.");
    }

    private sealed record EntradaAuditoria(int DenunciaId, int AdministradorId, DateTimeOffset ResueltaEnUtc, string Mensaje);

    private sealed class CapturaAuditoria : ILoggerProvider
    {
        public ConcurrentQueue<EntradaAuditoria> Entradas { get; } = new();

        public ILogger CreateLogger(string categoryName) => new RegistroAuditoria(Entradas);

        public void Dispose() { }

        private sealed class RegistroAuditoria(ConcurrentQueue<EntradaAuditoria> entradas) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Information;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (eventId.Name != "DenunciaResuelta")
                {
                    return;
                }
                var campos = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(state)
                    .ToDictionary(c => c.Key, c => c.Value);
                entradas.Enqueue(new EntradaAuditoria(Assert.IsType<int>(campos["DenunciaId"]),
                    Assert.IsType<int>(campos["AdministradorId"]), Assert.IsType<DateTimeOffset>(campos["ResueltaEnUtc"]),
                    formatter(state, exception)));
            }
        }
    }
}
