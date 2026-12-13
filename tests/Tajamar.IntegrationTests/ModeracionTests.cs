using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Tajamar.Web.Moderacion;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed class ModeracionTests : IAsyncLifetime
{
    private const string UrlProveedor = "https://apicharlasalumnostajamartesting2026.azurewebsites.net";
    private const string RutaDenuncias = "/api/denuncias";
    private const string CabeceraCsrf = "X-CSRF-TOKEN";
    private const string CuentaDenunciante = "participante-t010";
    private const string CuentaAutora = "autor-t010";
    private const string CuentaOtroMiembro = "otro-miembro-t010";
    private const string TextoAjeno = "Mensaje de prueba visible en el grupo";
    private const int IdExternoDenunciante = 1010;
    private const int IdExternoAutora = 1011;
    private const int IdExternoOtroMiembro = 1012;

    private BaseSqlTemporal baseTemporal = null!;
    private DatosPrueba datos = null!;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();

        var denunciante = new UsuarioPrueba { Nombre = CuentaDenunciante, Activo = true, IdUsuarioTajamar = IdExternoDenunciante };
        var autora = new UsuarioPrueba { Nombre = CuentaAutora, Activo = true, IdUsuarioTajamar = IdExternoAutora };
        var otro = new UsuarioPrueba { Nombre = CuentaOtroMiembro, Activo = true, IdUsuarioTajamar = IdExternoOtroMiembro };
        db.UsuariosPrueba.AddRange(denunciante, autora, otro);
        await db.SaveChangesAsync();

        var trayecto = new Trayecto
        {
            ConductorId = autora.Id, Capacidad = 2, Publicado = true, Salida = DateTimeOffset.UtcNow.AddDays(-1)
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();

        var solicitud = new Solicitud { TrayectoId = trayecto.Id, ViajeroId = denunciante.Id, Estado = EstadoSolicitud.Cancelada };
        var grupo = new Conversacion { TrayectoId = trayecto.Id };
        grupo.Miembros.Add(new MiembroConversacion { UsuarioId = denunciante.Id });
        grupo.Miembros.Add(new MiembroConversacion { UsuarioId = autora.Id });
        grupo.Miembros.Add(new MiembroConversacion { UsuarioId = otro.Id });
        var privado = new Conversacion { Solicitud = solicitud, EscrituraCerrada = true };
        privado.Miembros.Add(new MiembroConversacion { UsuarioId = denunciante.Id });
        privado.Miembros.Add(new MiembroConversacion { UsuarioId = autora.Id });
        db.Conversaciones.AddRange(grupo, privado);
        await db.SaveChangesAsync();

        var ajeno = new Mensaje { ConversacionId = grupo.Id, AutorId = autora.Id, Texto = TextoAjeno };
        var segundoAjeno = new Mensaje { ConversacionId = grupo.Id, AutorId = autora.Id, Texto = "Otro mensaje de la autora" };
        var propio = new Mensaje { ConversacionId = grupo.Id, AutorId = denunciante.Id, Texto = "Mensaje propio de prueba" };
        var historial = new Mensaje { ConversacionId = privado.Id, AutorId = autora.Id, Texto = "Mensaje del privado cerrado" };
        db.Mensajes.AddRange(ajeno, segundoAjeno, propio, historial);
        await db.SaveChangesAsync();
        datos = new DatosPrueba(denunciante.Id, autora.Id, otro.Id, grupo.Id, privado.Id,
            ajeno.Id, segundoAjeno.Id, propio.Id, historial.Id);
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(false, "spam", CategoriaDenuncia.Spam)]
    [InlineData(true, "acoso-o-insultos", CategoriaDenuncia.AcosoOInsultos)]
    public async Task DenunciaUnMensajeAjenoDelHistorialAutorizadoYConfirmaSoloIdYEstado(
        bool soloLectura, string categoria, CategoriaDenuncia categoriaEsperada)
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        using var autora = CrearCliente(aplicacion);
        await EntrarAsync(cliente, CuentaDenunciante);
        await EntrarAsync(autora, CuentaAutora);

        var conversacion = soloLectura ? datos.PrivadoId : datos.GrupoId;
        var mensaje = soloLectura ? datos.HistorialId : datos.AjenoId;
        var ruta = $"/api/conversaciones/{conversacion}";
        var historialOriginal = await autora.GetStringAsync(ruta);
        using var historial = JsonDocument.Parse(historialOriginal);
        Assert.Equal(soloLectura, historial.RootElement.GetProperty("escrituraCerrada").GetBoolean());
        var csrf = await ObtenerCsrfAsync(cliente);
        using var respuesta = await DenunciarAsync(cliente, mensaje, csrf, categoria, denuncianteId: datos.AutoraId);

        var id = await VerificarAcuseAsync(respuesta);
        var alta = Assert.Single(await LeerDenunciasAsync());
        Assert.Equal(id, alta.Id);
        Assert.Equal(EstadoDenuncia.Pendiente, alta.Estado);
        Assert.Equal(mensaje, alta.MensajeId);
        Assert.Equal(datos.DenuncianteId, alta.DenuncianteId);
        Assert.Equal(categoriaEsperada, alta.Categoria);
        Assert.Null(alta.Comentario);
        Assert.Equal(TimeSpan.Zero, alta.CreadaEn.Offset);
        Assert.Equal(historialOriginal, await autora.GetStringAsync(ruta));
        using var accesoAutor = await autora.GetAsync(RutaDenuncias);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, accesoAutor.StatusCode);
    }

    [Fact]
    public async Task RechazaMensajePropioYNoDistingueUnoInexistenteDelHistorialAjeno()
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        using var otro = CrearCliente(aplicacion);
        await EntrarAsync(cliente, CuentaDenunciante);
        await EntrarAsync(otro, CuentaOtroMiembro);

        using var propio = await DenunciarAsync(cliente, datos.PropioId, await ObtenerCsrfAsync(cliente));
        Assert.Equal(HttpStatusCode.Forbidden, propio.StatusCode);
        var csrf = await ObtenerCsrfAsync(otro);
        using var ajeno = await DenunciarAsync(otro, datos.HistorialId, csrf);
        using var inexistente = await DenunciarAsync(otro, int.MaxValue, csrf);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal(await inexistente.Content.ReadAsStringAsync(), await ajeno.Content.ReadAsStringAsync());
        Assert.Empty(await LeerDenunciasAsync());
    }

    [Fact]
    public async Task ExigeSesionActivaYCortaElAltaAlRevocarla()
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        using var anon = CrearCliente(aplicacion);
        using var sinSesion = await DenunciarAsync(anon, datos.AjenoId, null);
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);

        await EntrarAsync(cliente, CuentaDenunciante);
        var csrf = await ObtenerCsrfAsync(cliente);
        var servidor = typeof(Program).Assembly;
        var desactivar = servidor.GetType("Tajamar.Web.Acceso.AccesoReal", throwOnError: true)!
            .GetMethod("DesactivarUsuarioAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        var tipoConexiones = servidor.GetType("Tajamar.Web.Acceso.ConexionesAcceso", throwOnError: true)!;
        await using var ambito = aplicacion.Services.CreateAsyncScope();
        await using var db = baseTemporal.AbrirContexto();
        var resultado = (Task<bool>)desactivar.Invoke(null,
            [db, ambito.ServiceProvider.GetRequiredService(tipoConexiones), datos.DenuncianteId, null, CancellationToken.None])!;
        Assert.True(await resultado);

        using var revocada = await DenunciarAsync(cliente, datos.AjenoId, csrf);
        Assert.Equal(HttpStatusCode.Unauthorized, revocada.StatusCode);
        Assert.Empty(await LeerDenunciasAsync());
    }

    [Fact]
    public async Task RechazaCookieSinCsrfValido()
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        await EntrarAsync(cliente, CuentaDenunciante);

        using var ausente = await DenunciarAsync(cliente, datos.AjenoId, null);
        using var invalido = await DenunciarAsync(cliente, datos.AjenoId, "csrf-invalido-de-prueba");
        Assert.Equal(HttpStatusCode.BadRequest, ausente.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        Assert.Empty(await LeerDenunciasAsync());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("perfil", null)]
    [InlineData("otro", null)]
    [InlineData("otro", "     ")]
    [InlineData("otro", "  123456789  ")]
    [InlineData("spam", "Texto que no debe guardarse")]
    public async Task RechazaCategoriaOComentarioInvalido(string? categoria, string? comentario)
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        await EntrarAsync(cliente, CuentaDenunciante);

        using var respuesta = await DenunciarAsync(cliente, datos.AjenoId, await ObtenerCsrfAsync(cliente), categoria, comentario);
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Empty(await LeerDenunciasAsync());
    }

    [Fact]
    public async Task RecortaElComentarioDeOtroYAplicaLosLimitesDeLongitud()
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        await EntrarAsync(cliente, CuentaDenunciante);
        var csrf = await ObtenerCsrfAsync(cliente);

        var maximo = new string('a', 500);
        using var demasiadoLargo = await DenunciarAsync(cliente, datos.AjenoId, csrf, "otro", maximo + "a");
        Assert.Equal(HttpStatusCode.BadRequest, demasiadoLargo.StatusCode);
        using var minimo = await DenunciarAsync(cliente, datos.AjenoId, csrf, "otro", "   1234567890  ");
        using var limite = await DenunciarAsync(cliente, datos.SegundoAjenoId, csrf, "otro", $"  {maximo}  ");
        await VerificarAcuseAsync(minimo);
        await VerificarAcuseAsync(limite);
        var denuncias = await LeerDenunciasAsync();
        Assert.Equal(2, denuncias.Length);
        Assert.All(denuncias, alta => Assert.Equal(CategoriaDenuncia.Otro, alta.Categoria));
        Assert.Contains(denuncias, alta => alta.Comentario == "1234567890");
        Assert.Contains(denuncias, alta => alta.Comentario == maximo);
    }

    [Fact]
    public async Task DistingueEnviosSimultaneosDelMismoMensajeYPermiteOtrosMensajesYDenunciantes()
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        using var segundaSesion = CrearCliente(aplicacion);
        using var otro = CrearCliente(aplicacion);
        await EntrarAsync(cliente, CuentaDenunciante);
        await EntrarAsync(segundaSesion, CuentaDenunciante);
        await EntrarAsync(otro, CuentaOtroMiembro);
        var csrf = await ObtenerCsrfAsync(cliente);
        var csrfSegundaSesion = await ObtenerCsrfAsync(segundaSesion);

        var respuestas = await Task.WhenAll(DenunciarAsync(cliente, datos.AjenoId, csrf),
            DenunciarAsync(segundaSesion, datos.AjenoId, csrfSegundaSesion));
        using var creada = Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.Created);
        using var duplicada = Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.Conflict);
        var id = await VerificarAcuseAsync(creada);
        var conflicto = await duplicada.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Ya has denunciado este mensaje", conflicto.GetProperty("mensaje").GetString());
        var guardada = Assert.Single(await LeerDenunciasAsync());
        Assert.Equal(id, guardada.Id);
        Assert.Equal(EstadoDenuncia.Pendiente, guardada.Estado);
        Assert.Equal(datos.DenuncianteId, guardada.DenuncianteId);
        Assert.Equal(datos.AjenoId, guardada.MensajeId);

        await using (var db = baseTemporal.AbrirContexto())
        {
            db.Denuncias.Add(new Denuncia
            {
                DenuncianteId = guardada.DenuncianteId,
                MensajeId = guardada.MensajeId,
                Categoria = guardada.Categoria,
                Estado = EstadoDenuncia.Pendiente,
                CreadaEn = guardada.CreadaEn
            });
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(2601, Assert.IsType<SqlException>(error.InnerException).Number);
        }

        using var mensajeDistinto = await DenunciarAsync(cliente, datos.SegundoAjenoId, csrf);
        using var otraCuenta = await DenunciarAsync(otro, datos.AjenoId, await ObtenerCsrfAsync(otro));
        await VerificarAcuseAsync(mensajeDistinto);
        await VerificarAcuseAsync(otraCuenta);
        var denuncias = await LeerDenunciasAsync();
        Assert.All(denuncias, alta => Assert.Equal(EstadoDenuncia.Pendiente, alta.Estado));
        Assert.Equal(3, denuncias.Length);
        Assert.Contains(denuncias, alta => alta.MensajeId == datos.AjenoId && alta.DenuncianteId == datos.OtroId);
        Assert.Contains(denuncias, alta => alta.MensajeId == datos.SegundoAjenoId && alta.DenuncianteId == datos.DenuncianteId);
    }

    [Fact]
    public async Task UnaDenunciaResueltaPermiteOtraPendienteParaLaMismaPareja()
    {
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        await EntrarAsync(cliente, CuentaDenunciante);
        var csrf = await ObtenerCsrfAsync(cliente);

        using var primera = await DenunciarAsync(cliente, datos.AjenoId, csrf);
        var idAnterior = await VerificarAcuseAsync(primera);
        await using (var db = baseTemporal.AbrirContexto())
        {
            // El fixture representa una denuncia ya resuelta sin depender de las operaciones de T012.
            var cambiadas = await db.Denuncias.Where(d => d.Id == idAnterior)
                .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.Estado, EstadoDenuncia.Resuelta));
            Assert.Equal(1, cambiadas);
        }

        using var segunda = await DenunciarAsync(cliente, datos.AjenoId, csrf);
        var idNueva = await VerificarAcuseAsync(segunda);
        using var duplicada = await DenunciarAsync(cliente, datos.AjenoId, csrf);
        Assert.Equal(HttpStatusCode.Conflict, duplicada.StatusCode);
        Assert.NotEqual(idAnterior, idNueva);

        var denuncias = await LeerDenunciasAsync();
        Assert.Equal(2, denuncias.Length);
        Assert.All(denuncias, alta =>
        {
            Assert.Equal(datos.DenuncianteId, alta.DenuncianteId);
            Assert.Equal(datos.AjenoId, alta.MensajeId);
        });
        Assert.Equal(EstadoDenuncia.Resuelta, Assert.Single(denuncias, alta => alta.Id == idAnterior).Estado);
        Assert.Equal(EstadoDenuncia.Pendiente, Assert.Single(denuncias, alta => alta.Id == idNueva).Estado);
    }

    private async Task<Denuncia[]> LeerDenunciasAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        return await db.Denuncias.AsNoTracking().ToArrayAsync();
    }

    private static HttpClient CrearCliente(WebApplicationFactory<Program> aplicacion) =>
        aplicacion.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

    private static async Task<string> ObtenerCsrfAsync(HttpClient cliente) =>
        Assert.IsType<RespuestaCsrf>(await cliente.GetFromJsonAsync<RespuestaCsrf>("/api/acceso/csrf")).Token;

    private static async Task EntrarAsync(HttpClient cliente, string cuenta)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/acceso/sesion")
        {
            Content = JsonContent.Create(new { userName = cuenta, password = "clave-simulada-t010" })
        };
        peticion.Headers.Add(CabeceraCsrf, await ObtenerCsrfAsync(cliente));
        using var respuesta = await cliente.SendAsync(peticion);
        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
    }

    private static async Task<HttpResponseMessage> DenunciarAsync(HttpClient cliente, int mensajeId, string? csrf,
        string? categoria = "spam", string? comentario = null, int? denuncianteId = null)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, RutaDenuncias)
        {
            Content = JsonContent.Create(new { mensajeId, categoria, comentario, denuncianteId })
        };
        if (csrf is not null)
        {
            peticion.Headers.Add(CabeceraCsrf, csrf);
        }

        return await cliente.SendAsync(peticion);
    }

    private static async Task<int> VerificarAcuseAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.True(respuesta.Headers.CacheControl?.NoStore == true);
        var datos = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, datos.EnumerateObject().Count());
        var id = datos.GetProperty("id").GetInt32();
        Assert.True(id > 0);
        Assert.Equal("Pendiente", datos.GetProperty("estado").GetString());
        return id;
    }

    private sealed record RespuestaCsrf(string Token);
    private sealed record DatosPrueba(int DenuncianteId, int AutoraId, int OtroId, int GrupoId, int PrivadoId,
        int AjenoId, int SegundoAjenoId, int PropioId, int HistorialId);

    private sealed class AplicacionPruebas(string conexion) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production").UseSetting("ConnectionStrings:Tajamar", conexion)
                .UseSetting("AccesoTajamar:UrlBase", UrlProveedor);
            builder.ConfigureTestServices(servicios =>
            {
                servicios.ConfigureAll<HttpClientFactoryOptions>(opciones =>
                    opciones.HttpMessageHandlerBuilderActions.Add(cliente => cliente.PrimaryHandler = new RespuestasTajamar()));
            });
        }
    }

    private sealed class RespuestasTajamar : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken cancelacion)
        {
            Assert.Equal(UrlProveedor, peticion.RequestUri!.GetLeftPart(UriPartial.Authority));
            if (peticion.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/Auth/Login", peticion.RequestUri.AbsolutePath);
                using var datos = JsonDocument.Parse(await peticion.Content!.ReadAsStringAsync(cancelacion));
                var cuenta = datos.RootElement.GetProperty("userName").GetString();
                Assert.Contains(cuenta, new[] { CuentaDenunciante, CuentaAutora, CuentaOtroMiembro });
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { response = cuenta }) };
            }

            Assert.Equal(HttpMethod.Get, peticion.Method);
            Assert.Equal("/api/Usuarios/Perfil", peticion.RequestUri.AbsolutePath);
            Assert.Equal("Bearer", peticion.Headers.Authorization?.Scheme);
            var id = peticion.Headers.Authorization?.Parameter switch
            {
                CuentaDenunciante => IdExternoDenunciante,
                CuentaAutora => IdExternoAutora,
                CuentaOtroMiembro => IdExternoOtroMiembro,
                _ => throw new InvalidOperationException("Identidad simulada inesperada.")
            };
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { usuario = new { idUsuario = id, estadoUsuario = true } })
            };
        }
    }
}
