using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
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
using Tajamar.Web.Notificaciones;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class BloqueosTests : IAsyncLifetime
{
    private const string UrlProveedor = "https://apicharlasalumnostajamartesting2026.azurewebsites.net";
    private const string CuentaAna = "ana-t011";
    private const string CuentaLuis = "luis-t011";
    private const string CuentaOtra = "otra-t011";
    private static readonly TimeSpan Plazo = TimeSpan.FromSeconds(15);

    private BaseSqlTemporal baseTemporal = null!;
    private DatosPrueba datos = null!;

    public async Task InitializeAsync()
    {
        baseTemporal = await BaseSqlTemporal.CrearAsync();
        await using var db = baseTemporal.AbrirContexto();
        await db.Database.MigrateAsync();
        var ana = new UsuarioPrueba { Nombre = CuentaAna, Activo = true, IdUsuarioTajamar = 1101 };
        var luis = new UsuarioPrueba { Nombre = CuentaLuis, Activo = true, IdUsuarioTajamar = 1102 };
        var otra = new UsuarioPrueba { Nombre = CuentaOtra, Activo = true, IdUsuarioTajamar = 1103 };
        var observador = new UsuarioPrueba { Nombre = "observador-t011", Activo = true };
        db.UsuariosPrueba.AddRange(ana, luis, otra, observador);
        await db.SaveChangesAsync();

        var directo = CrearTrayecto(ana.Id);
        var nuevoDirecto = CrearTrayecto(ana.Id);
        var compartido = CrearTrayecto(otra.Id);
        var paraConsentir = CrearTrayecto(otra.Id);
        var alterno = CrearTrayecto(otra.Id);
        db.Trayectos.AddRange(directo, nuevoDirecto, compartido, paraConsentir, alterno);
        await db.SaveChangesAsync();

        var pendiente = new Solicitud { TrayectoId = directo.Id, ViajeroId = luis.Id, Estado = EstadoSolicitud.Pendiente };
        var anterior = new Solicitud { TrayectoId = directo.Id, ViajeroId = luis.Id, Estado = EstadoSolicitud.Cerrada };
        db.Solicitudes.AddRange(pendiente, anterior,
            new Solicitud { TrayectoId = directo.Id, ViajeroId = otra.Id, Estado = EstadoSolicitud.Aceptada },
            new Solicitud { TrayectoId = compartido.Id, ViajeroId = ana.Id, Estado = EstadoSolicitud.Aceptada },
            new Solicitud { TrayectoId = compartido.Id, ViajeroId = luis.Id, Estado = EstadoSolicitud.Aceptada },
            new Solicitud { TrayectoId = paraConsentir.Id, ViajeroId = ana.Id, Estado = EstadoSolicitud.Aceptada },
            new Solicitud { TrayectoId = paraConsentir.Id, ViajeroId = observador.Id, Estado = EstadoSolicitud.Aceptada },
            new Solicitud { TrayectoId = alterno.Id, ViajeroId = ana.Id, Estado = EstadoSolicitud.Aceptada });
        var privado = ConMiembros(new Conversacion { Solicitud = pendiente }, ana.Id, luis.Id);
        var cerrado = ConMiembros(new Conversacion { Solicitud = anterior, EscrituraCerrada = true }, ana.Id, luis.Id);
        var grupo = ConMiembros(new Conversacion { TrayectoId = compartido.Id }, otra.Id, ana.Id, luis.Id);
        var grupoConsentir = ConMiembros(new Conversacion { TrayectoId = paraConsentir.Id },
            otra.Id, ana.Id, observador.Id);
        db.Conversaciones.AddRange(privado, cerrado, grupo, grupoConsentir);
        await db.SaveChangesAsync();

        var parada = new Parada
        {
            TrayectoId = directo.Id, SolicitudId = pendiente.Id, Latitud = 40.4167m, Longitud = -3.7037m,
            ZonaAproximada = "Parada ficticia"
        };
        db.Paradas.Add(parada);
        db.Mensajes.Add(new Mensaje { ConversacionId = privado.Id, AutorId = luis.Id, Texto = "Historial de prueba" });
        await db.SaveChangesAsync();
        datos = new DatosPrueba(ana.Id, luis.Id, otra.Id, observador.Id, directo.Id, nuevoDirecto.Id, compartido.Id, paraConsentir.Id,
            alterno.Id, pendiente.Id, privado.Id, cerrado.Id, grupo.Id, parada.Id);
    }

    public async Task DisposeAsync()
    {
        if (baseTemporal is not null)
        {
            await baseTemporal.DisposeAsync();
        }
    }

    [Fact]
    public async Task ConservaHistorialGrupoYReservasConDosBloqueosYUnDesbloqueoUnilateral()
    {
        await using var aplicacion = CrearAplicacion(real: true);
        using var ana = ClienteReal(aplicacion);
        using var anaSegundo = ClienteReal(aplicacion);
        using var luis = ClienteReal(aplicacion);
        await EntrarRealAsync(ana, CuentaAna);
        await EntrarRealAsync(anaSegundo, CuentaAna);
        await EntrarRealAsync(luis, CuentaLuis);

        var altas = await Task.WhenAll(EnviarRealAsync(ana, HttpMethod.Put, RutaBloqueo),
            EnviarRealAsync(anaSegundo, HttpMethod.Put, RutaBloqueo));
        foreach (var alta in altas)
        {
            using (alta)
            {
                Assert.Equal(HttpStatusCode.NoContent, alta.StatusCode);
            }
        }

        Assert.Single(await BloqueadosPorAsync(datos.AnaId));
        Assert.Empty(await luis.GetFromJsonAsync<List<JsonElement>>("/api/bloqueos") ?? []);
        var propio = Assert.Single(await ana.GetFromJsonAsync<List<JsonElement>>("/api/bloqueos") ?? []);
        Assert.Equal(datos.LuisId, propio.GetProperty("usuarioId").GetInt32());
        await VerificarLecturaAsync(ana, datos.PrivadoId, permiteEnviar: false);
        await VerificarLecturaAsync(luis, datos.PrivadoId, permiteEnviar: false);
        using var mensajeAna = await EnviarRealAsync(ana, HttpMethod.Post, $"/api/conversaciones/{datos.PrivadoId}/mensajes",
            new { texto = "No se guarda" });
        using var mensajeLuis = await EnviarRealAsync(luis, HttpMethod.Post, $"/api/conversaciones/{datos.PrivadoId}/mensajes",
            new { texto = "Tampoco se guarda" });
        using var privadoCerrado = await EnviarRealAsync(ana, HttpMethod.Post, $"/api/conversaciones/{datos.CerradoId}/mensajes",
            new { texto = "Mensaje de prueba" });
        Assert.Equal(HttpStatusCode.Conflict, mensajeAna.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, mensajeLuis.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, privadoCerrado.StatusCode);
        var respuestaSoloLectura = await privadoCerrado.Content.ReadAsStringAsync();
        Assert.Equal(respuestaSoloLectura, await mensajeAna.Content.ReadAsStringAsync());
        Assert.Equal(respuestaSoloLectura, await mensajeLuis.Content.ReadAsStringAsync());

        using var reciproco = await EnviarRealAsync(luis, HttpMethod.Put, RutaBloqueo);
        Assert.Equal(HttpStatusCode.NoContent, reciproco.StatusCode);
        using var quitar = await EnviarRealAsync(ana, HttpMethod.Delete, $"/api/bloqueos/{datos.LuisId}");
        using var repetirQuitar = await EnviarRealAsync(ana, HttpMethod.Delete, $"/api/bloqueos/{datos.LuisId}");
        Assert.Equal(HttpStatusCode.NoContent, quitar.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, repetirQuitar.StatusCode);
        await VerificarLecturaAsync(ana, datos.PrivadoId, permiteEnviar: false);

        using var delGrupo = await EnviarRealAsync(ana, HttpMethod.Post, $"/api/conversaciones/{datos.GrupoId}/mensajes",
            new { texto = "Mensaje de grupo" });
        Assert.Equal(HttpStatusCode.Created, delGrupo.StatusCode);
        var grupo = await luis.GetFromJsonAsync<JsonElement>($"/api/conversaciones/{datos.GrupoId}");
        Assert.Contains(grupo.GetProperty("mensajes").EnumerateArray(), m => m.GetProperty("texto").GetString() == "Mensaje de grupo");

        using var ultimo = await EnviarRealAsync(luis, HttpMethod.Delete, $"/api/bloqueos/{datos.AnaId}");
        Assert.Equal(HttpStatusCode.NoContent, ultimo.StatusCode);
        await VerificarLecturaAsync(ana, datos.PrivadoId, permiteEnviar: true);
        await VerificarLecturaAsync(ana, datos.CerradoId, permiteEnviar: false);
        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(2, await db.Solicitudes.CountAsync(s => s.TrayectoId == datos.CompartidoId && s.Estado == EstadoSolicitud.Aceptada));
        Assert.Equal(3, await db.MiembrosConversacion.CountAsync(m => m.ConversacionId == datos.GrupoId));
        Assert.Single(await db.Mensajes.Where(m => m.ConversacionId == datos.PrivadoId).ToArrayAsync());
    }

    [Fact]
    public async Task OcultaSoloEnLaListaPropiaYExigePrivadoAutorizadoYCsrf()
    {
        await using var aplicacion = CrearAplicacion(real: true);
        using var ana = ClienteReal(aplicacion);
        using var luis = ClienteReal(aplicacion);
        using var otra = ClienteReal(aplicacion);
        using var anon = ClienteReal(aplicacion);
        await EntrarRealAsync(ana, CuentaAna);
        await EntrarRealAsync(luis, CuentaLuis);
        await EntrarRealAsync(otra, CuentaOtra);

        using var sinSesion = await anon.PutAsync(RutaBloqueo, content: null);
        using var sinCsrf = await ana.PutAsync(RutaBloqueo, content: null);
        using var ajeno = await EnviarRealAsync(otra, HttpMethod.Put, RutaBloqueo);
        using var grupo = await EnviarRealAsync(ana, HttpMethod.Put, $"/api/conversaciones/{datos.GrupoId}/oculta");
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, sinCsrf.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, grupo.StatusCode);
        Assert.Empty(await BloqueadosPorAsync(datos.AnaId));

        var ocultar = $"/api/conversaciones/{datos.PrivadoId}/oculta";
        using var primera = await EnviarRealAsync(ana, HttpMethod.Put, ocultar);
        using var segunda = await EnviarRealAsync(ana, HttpMethod.Put, ocultar);
        Assert.Equal(HttpStatusCode.NoContent, primera.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, segunda.StatusCode);
        var listaAna = await ana.GetFromJsonAsync<JsonElement>("/api/conversaciones");
        var listaLuis = await luis.GetFromJsonAsync<JsonElement>("/api/conversaciones");
        Assert.DoesNotContain(listaAna.GetProperty("conversaciones").EnumerateArray(), EsPrivado);
        Assert.Contains(listaLuis.GetProperty("conversaciones").EnumerateArray(), EsPrivado);
        Assert.Equal(datos.PrivadoId, Assert.Single(await OcultasDeAsync(datos.AnaId)));
        Assert.Empty(await OcultasDeAsync(datos.LuisId));
        await VerificarLecturaAsync(ana, datos.PrivadoId, permiteEnviar: true);
        await VerificarLecturaAsync(luis, datos.PrivadoId, permiteEnviar: true);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    public async Task ElConductorDecideSinConsentimientoEntranteYAvisaSoloAlAceptar(bool mutuo, bool aceptar, bool varios)
    {
        await using var aplicacion = await CrearPilotoAsync();
        using var ana = aplicacion.CreateClient();
        using var luis = aplicacion.CreateClient();
        using var conductor = aplicacion.CreateClient();
        using var observador = aplicacion.CreateClient();
        await EntrarPilotoAsync(ana, datos.AnaId);
        await EntrarPilotoAsync(luis, datos.LuisId);
        await EntrarPilotoAsync(conductor, datos.OtraId);
        await EntrarPilotoAsync(observador, datos.ObservadorId);
        using var deAna = await ana.PutAsync(RutaBloqueo, content: null);
        Assert.Equal(HttpStatusCode.NoContent, deAna.StatusCode);
        if (mutuo)
        {
            using var deLuis = await luis.PutAsync(RutaBloqueo, content: null);
            Assert.Equal(HttpStatusCode.NoContent, deLuis.StatusCode);
        }

        if (varios)
        {
            await using var contexto = baseTemporal.AbrirContexto();
            await contexto.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [BloqueosUsuarios] ([BloqueadorId], [BloqueadoId], [CreadoEn])
                VALUES ({datos.ObservadorId}, {datos.LuisId}, SYSDATETIMEOFFSET())
                """);
        }

        using var plazo = new CancellationTokenSource(Plazo);
        await using var canalAna = CrearCanal(ana);
        await using var canalLuis = CrearCanal(luis);
        await using var canalConductor = CrearCanal(conductor);
        await using var canalObservador = CrearCanal(observador);
        using var avisosAna = new CapturaAvisos(canalAna);
        using var avisosLuis = new CapturaAvisos(canalLuis);
        using var avisosConductor = new CapturaAvisos(canalConductor);
        using var avisosObservador = new CapturaAvisos(canalObservador);
        CapturaAvisos[] capturas = [avisosAna, avisosLuis, avisosConductor, avisosObservador];
        await Task.WhenAll(canalAna.StartAsync(plazo.Token), canalLuis.StartAsync(plazo.Token),
            canalConductor.StartAsync(plazo.Token), canalObservador.StartAsync(plazo.Token));

        var ruta = $"/api/trayectos/{datos.ConsentirId}";
        var detalleLuis = await luis.GetFromJsonAsync<JsonElement>(ruta);
        var avisoLuis = detalleLuis.GetProperty("avisoBloqueos");
        string? aviso = null;
        if (mutuo)
        {
            Assert.Equal(1, avisoLuis.GetProperty("cantidad").GetInt32());
            Assert.False(avisoLuis.GetProperty("confirmarEnDetalle").GetBoolean());
            Assert.Equal(3, avisoLuis.EnumerateObject().Count());
            using var sinAceptarAviso = await luis.PostAsync(ruta + "/solicitudes", content: null);
            await VerificarConflictoAsync(sinAceptarAviso);
            aviso = avisoLuis.GetProperty("aviso").GetString();
            using var otroTrayecto = await luis.PostAsJsonAsync($"/api/trayectos/{datos.AlternoId}/solicitudes", new { aviso });
            await VerificarConflictoAsync(otroTrayecto);
        }
        else
        {
            Assert.Equal(JsonValueKind.Null, avisoLuis.ValueKind);
        }

        using var solicitud = await luis.PostAsJsonAsync(ruta + "/solicitudes", new { aviso });
        Assert.Equal(HttpStatusCode.Created, solicitud.StatusCode);
        var creada = await solicitud.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Pendiente", creada.GetProperty("estado").GetString());
        var solicitudId = creada.GetProperty("solicitudId").GetInt32();
        var detalleAna = await ana.GetFromJsonAsync<JsonElement>(ruta);
        var detalleConductor = await conductor.GetFromJsonAsync<JsonElement>(ruta);
        Assert.Equal(JsonValueKind.Null, detalleAna.GetProperty("avisoBloqueos").ValueKind);
        Assert.Equal(JsonValueKind.Null, detalleConductor.GetProperty("avisoBloqueos").ValueKind);
        Assert.Equal(EstadoSolicitud.Pendiente, await LeerEstadoAsync(solicitudId));
        Assert.Empty(await AvisosPropiosAsync(ana));
        Assert.Empty(await AvisosPropiosAsync(observador));

        await MarcarAvisosAsync(aplicacion, capturas, plazo.Token);
        Assert.All(capturas, b => Assert.Empty(b.Avisos));

        var accion = aceptar ? "aceptar" : "rechazar";
        var resolver = ruta + $"/solicitudes/{solicitudId}/{accion}";
        var resultados = await Task.WhenAll(conductor.PostAsync(resolver, content: null),
            conductor.PostAsync(resolver, content: null));
        using var resuelta = Assert.Single(resultados, r => r.StatusCode == HttpStatusCode.OK);
        using var repetida = Assert.Single(resultados, r => r.StatusCode == HttpStatusCode.Conflict);
        var estado = aceptar ? EstadoSolicitud.Aceptada : EstadoSolicitud.Rechazada;
        var respuesta = await resuelta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(estado.ToString(), respuesta.GetProperty("estado").GetString());
        Assert.Equal(3, respuesta.EnumerateObject().Count());
        Assert.Equal(estado, await LeerEstadoAsync(solicitudId));

        await MarcarAvisosAsync(aplicacion, capturas, plazo.Token);
        if (aceptar)
        {
            await VerificarAvisoPrivadoAsync(ana, avisosAna);
            if (varios) await VerificarAvisoPrivadoAsync(observador, avisosObservador);
        }
        else
        {
            Assert.Empty(avisosAna.Avisos);
            Assert.Empty(await AvisosPropiosAsync(ana));
        }

        Assert.Empty(avisosConductor.Avisos);
        Assert.Empty(avisosLuis.Avisos);
        if (!varios)
        {
            Assert.Empty(avisosObservador.Avisos);
            Assert.Empty(await AvisosPropiosAsync(observador));
        }
        Assert.Empty(await AvisosPropiosAsync(conductor));
        Assert.Empty(await AvisosPropiosAsync(luis));

        async Task VerificarAvisoPrivadoAsync(HttpClient cliente, CapturaAvisos capturasDelUsuario)
        {
            var avisoPrivado = Assert.Single(capturasDelUsuario.Avisos);
            var persistido = Assert.Single(await AvisosPropiosAsync(cliente));
            Assert.Equal(persistido.GetProperty("id").GetInt32(), avisoPrivado.GetProperty("id").GetInt32());
            Assert.Equal(datos.ConsentirId, avisoPrivado.GetProperty("trayectoId").GetInt32());
            Assert.Equal(datos.ConsentirId, persistido.GetProperty("trayectoId").GetInt32());
            Assert.False(persistido.GetProperty("leido").GetBoolean());
            Assert.Equal(2, avisoPrivado.EnumerateObject().Count());
            Assert.Equal(5, persistido.EnumerateObject().Count());
        }
        await VerificarLecturaAsync(ana, datos.PrivadoId, permiteEnviar: false);
        Assert.Equal(new[] { datos.LuisId }, await BloqueadosPorAsync(datos.AnaId));
        Assert.Equal(mutuo ? new[] { datos.AnaId } : [], await BloqueadosPorAsync(datos.LuisId));

        await using var db = baseTemporal.AbrirContexto();
        var titulares = await db.Database.SqlQuery<int>($"""
            SELECT b.[BloqueadorId] AS [Value] FROM [ConsentimientosBloqueoTrayecto] c
            JOIN [BloqueosUsuarios] b ON b.[Id] = c.[BloqueoId] WHERE c.[TrayectoId] = {datos.ConsentirId}
            """).ToArrayAsync();
        Assert.Equal(mutuo ? new[] { datos.LuisId } : [], titulares);
    }

    [Fact]
    public async Task SoloElDestinatarioPuedePaginarYMarcarElAvisoComoLeido()
    {
        await using var db = baseTemporal.AbrirContexto();
        var solicitudes = Enumerable.Range(1, 21).Select(_ => new Solicitud
        {
            TrayectoId = datos.ConsentirId, ViajeroId = datos.LuisId, Estado = EstadoSolicitud.Cerrada
        }).ToArray();
        db.Solicitudes.AddRange(solicitudes);
        await db.SaveChangesAsync();
        foreach (var solicitud in solicitudes)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [AvisosIncorporacionTrayecto] ([SolicitudId], [DestinatarioId], [CreadoEn])
                VALUES ({solicitud.Id}, {datos.AnaId}, SYSDATETIMEOFFSET())
                """);
        }

        await using var aplicacion = CrearAplicacion(real: true);
        using var ana = ClienteReal(aplicacion);
        using var otraSesion = ClienteReal(aplicacion);
        using var otroUsuario = ClienteReal(aplicacion);
        using var anonimo = ClienteReal(aplicacion);
        await EntrarRealAsync(ana, CuentaAna);
        await EntrarRealAsync(otraSesion, CuentaAna);
        await EntrarRealAsync(otroUsuario, CuentaLuis);

        using var primera = await ana.GetAsync(RutaAvisos);
        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.True(primera.Headers.CacheControl?.NoStore);
        var respuesta = await primera.Content.ReadFromJsonAsync<JsonElement>();
        var avisos = respuesta.GetProperty("avisos").EnumerateArray().ToArray();
        Assert.Equal(20, avisos.Length);
        Assert.All(avisos, aviso => Assert.False(aviso.GetProperty("leido").GetBoolean()));
        var mayor = avisos[0].GetProperty("id").GetInt32();
        var menor = avisos[^1].GetProperty("id").GetInt32();
        Assert.Equal(menor, respuesta.GetProperty("siguienteCursorId").GetInt32());

        var siguiente = await ana.GetFromJsonAsync<JsonElement>(RutaAvisos + "?antesDeId=" + menor);
        var ultimo = Assert.Single(siguiente.GetProperty("avisos").EnumerateArray());
        Assert.True(ultimo.GetProperty("id").GetInt32() < menor);
        Assert.Equal(JsonValueKind.Null, siguiente.GetProperty("siguienteCursorId").ValueKind);
        Assert.Empty(await AvisosPropiosAsync(otroUsuario));

        var marcar = $"{RutaAvisos}/{mayor}/leido";
        using var sinSesion = await anonimo.GetAsync(RutaAvisos);
        using var incorrecto = await ana.PutAsync(marcar, content: null);
        using var ajeno = await EnviarRealAsync(otroUsuario, HttpMethod.Put, marcar);
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, incorrecto.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        using var leido = await EnviarRealAsync(ana, HttpMethod.Put, marcar);
        Assert.Equal(HttpStatusCode.NoContent, leido.StatusCode);
        var fecha = await LeerFechaAsync();
        using var repetido = await EnviarRealAsync(otraSesion, HttpMethod.Put, marcar);
        Assert.Equal(HttpStatusCode.NoContent, repetido.StatusCode);
        Assert.Equal(fecha, await LeerFechaAsync());
        Assert.True((await AvisosPropiosAsync(otraSesion))[0].GetProperty("leido").GetBoolean());

        Task<DateTimeOffset> LeerFechaAsync() => db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT [LeidoEn] AS [Value] FROM [AvisosIncorporacionTrayecto] WHERE [Id] = {mayor}
            """).SingleAsync();
    }

    [Fact]
    public async Task RevierteLaAceptacionSiFallaLaEscrituraDelAviso()
    {
        await using var aplicacion = await CrearPilotoAsync(new FalloAlGuardarAviso());
        using var ana = aplicacion.CreateClient();
        using var luis = aplicacion.CreateClient();
        using var conductor = aplicacion.CreateClient();
        await EntrarPilotoAsync(ana, datos.AnaId);
        await EntrarPilotoAsync(luis, datos.LuisId);
        await EntrarPilotoAsync(conductor, datos.OtraId);
        using var bloqueo = await ana.PutAsync(RutaBloqueo, content: null);
        Assert.Equal(HttpStatusCode.NoContent, bloqueo.StatusCode);
        var ruta = $"/api/trayectos/{datos.ConsentirId}/solicitudes";
        using var alta = await luis.PostAsync(ruta, content: null);
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var creada = await alta.Content.ReadFromJsonAsync<JsonElement>();
        var solicitudId = creada.GetProperty("solicitudId").GetInt32();
        var privadoId = creada.GetProperty("conversacionId").GetInt32();

        using var respuesta = await conductor.PostAsync($"{ruta}/{solicitudId}/aceptar", content: null);
        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal(EstadoSolicitud.Pendiente, await LeerEstadoAsync(solicitudId));
        Assert.Empty(await AvisosPropiosAsync(ana));

        await using var db = baseTemporal.AbrirContexto();
        var grupo = await db.Conversaciones.SingleAsync(c => c.TrayectoId == datos.ConsentirId);
        Assert.False(await db.MiembrosConversacion.AnyAsync(m => m.ConversacionId == grupo.Id && m.UsuarioId == datos.LuisId));
        Assert.False((await db.Conversaciones.SingleAsync(c => c.Id == privadoId)).EscrituraCerrada);
    }

    private const string RutaAvisos = "/api/avisos/trayectos";

    private static async Task<JsonElement[]> AvisosPropiosAsync(HttpClient cliente) =>
        (await cliente.GetFromJsonAsync<JsonElement>(RutaAvisos)).GetProperty("avisos").EnumerateArray().ToArray();

    private sealed class FalloAlGuardarAviso : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO [AvisosIncorporacionTrayecto]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Fallo simulado al guardar el aviso.");
            }
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task DesbloquearEliminaElConsentimientoYUnNuevoBloqueoExigeUnAvisoNuevo()
    {
        await using var aplicacion = await CrearPilotoAsync();
        using var luis = aplicacion.CreateClient();
        using var ana = aplicacion.CreateClient();
        using var conductor = aplicacion.CreateClient();
        await EntrarPilotoAsync(luis, datos.LuisId);
        await EntrarPilotoAsync(ana, datos.AnaId);
        await EntrarPilotoAsync(conductor, datos.OtraId);
        using var entrante = await ana.PutAsync(RutaBloqueo, content: null);
        using var propio = await luis.PutAsync(RutaBloqueo, content: null);
        Assert.Equal(HttpStatusCode.NoContent, entrante.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, propio.StatusCode);

        var ruta = $"/api/trayectos/{datos.ConsentirId}";
        var detalle = await luis.GetFromJsonAsync<JsonElement>(ruta);
        var aviso = detalle.GetProperty("avisoBloqueos").GetProperty("aviso").GetString();
        using var alta = await luis.PostAsJsonAsync(ruta + "/solicitudes", new { aviso });
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var solicitudId = (await alta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("solicitudId").GetInt32();
        using var retiro = await luis.DeleteAsync($"/api/bloqueos/{datos.AnaId}");
        Assert.Equal(HttpStatusCode.NoContent, retiro.StatusCode);
        Assert.Empty(await BloqueadosPorAsync(datos.LuisId));
        Assert.Equal(new[] { datos.LuisId }, await BloqueadosPorAsync(datos.AnaId));

        await using (var db = baseTemporal.AbrirContexto())
        {
            Assert.Empty(await db.Database.SqlQueryRaw<int>(
                "SELECT [Id] AS [Value] FROM [ConsentimientosBloqueoTrayecto]").ToArrayAsync());
        }

        using var repetir = await luis.PutAsync(RutaBloqueo, content: null);
        Assert.Equal(HttpStatusCode.NoContent, repetir.StatusCode);
        var aceptar = ruta + $"/solicitudes/{solicitudId}/aceptar";
        using var faltaPropio = await conductor.PostAsync(aceptar, content: null);
        await VerificarConflictoAsync(faltaPropio);
        using var viejo = await luis.PutAsJsonAsync(ruta + "/consentimientos-bloqueo", new { aviso });
        await VerificarConflictoAsync(viejo);

        var pendiente = await luis.GetFromJsonAsync<JsonElement>(ruta);
        var avisoPendiente = pendiente.GetProperty("avisoBloqueos");
        Assert.True(avisoPendiente.GetProperty("confirmarEnDetalle").GetBoolean());
        using var nuevo = await luis.PutAsJsonAsync(ruta + "/consentimientos-bloqueo",
            new { aviso = avisoPendiente.GetProperty("aviso").GetString() });
        Assert.Equal(HttpStatusCode.NoContent, nuevo.StatusCode);
        Assert.Equal(EstadoSolicitud.Pendiente, await LeerEstadoAsync(solicitudId));
        using var resuelta = await conductor.PostAsync(aceptar, content: null);
        Assert.Equal(HttpStatusCode.OK, resuelta.StatusCode);
    }


    [Fact]
    public async Task BloqueaLaRelacionDirectaYLasParadasPendientesPeroPermiteRechazar()
    {
        await using var aplicacion = await CrearPilotoAsync();
        using var ana = aplicacion.CreateClient();
        using var luis = aplicacion.CreateClient();
        await EntrarPilotoAsync(ana, datos.AnaId);
        await EntrarPilotoAsync(luis, datos.LuisId);
        using var activo = await luis.PutAsync(RutaBloqueo, content: null);
        Assert.Equal(HttpStatusCode.NoContent, activo.StatusCode);

        using var alta = await luis.PostAsync($"/api/trayectos/{datos.NuevoDirectoId}/solicitudes", content: null);
        await VerificarConflictoAsync(alta);
        var ruta = $"/api/trayectos/{datos.DirectoId}";
        using var aceptar = await ana.PostAsync(ruta + $"/solicitudes/{datos.PendienteId}/aceptar", content: null);
        await VerificarConflictoAsync(aceptar);
        using var proponer = await luis.PostAsJsonAsync(ruta + $"/solicitudes/{datos.PendienteId}/paradas",
            new { latitud = 40.4167m, longitud = -3.7037m, zonaAproximada = "Parada ficticia" });
        await VerificarConflictoAsync(proponer);
        using var resolverParada = await ana.PostAsync(ruta + $"/paradas/{datos.ParadaId}/aceptar", content: null);
        await VerificarConflictoAsync(resolverParada);

        using var rechazar = await ana.PostAsync(ruta + $"/solicitudes/{datos.PendienteId}/rechazar", content: null);
        Assert.Equal(HttpStatusCode.OK, rechazar.StatusCode);
        using var quitar = await luis.DeleteAsync($"/api/bloqueos/{datos.AnaId}");
        Assert.Equal(HttpStatusCode.NoContent, quitar.StatusCode);
        await VerificarLecturaAsync(luis, datos.PrivadoId, permiteEnviar: false);
        await using var db = baseTemporal.AbrirContexto();
        Assert.Empty(await db.Solicitudes.Where(s => s.TrayectoId == datos.NuevoDirectoId).ToArrayAsync());
        Assert.Equal(1, await db.Solicitudes.CountAsync(s => s.TrayectoId == datos.DirectoId && s.Estado == EstadoSolicitud.Aceptada));
    }

    [Fact]
    public async Task UnBloqueoEnCursoSeCompruebaAntesDeCrearUnaSolicitudEnOtroTrayecto()
    {
        var sonda = new SondaCuentas();
        await using var aplicacion = await CrearPilotoAsync(sonda);
        using var ana = aplicacion.CreateClient();
        using var luis = aplicacion.CreateClient();
        await EntrarPilotoAsync(ana, datos.AnaId);
        await EntrarPilotoAsync(luis, datos.LuisId);
        using var plazo = new CancellationTokenSource(Plazo);
        var altaBloqueo = ana.PutAsync(RutaBloqueo, content: null, cancellationToken: plazo.Token);
        Task<HttpResponseMessage> solicitud;
        try
        {
            await sonda.Insercion.Task.WaitAsync(plazo.Token);
            sonda.Armar();
            solicitud = luis.PostAsync($"/api/trayectos/{datos.NuevoDirectoId}/solicitudes",
                content: null, cancellationToken: plazo.Token);
            await sonda.Intento.Task.WaitAsync(plazo.Token);
            Assert.False(solicitud.IsCompleted);
        }
        finally
        {
            sonda.Continuar.TrySetResult();
        }
        using var bloqueo = await altaBloqueo;
        using var resultado = await solicitud;
        Assert.Equal(HttpStatusCode.NoContent, bloqueo.StatusCode);
        await VerificarConflictoAsync(resultado);
        await using var db = baseTemporal.AbrirContexto();
        Assert.Empty(await db.Solicitudes.Where(s => s.TrayectoId == datos.NuevoDirectoId).ToArrayAsync());
    }

    private string RutaBloqueo => $"/api/conversaciones/{datos.PrivadoId}/bloqueo";

    private bool EsPrivado(JsonElement item) => item.GetProperty("conversacionId").GetInt32() == datos.PrivadoId;

    private AplicacionPruebas CrearAplicacion(bool real, IInterceptor? interceptor = null, HttpMessageHandler? enviosPush = null)
    {
        var aplicacion = new AplicacionPruebas(baseTemporal.CadenaConexion, real, interceptor, enviosPush);
        if (!real) aplicacion.UseKestrel(0);
        return aplicacion;
    }

    private async Task<AplicacionPruebas> CrearPilotoAsync(IInterceptor? interceptor = null)
    {
        await using var db = baseTemporal.AbrirContexto();
        // La entrada del piloto solo admite cuentas locales sin vínculo con Tajamar.
        await db.UsuariosPrueba.ExecuteUpdateAsync(c => c.SetProperty(u => u.IdUsuarioTajamar, (int?)null));
        return CrearAplicacion(real: false, interceptor);
    }

    private static Trayecto CrearTrayecto(int conductorId) => new()
    {
        ConductorId = conductorId, Capacidad = 4, Publicado = true, AdmiteParadas = true,
        Salida = DateTimeOffset.UtcNow.AddDays(1)
    };

    private static Conversacion ConMiembros(Conversacion chat, params int[] usuarios)
    {
        foreach (var id in usuarios) chat.Miembros.Add(new MiembroConversacion { UsuarioId = id });
        return chat;
    }

    private static HttpClient ClienteReal(WebApplicationFactory<Program> aplicacion) =>
        aplicacion.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });

    private static async Task EntrarRealAsync(HttpClient cliente, string cuenta)
    {
        using var inicio = await EnviarRealAsync(cliente, HttpMethod.Post, "/api/acceso/sesion",
            new { userName = cuenta, password = "clave-simulada-t011" });
        Assert.Equal(HttpStatusCode.NoContent, inicio.StatusCode);
    }

    private static async Task EntrarPilotoAsync(HttpClient cliente, int usuarioId)
    {
        using var inicio = await cliente.PostAsJsonAsync("/api/desarrollo/sesion", new { usuarioId });
        inicio.EnsureSuccessStatusCode();
        var sesion = await inicio.Content.ReadFromJsonAsync<JsonElement>();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            sesion.GetProperty("accessToken").GetString());
    }

    private static async Task<HttpResponseMessage> EnviarRealAsync(HttpClient cliente, HttpMethod metodo, string ruta,
        object? cuerpo = null)
    {
        var csrf = await cliente.GetFromJsonAsync<JsonElement>("/api/acceso/csrf");
        using var peticion = new HttpRequestMessage(metodo, ruta);
        peticion.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        if (cuerpo is not null) peticion.Content = JsonContent.Create(cuerpo);
        return await cliente.SendAsync(peticion);
    }

    private async Task VerificarLecturaAsync(HttpClient cliente, int id, bool permiteEnviar)
    {
        var chat = await cliente.GetFromJsonAsync<JsonElement>($"/api/conversaciones/{id}");
        Assert.Equal(!permiteEnviar, chat.GetProperty("escrituraCerrada").GetBoolean());
        if (id == datos.PrivadoId)
        {
            Assert.Contains(chat.GetProperty("mensajes").EnumerateArray(),
                m => m.GetProperty("texto").GetString() == "Historial de prueba");
        }
    }

    private async Task<int[]> BloqueadosPorAsync(int usuarioId)
    {
        await using var db = baseTemporal.AbrirContexto();
        return await db.Database.SqlQuery<int>($"""
            SELECT [BloqueadoId] AS [Value] FROM [BloqueosUsuarios] WHERE [BloqueadorId] = {usuarioId}
            """).ToArrayAsync();
    }

    private async Task<int[]> OcultasDeAsync(int usuarioId)
    {
        await using var db = baseTemporal.AbrirContexto();
        return await db.Database.SqlQuery<int>($"""
            SELECT [ConversacionId] AS [Value] FROM [ConversacionesOcultas] WHERE [UsuarioId] = {usuarioId}
            """).ToArrayAsync();
    }

    private async Task<EstadoSolicitud> LeerEstadoAsync(int solicitudId)
    {
        await using var db = baseTemporal.AbrirContexto();
        return await db.Solicitudes.Where(s => s.Id == solicitudId).Select(s => s.Estado).SingleAsync();
    }

    private static HubConnection CrearCanal(HttpClient cliente) =>
        new HubConnectionBuilder().WithUrl(new Uri(cliente.BaseAddress!, "/hubs/reservas"), opciones =>
        {
            opciones.Transports = HttpTransportType.WebSockets;
            opciones.AccessTokenProvider = () => Task.FromResult(cliente.DefaultRequestHeaders.Authorization?.Parameter);
        }).Build();

    private static async Task MarcarAvisosAsync(AplicacionPruebas aplicacion, CapturaAvisos[] capturas,
        CancellationToken cancellationToken)
    {
        await aplicacion.Services.GetRequiredService<IHubContext<ReservasHub>>().Clients.All
            .SendAsync("MarcaAvisosT011", cancellationToken);
        await Task.WhenAll(capturas.Select(c => c.EsperarMarcaAsync(cancellationToken)));
    }

    private static async Task VerificarConflictoAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Single(cuerpo.EnumerateObject());
        Assert.Equal("Esta interacción no está disponible.", cuerpo.GetProperty("mensaje").GetString());
    }

    private sealed record DatosPrueba(int AnaId, int LuisId, int OtraId, int ObservadorId, int DirectoId, int NuevoDirectoId,
        int CompartidoId, int ConsentirId, int AlternoId, int PendienteId, int PrivadoId, int CerradoId, int GrupoId, int ParadaId);

    private sealed class AplicacionPruebas(string conexion, bool real, IInterceptor? interceptor, HttpMessageHandler? enviosPush)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(real ? "Production" : "Development")
                .UseSetting("ConnectionStrings:Tajamar", conexion)
                .UseSetting("AccesoTajamar:UrlBase", real ? UrlProveedor : string.Empty);
            if (enviosPush is not null)
            {
                using var claveVapid = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                builder.UseSetting("Push:ClavePrivada", Convert.ToBase64String(claveVapid.ExportPkcs8PrivateKey()));
            }
            builder.ConfigureTestServices(servicios =>
            {
                servicios.ConfigureAll<HttpClientFactoryOptions>(opciones =>
                    opciones.HttpMessageHandlerBuilderActions.Add(cliente => cliente.PrimaryHandler =
                        cliente.Name == nameof(PushServicio) && enviosPush is not null ? enviosPush : new RespuestasTajamar()));
                if (interceptor is not null)
                {
                    servicios.ConfigureDbContext<TajamarDbContext>(opciones => opciones.AddInterceptors(interceptor));
                }
            });
        }
    }

    private sealed class RespuestasTajamar : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken cancellationToken)
        {
            Assert.Equal(UrlProveedor, peticion.RequestUri!.GetLeftPart(UriPartial.Authority));
            if (peticion.Method == HttpMethod.Post)
            {
                Assert.Equal("/api/Auth/Login", peticion.RequestUri.AbsolutePath);
                using var datos = JsonDocument.Parse(await peticion.Content!.ReadAsStringAsync(cancellationToken));
                var cuenta = datos.RootElement.GetProperty("userName").GetString();
                Assert.Contains(cuenta, new[] { CuentaAna, CuentaLuis, CuentaOtra });
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { response = cuenta }) };
            }

            Assert.Equal(HttpMethod.Get, peticion.Method);
            Assert.Equal("/api/Usuarios/Perfil", peticion.RequestUri.AbsolutePath);
            Assert.Equal("Bearer", peticion.Headers.Authorization?.Scheme);
            var nombre = peticion.Headers.Authorization?.Parameter;
            var id = nombre switch
            {
                CuentaAna => 1101, CuentaLuis => 1102, CuentaOtra => 1103,
                _ => throw new InvalidOperationException("Identidad simulada inesperada.")
            };
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { usuario = new { idUsuario = id, estadoUsuario = true, nombre } })
            };
        }
    }

    private sealed class CapturaAvisos : IDisposable
    {
        private readonly Channel<bool> marcas = Channel.CreateUnbounded<bool>();
        private readonly IDisposable avisos;
        private readonly IDisposable marca;
        public ConcurrentQueue<JsonElement> Avisos { get; } = new();

        public CapturaAvisos(HubConnection conexion)
        {
            avisos = conexion.On<JsonElement>("ViajeroBloqueadoSeUne", aviso => Avisos.Enqueue(aviso.Clone()));
            marca = conexion.On("MarcaAvisosT011", () => { marcas.Writer.TryWrite(true); });
        }

        public Task EsperarMarcaAsync(CancellationToken cancellationToken) => marcas.Reader.ReadAsync(cancellationToken).AsTask();

        public void Dispose()
        {
            avisos.Dispose();
            marca.Dispose();
        }
    }

    private sealed class SondaCuentas : DbCommandInterceptor
    {
        private volatile bool armada;
        public TaskCompletionSource Insercion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continuar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Intento { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Armar() => armada = true;

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO [BloqueosUsuarios]", StringComparison.Ordinal))
            {
                Insercion.TrySetResult();
                await Continuar.Task.WaitAsync(cancellationToken);
            }

            if (armada && command.CommandText.Contains("[UsuariosPrueba] WITH (UPDLOCK", StringComparison.Ordinal))
            {
                Intento.TrySetResult();
            }

            return result;
        }
    }
}
