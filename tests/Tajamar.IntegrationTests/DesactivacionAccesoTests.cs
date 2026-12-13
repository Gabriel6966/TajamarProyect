using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Tajamar.Web.Datos;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class DesactivacionAccesoTests : IAsyncLifetime
{
    private const string UrlProveedor = "https://apicharlasalumnostajamartesting2026.azurewebsites.net";
    private const string RutaSesion = "/api/acceso/sesion";
    private const string CuentaPrueba = "cuenta-t007";
    private const string CuentaControl = "control-t007";
    private const int IdExternoCuenta = 820;
    private const int IdExternoControl = 821;
    private const string CuentaViajeraAviso = "viajera-aviso-t008@example.test";
    private const string CorreoPerfilAviso = "perfil-aviso-t008@example.test";
    private const string CuentaTerceroAviso = "tercero-aviso-t008";
    private static readonly TimeSpan Plazo = TimeSpan.FromSeconds(15);

    // La operación y el publicador son internos. El host de pruebas usa sus instancias reales sin añadir rutas.
    private static readonly Assembly Servidor = typeof(Program).Assembly;
    private static readonly MethodInfo DesactivarCuenta = Servidor
        .GetType("Tajamar.Web.Acceso.AccesoReal", throwOnError: true)!
        .GetMethod("DesactivarUsuarioAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly Type TipoRegistro = Servidor
        .GetType("Tajamar.Web.Acceso.ConexionesAcceso", throwOnError: true)!;
    private static readonly Type TipoPublicador = Servidor
        .GetType("Tajamar.Web.Reservas.ActualizacionesReservas", throwOnError: true)!;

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

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("  Motivo público simulado  ")]
    public async Task AvisaSoloALaCuentaYRevocaSesionesYConexionesSinCambiarSusRecursos(string? motivoPublico)
    {
        var recursos = await CrearRecursosAsync();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente1 = CrearCliente(aplicacion);
        using var cliente2 = CrearCliente(aplicacion);
        using var control = CrearCliente(aplicacion);
        var cookie1 = await EntrarYObtenerCookieAsync(cliente1, CuentaPrueba);
        var cookie2 = await EntrarYObtenerCookieAsync(cliente2, CuentaPrueba);
        var cookieControl = await EntrarYObtenerCookieAsync(control, CuentaControl);
        Assert.NotEqual(cookie1, cookie2);
        Assert.Equal(2, await ContarSesionesAsync(recursos.AfectadaId));

        using var limite = new CancellationTokenSource(Plazo);
        await using var socket1 = CrearConexion(aplicacion, cookie1);
        await using var socket2 = CrearConexion(aplicacion, cookie2);
        await using var socketControl = CrearConexion(aplicacion, cookieControl);
        var aviso1 = ObservarAviso(socket1);
        var aviso2 = ObservarAviso(socket2);
        var cierre1 = ObservarCierre(socket1);
        var cierre2 = ObservarCierre(socket2);
        var avisosControl = 0;
        using var avisoAjeno = socketControl.On<JsonElement>("CuentaDesactivada",
            _ => { Interlocked.Increment(ref avisosControl); });
        var mensajeControl = new TaskCompletionSource<MensajePublicado>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var recibirMensaje = socketControl.On<MensajePublicado>("MensajePublicado",
            mensaje => { mensajeControl.TrySetResult(mensaje); });
        await socket1.StartAsync(limite.Token);
        await socket2.StartAsync(limite.Token);
        await socketControl.StartAsync(limite.Token);
        await VerificarEstadoAsync(cliente1.GetAsync(recursos.RutaSolicitud), HttpStatusCode.OK);
        await VerificarEstadoAsync(cliente2.GetAsync(recursos.RutaChat), HttpStatusCode.OK);

        using var solicitante = new CancellationTokenSource(Plazo);
        await using (var db = AbrirContextoCon(new CancelarAlConfirmar(solicitante)))
        {
            Assert.True(await DesactivarAsync(aplicacion, db, recursos.AfectadaId, solicitante.Token, motivoPublico));
            Assert.True(solicitante.IsCancellationRequested);
        }

        foreach (var aviso in await Task.WhenAll(aviso1, aviso2).WaitAsync(limite.Token))
        {
            Assert.Equal("Tu cuenta se ha desactivado", aviso.GetProperty("mensaje").GetString());
            if (string.IsNullOrWhiteSpace(motivoPublico))
            {
                Assert.Single(aviso.EnumerateObject());
                Assert.False(aviso.TryGetProperty("motivoPublico", out _));
            }
            else
            {
                Assert.Equal(2, aviso.EnumerateObject().Count());
                Assert.Equal(motivoPublico.Trim(), aviso.GetProperty("motivoPublico").GetString());
            }
        }

        await Task.WhenAll(cierre1, cierre2).WaitAsync(limite.Token);
        Assert.Equal(HubConnectionState.Disconnected, socket1.State);
        Assert.Equal(HubConnectionState.Disconnected, socket2.State);
        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.True(await DesactivarAsync(aplicacion, db, recursos.AfectadaId, limite.Token));
        }

        Assert.Equal(0, await ContarSesionesAsync(recursos.AfectadaId));
        Assert.Equal(1, await ContarSesionesAsync(recursos.ControlId));
        foreach (var (cliente, cookie) in new[] { (cliente1, cookie1), (cliente2, cookie2) })
        {
            await VerificarEstadoAsync(cliente.GetAsync(recursos.RutaSolicitud), HttpStatusCode.Unauthorized);
            await VerificarEstadoAsync(cliente.GetAsync(recursos.RutaChat), HttpStatusCode.Unauthorized);
            await using var reconexion = CrearConexion(aplicacion, cookie);
            var rechazo = await Assert.ThrowsAsync<HttpRequestException>(() => reconexion.StartAsync(limite.Token));
            Assert.Equal(HttpStatusCode.Unauthorized, rechazo.StatusCode);
        }

        await VerificarEstadoAsync(EntrarAsync(cliente1, CuentaPrueba), HttpStatusCode.Unauthorized);
        await VerificarEstadoAsync(control.GetAsync(recursos.RutaChat), HttpStatusCode.OK);
        var publicado = await PublicarMensajeExistenteAsync(aplicacion, recursos.TrayectoId);
        Assert.Equal(publicado, await mensajeControl.Task.WaitAsync(limite.Token));
        Assert.Equal(HubConnectionState.Connected, socketControl.State);
        Assert.Equal(0, Volatile.Read(ref avisosControl));

        await using var comprobacion = baseTemporal.AbrirContexto();
        Assert.False(await comprobacion.UsuariosPrueba.Where(cuenta => cuenta.Id == recursos.AfectadaId)
            .Select(cuenta => cuenta.Activo).SingleAsync());
        var trayecto = await comprobacion.Trayectos.SingleAsync();
        var estados = await comprobacion.Solicitudes.OrderBy(solicitud => solicitud.Estado)
            .Select(solicitud => solicitud.Estado).ToArrayAsync();
        Assert.Equal(new[] { EstadoSolicitud.Pendiente, EstadoSolicitud.Aceptada }, estados);
        Assert.Equal(1, trayecto.Capacidad - estados.Count(estado => estado == EstadoSolicitud.Aceptada));
        var miembros = await comprobacion.MiembrosConversacion.OrderBy(miembro => miembro.UsuarioId)
            .Select(miembro => miembro.UsuarioId).ToArrayAsync();
        Assert.Equal(new[] { recursos.AfectadaId, recursos.ControlId }, miembros);
        Assert.False((await comprobacion.Conversaciones.SingleAsync()).EscrituraCerrada);
        var mensaje = await comprobacion.Mensajes.SingleAsync();
        Assert.Equal(recursos.AfectadaId, mensaje.AutorId);
        Assert.Equal("Mensaje conservado en T007", mensaje.Texto);
    }

    [Fact]
    public async Task UnFalloAlEnviarElAvisoNoImpideLaRevocacionNiElCierre()
    {
        var recursos = await CrearRecursosAsync();
        var hubFallido = new ContextoHubFallido();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, hubAlternativo: hubFallido);
        using var cliente = CrearCliente(aplicacion);
        var cookie = await EntrarYObtenerCookieAsync(cliente, CuentaPrueba);
        using var limite = new CancellationTokenSource(Plazo);
        await using var conexion = CrearConexion(aplicacion, cookie);
        var cierre = ObservarCierre(conexion);
        await conexion.StartAsync(limite.Token);
        await VerificarEstadoAsync(cliente.GetAsync(recursos.RutaChat), HttpStatusCode.OK);

        await using var db = baseTemporal.AbrirContexto();
        Assert.True(await DesactivarAsync(aplicacion, db, recursos.AfectadaId, limite.Token));
        await cierre.WaitAsync(limite.Token);
        Assert.Equal(1, hubFallido.Intentos);
        Assert.Equal(0, await ContarSesionesAsync(recursos.AfectadaId));
        await VerificarEstadoAsync(cliente.GetAsync(recursos.RutaChat), HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.NoContent)]
    public async Task ElInicioConcurrenteNuncaDejaUnaSesionTrasLaDesactivacion(bool loginPrimero, HttpStatusCode esperado)
    {
        var recursos = await CrearRecursosAsync();
        var barrera = new BarreraDeCuenta(loginPrimero);
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, barrera);
        await using var db = AbrirContextoCon(barrera);
        using var cliente = CrearCliente(aplicacion);
        using var limite = new CancellationTokenSource(Plazo);
        var inicio = EntrarAsync(cliente, CuentaPrueba, limite.Token);
        Task<bool> baja;
        try
        {
            // Si el login va primero, se pausa con el bloqueo tomado. Si va segundo, se pausa antes.
            await barrera.Lectura.WaitAsync(limite.Token);
            baja = DesactivarAsync(aplicacion, db, recursos.AfectadaId, limite.Token);
            await barrera.Escritura.WaitAsync(limite.Token);
            if (loginPrimero)
            {
                Assert.False(baja.IsCompleted);
            }
            else
            {
                Assert.True(await baja.WaitAsync(limite.Token));
            }
        }
        finally
        {
            barrera.Continuar();
        }

        await VerificarEstadoAsync(inicio, esperado);
        Assert.True(await baja.WaitAsync(limite.Token));
        Assert.Equal(0, await ContarSesionesAsync(recursos.AfectadaId));
        await VerificarEstadoAsync(cliente.GetAsync(recursos.RutaChat, limite.Token), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SiFallaElCommitSeRestauranLaActividadYLaSesion()
    {
        var recursos = await CrearRecursosAsync();
        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var cliente = CrearCliente(aplicacion);
        var cookie = await EntrarYObtenerCookieAsync(cliente, CuentaPrueba);
        using var limite = new CancellationTokenSource(Plazo);
        await using var conexion = CrearConexion(aplicacion, cookie);
        await conexion.StartAsync(limite.Token);

        await using (var db = AbrirContextoCon(new FallarAntesDelCommit()))
        {
            var fallo = await Assert.ThrowsAsync<InvalidOperationException>(
                () => DesactivarAsync(aplicacion, db, recursos.AfectadaId, limite.Token));
            Assert.Equal("Fallo de prueba antes del commit", fallo.Message);
        }

        Assert.Equal(1, await ContarSesionesAsync(recursos.AfectadaId));
        await VerificarEstadoAsync(cliente.GetAsync(recursos.RutaChat), HttpStatusCode.OK);
        Assert.Equal(HubConnectionState.Connected, conexion.State);
    }

    [Fact]
    public async Task ElChatRealListaParticipacionesYExigeCookieCsrfYOrigenValido()
    {
        var recursos = await CrearRecursosAsync();
        int chatAjenoId;
        await using (var db = baseTemporal.AbrirContexto())
        {
            var otroTrayecto = new Trayecto
            {
                ConductorId = recursos.ControlId, Capacidad = 2, Publicado = true,
                Salida = DateTimeOffset.UtcNow.AddDays(2)
            };
            db.Trayectos.Add(otroTrayecto);
            await db.SaveChangesAsync();
            var chatAjeno = new Conversacion { TrayectoId = otroTrayecto.Id };
            chatAjeno.Miembros.Add(new MiembroConversacion { UsuarioId = recursos.ControlId });
            db.Conversaciones.Add(chatAjeno);
            await db.SaveChangesAsync();
            chatAjenoId = chatAjeno.Id;
        }

        await using var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion);
        using var anonimo = CrearCliente(aplicacion);
        await VerificarEstadoAsync(anonimo.GetAsync("/api/conversaciones"), HttpStatusCode.Unauthorized);
        using var afectada = CrearCliente(aplicacion);
        using var control = CrearCliente(aplicacion);
        await EntrarYObtenerCookieAsync(afectada, CuentaPrueba);
        await EntrarYObtenerCookieAsync(control, CuentaControl);

        using var lista = await afectada.GetAsync("/api/conversaciones");
        Assert.Equal(HttpStatusCode.OK, lista.StatusCode);
        Assert.True(lista.Headers.CacheControl?.NoStore);
        var contexto = await lista.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("real", contexto.GetProperty("modo").GetString());
        Assert.Equal(recursos.AfectadaId, contexto.GetProperty("usuarioId").GetInt32());
        var conversacion = Assert.Single(contexto.GetProperty("conversaciones").EnumerateArray());
        Assert.Equal(recursos.RutaChat, $"/api/conversaciones/{conversacion.GetProperty("conversacionId").GetInt32()}");

        var rutaAjena = $"/api/conversaciones/{chatAjenoId}";
        await VerificarEstadoAsync(afectada.GetAsync(rutaAjena), HttpStatusCode.NotFound);
        await VerificarEstadoAsync(afectada.PostAsJsonAsync($"{recursos.RutaChat}/mensajes", new { Texto = "Sin CSRF" }),
            HttpStatusCode.BadRequest);

        var csrf = Assert.IsType<RespuestaCsrf>(await afectada.GetFromJsonAsync<RespuestaCsrf>("/api/acceso/csrf"));
        using var envioAjeno = new HttpRequestMessage(HttpMethod.Post, $"{rutaAjena}/mensajes")
        {
            Content = JsonContent.Create(new { Texto = "Conversación ajena" })
        };
        envioAjeno.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        await VerificarEstadoAsync(afectada.SendAsync(envioAjeno), HttpStatusCode.NotFound);

        using var envio = new HttpRequestMessage(HttpMethod.Post, $"{recursos.RutaChat}/mensajes")
        {
            Content = JsonContent.Create(new { Texto = "Mensaje enviado con sesión real", AutorId = recursos.ControlId })
        };
        envio.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        using var mensaje = await afectada.SendAsync(envio);
        Assert.Equal(HttpStatusCode.Created, mensaje.StatusCode);
        var publicado = await mensaje.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(recursos.AfectadaId, publicado.GetProperty("autorId").GetInt32());
        var historial = await control.GetFromJsonAsync<JsonElement>(recursos.RutaChat);
        Assert.Contains(historial.GetProperty("mensajes").EnumerateArray(),
            item => item.GetProperty("texto").GetString() == "Mensaje enviado con sesión real");

        using var otroOrigen = new HttpRequestMessage(HttpMethod.Post, "/hubs/reservas/negotiate?negotiateVersion=1");
        otroOrigen.Headers.Add("Origin", "https://origen-distinto.example");
        await VerificarEstadoAsync(afectada.SendAsync(otroOrigen), HttpStatusCode.Forbidden);
        using var mismoOrigen = new HttpRequestMessage(HttpMethod.Post, "/hubs/reservas/negotiate?negotiateVersion=1");
        mismoOrigen.Headers.Add("Origin", "https://localhost");
        await VerificarEstadoAsync(afectada.SendAsync(mismoOrigen), HttpStatusCode.OK);
    }


    [Theory]
    [InlineData("\"  Lucía   García  \"", "Lucía García")]
    [InlineData(null, null)]
    [InlineData("\"  Usuario  DE Tajamar  \"", null)]
    [InlineData("\"perfil-aviso-t008@example.test\"", null)]
    [InlineData("12345", null)]
    public async Task SoloElConductorRecibeElNombreValidoDelPerfilOUnAvisoAnonimo(string? nombreJson, string? esperado)
    {
        var recursos = await CrearRecursosAsync();
        await using (var db = baseTemporal.AbrirContexto())
        {
            await db.Trayectos.ExecuteUpdateAsync(cambios => cambios.SetProperty(t => t.Salida, DateTimeOffset.UtcNow.AddDays(1)));
            await db.UsuariosPrueba.Where(u => u.Id == recursos.AfectadaId)
                .ExecuteUpdateAsync(cambios => cambios.SetProperty(u => u.Nombre, "Nombre previo de prueba"));
        }

        var proveedor = new SimuladorPerfilAvisos(nombreJson);
        await using var fabrica = new AplicacionPruebas(baseTemporal.CadenaConexion);
        await using var aplicacion = fabrica.WithWebHostBuilder(builder => builder.ConfigureTestServices(servicios =>
            servicios.PostConfigureAll<HttpClientFactoryOptions>(opciones =>
                opciones.HttpMessageHandlerBuilderActions.Add(cliente => cliente.PrimaryHandler = proveedor))));
        using var conductor = CrearCliente(aplicacion);
        using var viajero = CrearCliente(aplicacion);
        using var tercero = CrearCliente(aplicacion);
        using var sinSesion = CrearCliente(aplicacion);
        var cookieConductor = await EntrarYObtenerCookieAsync(conductor, CuentaControl);
        await EntrarYObtenerCookieAsync(viajero, CuentaViajeraAviso);
        var cookieTercero = await EntrarYObtenerCookieAsync(tercero, CuentaTerceroAviso);
        Assert.Equal(6, proveedor.Llamadas);

        using var limite = new CancellationTokenSource(Plazo);
        await using var canalConductor = CrearConexion(aplicacion, cookieConductor);
        await using var canalTercero = CrearConexion(aplicacion, cookieTercero);
        var avisoConductor = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        var avisoAjeno = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var marcaAjena = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var escucharConductor = canalConductor.On<JsonElement>("ReservaAfectadaPorDesactivacion",
            aviso => { avisoConductor.TrySetResult(aviso.Clone()); });
        using var escucharAjeno = canalTercero.On<JsonElement>("ReservaAfectadaPorDesactivacion",
            _ => { avisoAjeno.TrySetResult(); });
        using var escucharMarca = canalTercero.On("MarcaFinAviso", () => { marcaAjena.TrySetResult(); });
        await canalConductor.StartAsync(limite.Token);
        await canalTercero.StartAsync(limite.Token);

        await using (var db = baseTemporal.AbrirContexto())
        {
            var guardado = await db.UsuariosPrueba.Where(u => u.Id == recursos.AfectadaId).Select(u => u.Nombre)
                .SingleAsync(limite.Token);
            Assert.Equal(esperado ?? "Usuario de Tajamar", guardado);
            Assert.True(await DesactivarAsync(aplicacion, db, recursos.AfectadaId, limite.Token, "Motivo de prueba"));
        }

        var directo = await avisoConductor.Task.WaitAsync(limite.Token);
        ComprobarAvisoDeConductor(directo, esperado);
        await aplicacion.Services.GetRequiredService<IHubContext<ReservasHub>>().Clients.All
            .SendAsync("MarcaFinAviso", limite.Token);
        await marcaAjena.Task.WaitAsync(limite.Token);
        Assert.False(avisoAjeno.Task.IsCompleted);

        const string ruta = "/api/avisos/cierres";
        await VerificarEstadoAsync(viajero.GetAsync(ruta, limite.Token), HttpStatusCode.Unauthorized);
        await VerificarEstadoAsync(sinSesion.GetAsync(ruta, limite.Token), HttpStatusCode.Unauthorized);
        var listaAjena = await tercero.GetFromJsonAsync<JsonElement>(ruta, limite.Token);
        Assert.Empty(listaAjena.EnumerateArray());
        using var respuesta = await conductor.GetAsync(ruta, limite.Token);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(respuesta.Headers.CacheControl?.NoStore);
        var listaPropia = await respuesta.Content.ReadFromJsonAsync<JsonElement>(limite.Token);
        var persistido = Assert.Single(listaPropia.EnumerateArray());
        ComprobarAvisoDeConductor(persistido, esperado);
        Assert.Equal(directo.GetProperty("id").GetInt32(), persistido.GetProperty("id").GetInt32());
        Assert.Equal(6, proveedor.Llamadas);
    }

    private static void ComprobarAvisoDeConductor(JsonElement aviso, string? esperado)
    {
        Assert.True(aviso.GetProperty("bajaViajero").GetBoolean());
        var datos = aviso.GetRawText();
        Assert.DoesNotContain(CuentaViajeraAviso, datos);
        Assert.DoesNotContain(CorreoPerfilAviso, datos);
        Assert.DoesNotContain("Motivo de prueba", datos);
        Assert.False(aviso.TryGetProperty("motivoPublico", out _));
        Assert.False(aviso.TryGetProperty("usuarioId", out _));

        if (esperado is null)
        {
            Assert.False(aviso.TryGetProperty("nombreViajeroDesactivado", out _));
            Assert.False(aviso.TryGetProperty("solicitudId", out _));
            Assert.False(aviso.TryGetProperty("trayectoId", out _));
        }
        else
        {
            Assert.Equal(esperado, aviso.GetProperty("nombreViajeroDesactivado").GetString());
        }
    }

    private sealed class SimuladorPerfilAvisos(string? nombreJson) : HttpMessageHandler
    {
        private int llamadas;

        internal int Llamadas => llamadas;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken cancelacion)
        {
            Interlocked.Increment(ref llamadas);
            Assert.Equal(UrlProveedor, peticion.RequestUri!.GetLeftPart(UriPartial.Authority));
            if (peticion.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/Auth/Login", peticion.RequestUri.AbsolutePath);
                using var datos = JsonDocument.Parse(await peticion.Content!.ReadAsStringAsync(cancelacion));
                var token = datos.RootElement.GetProperty("userName").GetString() switch
                {
                    CuentaViajeraAviso => "viajera-aviso",
                    CuentaControl => "conductor-aviso",
                    CuentaTerceroAviso => "tercero-aviso",
                    _ => throw new InvalidOperationException("Identidad simulada inesperada.")
                };
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { response = token }) };
            }

            Assert.Equal(HttpMethod.Get, peticion.Method);
            Assert.Equal("/api/Usuarios/Perfil", peticion.RequestUri.AbsolutePath);
            Assert.Equal("Bearer", peticion.Headers.Authorization?.Scheme);
            var id = peticion.Headers.Authorization?.Parameter switch
            {
                "viajera-aviso" => IdExternoCuenta,
                "conductor-aviso" => IdExternoControl,
                "tercero-aviso" => 822,
                _ => throw new InvalidOperationException("Token simulado inesperado.")
            };
            var usuario = new Dictionary<string, object> { ["idUsuario"] = id, ["estadoUsuario"] = true };
            if (id == IdExternoCuenta)
            {
                usuario["email"] = CorreoPerfilAviso;
                if (nombreJson is not null)
                {
                    usuario["nombre"] = JsonSerializer.Deserialize<JsonElement>(nombreJson);
                }
            }

            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { usuario }) };
        }
    }

    private static Task<bool> DesactivarAsync(WebApplicationFactory<Program> aplicacion, TajamarDbContext db, int usuarioId,
        CancellationToken cancelacion, string? motivoPublico = null) =>
        (Task<bool>)DesactivarCuenta.Invoke(null,
            [db, aplicacion.Services.GetRequiredService(TipoRegistro), usuarioId, motivoPublico, cancelacion])!;

    private static async Task<MensajePublicado> PublicarMensajeExistenteAsync(AplicacionPruebas aplicacion, int trayectoId)
    {
        await using var alcance = aplicacion.Services.CreateAsyncScope();
        var db = alcance.ServiceProvider.GetRequiredService<TajamarDbContext>();
        var mensaje = await db.Mensajes.SingleAsync();
        var publicador = alcance.ServiceProvider.GetRequiredService(TipoPublicador);
        var publicar = TipoPublicador.GetMethod("PublicarMensajeAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Func<Mensaje, int?, Task>>(publicador);
        await publicar(mensaje, trayectoId);
        return new MensajePublicado(mensaje.ConversacionId, mensaje.Id);
    }

    private static Task<JsonElement> ObservarAviso(HubConnection conexion)
    {
        var recibido = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        conexion.On<JsonElement, bool>("CuentaDesactivada", aviso =>
        {
            recibido.TrySetResult(aviso.Clone());
            return true;
        });
        return recibido.Task;
    }

    private static Task ObservarCierre(HubConnection conexion)
    {
        var cierre = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        conexion.Closed += _ =>
        {
            cierre.TrySetResult();
            return Task.CompletedTask;
        };
        return cierre.Task;
    }

    private TajamarDbContext AbrirContextoCon(IInterceptor interceptor) => new(
        new DbContextOptionsBuilder<TajamarDbContext>().UseSqlServer(baseTemporal.CadenaConexion)
            .AddInterceptors(interceptor).Options);

    private async Task<Recursos> CrearRecursosAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        var afectada = new UsuarioPrueba { Nombre = CuentaPrueba, Activo = true, IdUsuarioTajamar = IdExternoCuenta };
        var control = new UsuarioPrueba { Nombre = CuentaControl, Activo = true, IdUsuarioTajamar = IdExternoControl };
        var pendiente = new UsuarioPrueba { Nombre = "viajero-pendiente-t007", Activo = true };
        db.UsuariosPrueba.AddRange(afectada, control, pendiente);
        await db.SaveChangesAsync();

        var trayecto = new Trayecto
        {
            // T007 conserva las reservas cuyo trayecto ya salió. T008 prueba los efectos previos a la salida.
            ConductorId = control.Id, Capacidad = 2, Publicado = true, Salida = DateTimeOffset.UtcNow.AddDays(-1)
        };
        db.Trayectos.Add(trayecto);
        await db.SaveChangesAsync();

        var solicitud = new Solicitud { TrayectoId = trayecto.Id, ViajeroId = afectada.Id, Estado = EstadoSolicitud.Aceptada };
        db.Solicitudes.AddRange(solicitud,
            new Solicitud { TrayectoId = trayecto.Id, ViajeroId = pendiente.Id, Estado = EstadoSolicitud.Pendiente });
        var chat = new Conversacion { TrayectoId = trayecto.Id };
        chat.Miembros.Add(new MiembroConversacion { UsuarioId = afectada.Id });
        chat.Miembros.Add(new MiembroConversacion { UsuarioId = control.Id });
        db.Conversaciones.Add(chat);
        await db.SaveChangesAsync();
        db.Mensajes.Add(new Mensaje { ConversacionId = chat.Id, AutorId = afectada.Id, Texto = "Mensaje conservado en T007" });
        await db.SaveChangesAsync();

        return new Recursos(afectada.Id, control.Id, trayecto.Id, $"/api/trayectos/{trayecto.Id}/solicitudes/{solicitud.Id}",
            $"/api/conversaciones/{chat.Id}");
    }

    private async Task<int> ContarSesionesAsync(int usuarioId)
    {
        await using var db = baseTemporal.AbrirContexto();
        return await db.Database.SqlQuery<int>(
            $"SELECT COUNT(*) AS [Value] FROM [SesionesAcceso] WHERE [UsuarioId] = {usuarioId}").SingleAsync();
    }

    private static HttpClient CrearCliente(WebApplicationFactory<Program> aplicacion) =>
        aplicacion.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

    private static HubConnection CrearConexion(WebApplicationFactory<Program> aplicacion, string cookie) =>
        new HubConnectionBuilder().WithUrl("https://localhost/hubs/reservas", opciones =>
        {
            opciones.Transports = HttpTransportType.WebSockets;
            opciones.Headers["Cookie"] = cookie;
            opciones.HttpMessageHandlerFactory = _ => aplicacion.Server.CreateHandler();
            opciones.WebSocketFactory = (contexto, cancelacion) =>
            {
                var websocket = aplicacion.Server.CreateWebSocketClient();
                websocket.ConfigureRequest = peticion => peticion.Headers.Cookie = cookie;
                return new ValueTask<WebSocket>(websocket.ConnectAsync(contexto.Uri, cancelacion));
            };
        }).Build();

    private static async Task<string> EntrarYObtenerCookieAsync(HttpClient cliente, string cuenta)
    {
        using var respuesta = await EntrarAsync(cliente, cuenta);
        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        return Assert.Single(respuesta.Headers.GetValues("Set-Cookie"),
            valor => valor.StartsWith("__Host-Tajamar.Sesion=", StringComparison.Ordinal)).Split(';', 2)[0];
    }

    private static async Task<HttpResponseMessage> EntrarAsync(
        HttpClient cliente, string cuenta, CancellationToken cancelacion = default)
    {
        var csrf = Assert.IsType<RespuestaCsrf>(
            await cliente.GetFromJsonAsync<RespuestaCsrf>("/api/acceso/csrf", cancelacion));
        using var inicio = new HttpRequestMessage(HttpMethod.Post, RutaSesion)
        {
            Content = JsonContent.Create(new { userName = cuenta, password = "clave-simulada-t007" })
        };
        inicio.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        return await cliente.SendAsync(inicio, cancelacion);
    }

    private static async Task VerificarEstadoAsync(Task<HttpResponseMessage> peticion, HttpStatusCode esperado)
    {
        using var respuesta = await peticion;
        Assert.Equal(esperado, respuesta.StatusCode);
    }

    private sealed record RespuestaCsrf(string Token);
    private sealed record Recursos(int AfectadaId, int ControlId, int TrayectoId, string RutaSolicitud, string RutaChat);
    private sealed record MensajePublicado(int ConversacionId, int MensajeId);

    private sealed class AplicacionPruebas(string cadenaConexion, IInterceptor? interceptor = null,
        IHubContext<ReservasHub>? hubAlternativo = null, HubLifetimeManager<ReservasHub>? transporte = null)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production").UseSetting("ConnectionStrings:Tajamar", cadenaConexion)
                .UseSetting("AccesoTajamar:UrlBase", UrlProveedor);
            builder.ConfigureTestServices(servicios =>
            {
                servicios.ConfigureAll<HttpClientFactoryOptions>(opciones =>
                    opciones.HttpMessageHandlerBuilderActions.Add(cliente => cliente.PrimaryHandler = new SimuladorTajamar()));
                if (hubAlternativo is not null)
                {
                    servicios.AddSingleton(hubAlternativo);
                }

                if (transporte is not null)
                {
                    servicios.AddSingleton(transporte);
                }

                if (interceptor is not null)
                {
                    servicios.ConfigureDbContext<TajamarDbContext>(opciones => opciones.AddInterceptors(interceptor));
                }
            });
        }
    }

    private sealed class SimuladorTajamar : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken cancelacion)
        {
            Assert.Equal(UrlProveedor, peticion.RequestUri!.GetLeftPart(UriPartial.Authority));
            if (peticion.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/Auth/Login", peticion.RequestUri.AbsolutePath);
                using var datos = JsonDocument.Parse(await peticion.Content!.ReadAsStringAsync(cancelacion));
                var cuenta = datos.RootElement.GetProperty("userName").GetString();
                Assert.Contains(cuenta, new[] { CuentaPrueba, CuentaControl, CuentaOcupante, CuentaAjena });
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { response = cuenta }) };
            }

            Assert.Equal(HttpMethod.Get, peticion.Method);
            Assert.Equal("/api/Usuarios/Perfil", peticion.RequestUri.AbsolutePath);
            Assert.Equal("Bearer", peticion.Headers.Authorization?.Scheme);
            var id = peticion.Headers.Authorization?.Parameter switch
            {
                CuentaPrueba => IdExternoCuenta,
                CuentaControl => IdExternoControl,
                CuentaOcupante => IdExternoOcupante,
                CuentaAjena => IdExternoAjena,
                _ => throw new InvalidOperationException("Identidad simulada inesperada.")
            };
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { usuario = new { idUsuario = id, estadoUsuario = true } })
            };
        }
    }

    private sealed class BarreraDeCuenta(bool loginPrimero) : DbCommandInterceptor
    {
        private readonly TaskCompletionSource lectura = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource escritura = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource continuar = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Lectura => lectura.Task;
        public Task Escritura => escritura.Task;
        public void Continuar() => continuar.TrySetResult();

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand comando, CommandEventData evento, InterceptionResult<DbDataReader> resultado,
            CancellationToken cancelacion = default)
        {
            if (!loginPrimero && EsBloqueoCuenta(comando))
            {
                await PausarAsync(cancelacion);
            }

            return resultado;
        }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand comando, CommandExecutedEventData evento, DbDataReader resultado,
            CancellationToken cancelacion = default)
        {
            if (loginPrimero && EsBloqueoCuenta(comando))
            {
                await PausarAsync(cancelacion);
            }

            return resultado;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand comando, CommandEventData evento, InterceptionResult<int> resultado,
            CancellationToken cancelacion = default)
        {
            if (evento.CommandSource == CommandSource.ExecuteUpdate &&
                comando.CommandText.Contains("[UsuariosPrueba]", StringComparison.Ordinal) &&
                comando.CommandText.Contains("[Activo] =", StringComparison.Ordinal))
            {
                escritura.TrySetResult();
            }

            return ValueTask.FromResult(resultado);
        }

        private async Task PausarAsync(CancellationToken cancelacion)
        {
            lectura.TrySetResult();
            await continuar.Task.WaitAsync(cancelacion);
        }

        private static bool EsBloqueoCuenta(DbCommand comando) =>
            comando.CommandText.Contains("[UsuariosPrueba] WITH (UPDLOCK, ROWLOCK)", StringComparison.Ordinal);
    }

    private sealed class ContextoHubFallido : IHubContext<ReservasHub>
    {
        public int Intentos { get; private set; }

        public IHubClients Clients
        {
            get
            {
                Intentos++;
                throw new InvalidOperationException("Fallo de prueba al enviar el aviso");
            }
        }

        public IGroupManager Groups => throw new NotSupportedException();
    }

    private sealed class CancelarAlConfirmar(CancellationTokenSource solicitante) : DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(
            DbTransaction transaccion, TransactionEndEventData evento, CancellationToken cancelacion = default)
        {
            solicitante.Cancel();
            return Task.CompletedTask;
        }
    }

    private sealed class FallarAntesDelCommit : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaccion, TransactionEventData evento, InterceptionResult resultado,
            CancellationToken cancelacion = default) =>
            throw new InvalidOperationException("Fallo de prueba antes del commit");
    }
}
