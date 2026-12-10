using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Tajamar.Web.Reservas;
using Xunit;

namespace Tajamar.IntegrationTests;

public sealed partial class SolicitudesSqlServerTests
{
    [Fact]
    public async Task LasDosAceptacionesOcupanUnaPlazaCadaUnaYCompartenElGrupo()
    {
        await using (var db = baseTemporal.AbrirContexto())
        {
            var trayecto = await db.Trayectos.SingleAsync();
            trayecto.Capacidad = 2;
            await db.SaveChangesAsync();
        }

        await using var aplicacion = CrearAplicacion();
        using var conductor = aplicacion.CreateClient();
        using var primerViajero = aplicacion.CreateClient();
        using var segundoViajero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(primerViajero, viajeroId);
        await IniciarSesionAsync(segundoViajero, terceroId);
        var primera = await SolicitarPlazaAsync(primerViajero);
        var segunda = await SolicitarPlazaAsync(segundoViajero);

        using var primeraAceptacion = await DecidirAsync(conductor, primera.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, primeraAceptacion.StatusCode);
        var resultado = await LeerResolucionAsync(primeraAceptacion);
        Assert.Equal(primera.SolicitudId, resultado.SolicitudId);
        Assert.Equal(nameof(EstadoSolicitud.Aceptada), resultado.Estado);
        var grupoId = await ComprobarGrupoAsync(plazasLibres: 1, viajeroId);
        Assert.Equal(grupoId, resultado.GrupoId);
        var rutaGrupo = $"/api/conversaciones/{grupoId}";

        using var accesoConductor = await conductor.GetAsync(rutaGrupo);
        using var accesoPrimerViajero = await primerViajero.GetAsync(rutaGrupo);
        using var accesoAntesDeAceptar = await segundoViajero.GetAsync(rutaGrupo);
        Assert.Equal(HttpStatusCode.OK, accesoConductor.StatusCode);
        Assert.Equal(HttpStatusCode.OK, accesoPrimerViajero.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, accesoAntesDeAceptar.StatusCode);

        using var segundaAceptacion = await DecidirAsync(conductor, segunda.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, segundaAceptacion.StatusCode);
        var segundaResolucion = await LeerResolucionAsync(segundaAceptacion);
        Assert.Equal(nameof(EstadoSolicitud.Aceptada), segundaResolucion.Estado);
        Assert.Equal(grupoId, segundaResolucion.GrupoId);

        using var accesoSegundoViajero = await segundoViajero.GetAsync(rutaGrupo);
        Assert.Equal(HttpStatusCode.OK, accesoSegundoViajero.StatusCode);

        using var reintento = await DecidirAsync(conductor, primera.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.Conflict, reintento.StatusCode);
        Assert.Equal(resultado, await LeerResolucionAsync(reintento));
        Assert.Equal(grupoId, await ComprobarGrupoAsync(plazasLibres: 0, viajeroId, terceroId));
    }

    [Fact]
    public async Task RechazarCierraLaEscrituraDelPrivadoYConservaSuHistorial()
    {
        await using var aplicacion = CrearAplicacion();
        using var conductor = aplicacion.CreateClient();
        using var viajero = aplicacion.CreateClient();
        using var tercero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(viajero, viajeroId);
        await IniciarSesionAsync(tercero, terceroId);
        var solicitud = await SolicitarPlazaAsync(viajero);
        var rutaPrivado = $"/api/conversaciones/{solicitud.ConversacionId}";
        const string texto = "Mensaje anterior al rechazo";

        using var envioAjeno = await tercero.PostAsJsonAsync($"{rutaPrivado}/mensajes", new { Texto = "De un tercero" });
        using var envioValido = await viajero.PostAsJsonAsync($"{rutaPrivado}/mensajes", new { Texto = texto });
        Assert.Equal(HttpStatusCode.NotFound, envioAjeno.StatusCode);
        Assert.Equal(HttpStatusCode.Created, envioValido.StatusCode);

        using var rechazo = await DecidirAsync(conductor, solicitud.SolicitudId, "rechazar");
        Assert.Equal(HttpStatusCode.OK, rechazo.StatusCode);
        Assert.Equal(nameof(EstadoSolicitud.Rechazada), (await LeerResolucionAsync(rechazo)).Estado);

        foreach (var participante in new[] { conductor, viajero })
        {
            using var envio = await participante.PostAsJsonAsync($"{rutaPrivado}/mensajes", new { Texto = "Mensaje tardío" });
            Assert.Equal(HttpStatusCode.Conflict, envio.StatusCode);
            var privado = Assert.IsType<RespuestaPrivado>(await participante.GetFromJsonAsync<RespuestaPrivado>(rutaPrivado));
            Assert.True(privado.EscrituraCerrada);
            Assert.Equal(texto, Assert.Single(privado.Mensajes).Texto);
        }

        using var reintento = await DecidirAsync(conductor, solicitud.SolicitudId, "rechazar");
        Assert.Equal(HttpStatusCode.Conflict, reintento.StatusCode);
        Assert.Equal(nameof(EstadoSolicitud.Rechazada), (await LeerResolucionAsync(reintento)).Estado);

        await using var db = baseTemporal.AbrirContexto();
        var guardada = await db.Solicitudes.SingleAsync();
        Assert.Equal(EstadoSolicitud.Rechazada, guardada.Estado);
        Assert.True(await db.Conversaciones.Select(c => c.EscrituraCerrada).SingleAsync());
        var mensaje = await db.Mensajes.SingleAsync();
        Assert.Equal(texto, mensaje.Texto);
        Assert.Equal(viajeroId, mensaje.AutorId);
        await ComprobarPlazasYGrupoSinOcupantesAsync();
    }

    [Fact]
    public async Task AceptarCierraElPrivadoParaAmbosYDejaActivoElGrupo()
    {
        await using var aplicacion = CrearAplicacion();
        using var conductor = aplicacion.CreateClient();
        using var viajero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(viajero, viajeroId);
        var solicitud = await SolicitarPlazaAsync(viajero);
        var rutaPrivado = $"/api/conversaciones/{solicitud.ConversacionId}";
        const string texto = "Mensaje anterior a la aceptación";

        using var mensaje = await viajero.PostAsJsonAsync($"{rutaPrivado}/mensajes", new { Texto = texto });
        Assert.Equal(HttpStatusCode.Created, mensaje.StatusCode);

        using var aceptacion = await DecidirAsync(conductor, solicitud.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, aceptacion.StatusCode);
        var resolucion = await LeerResolucionAsync(aceptacion);
        Assert.Equal(nameof(EstadoSolicitud.Aceptada), resolucion.Estado);
        Assert.NotNull(resolucion.GrupoId);

        foreach (var participante in new[] { conductor, viajero })
        {
            var privado = Assert.IsType<RespuestaPrivado>(
                await participante.GetFromJsonAsync<RespuestaPrivado>(rutaPrivado));
            Assert.True(privado.EscrituraCerrada);
            Assert.Equal(texto, Assert.Single(privado.Mensajes).Texto);

            using var envioAlPrivado = await participante.PostAsJsonAsync(
                $"{rutaPrivado}/mensajes", new { Texto = "Mensaje tardío" });
            Assert.Equal(HttpStatusCode.Conflict, envioAlPrivado.StatusCode);
        }

        using var mensajeDeGrupo = await conductor.PostAsJsonAsync(
            $"/api/conversaciones/{resolucion.GrupoId}/mensajes", new { Texto = "Canal activo" });
        Assert.Equal(HttpStatusCode.Created, mensajeDeGrupo.StatusCode);

        await using var db = baseTemporal.AbrirContexto();
        Assert.True(await db.Conversaciones.Where(c => c.SolicitudId == solicitud.SolicitudId)
            .Select(c => c.EscrituraCerrada).SingleAsync());
        Assert.Equal(1, await db.Mensajes.CountAsync(m => m.ConversacionId == solicitud.ConversacionId));
        Assert.Equal(1, await db.Mensajes.CountAsync(m => m.ConversacionId == resolucion.GrupoId));
    }

    [Fact]
    public async Task RetirarDejaLaPlazaLibreEImpideResolverLaSolicitudMasTarde()
    {
        await using var aplicacion = CrearAplicacion();
        using var conductor = aplicacion.CreateClient();
        using var viajero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(viajero, viajeroId);
        var solicitud = await SolicitarPlazaAsync(viajero);
        var rutaPrivado = $"/api/conversaciones/{solicitud.ConversacionId}";
        const string texto = "Mensaje anterior a la retirada";
        using var mensaje = await viajero.PostAsJsonAsync($"{rutaPrivado}/mensajes", new { Texto = texto });
        Assert.Equal(HttpStatusCode.Created, mensaje.StatusCode);

        using var retirada = await DecidirAsync(viajero, solicitud.SolicitudId, "retirar");
        Assert.Equal(HttpStatusCode.OK, retirada.StatusCode);
        var resolucion = await LeerResolucionAsync(retirada);
        Assert.Equal(nameof(EstadoSolicitud.Retirada), resolucion.Estado);

        using var aceptacionTardia = await DecidirAsync(conductor, solicitud.SolicitudId, "aceptar");
        using var reintento = await DecidirAsync(viajero, solicitud.SolicitudId, "retirar");
        Assert.Equal(HttpStatusCode.Conflict, aceptacionTardia.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, reintento.StatusCode);
        Assert.Equal(resolucion, await LeerResolucionAsync(aceptacionTardia));
        Assert.Equal(resolucion, await LeerResolucionAsync(reintento));

        foreach (var participante in new[] { conductor, viajero })
        {
            var privado = Assert.IsType<RespuestaPrivado>(
                await participante.GetFromJsonAsync<RespuestaPrivado>(rutaPrivado));
            Assert.True(privado.EscrituraCerrada);
            Assert.Equal(texto, Assert.Single(privado.Mensajes).Texto);

            using var envioAlPrivado = await participante.PostAsJsonAsync(
                $"{rutaPrivado}/mensajes", new { Texto = "Mensaje tardío" });
            Assert.Equal(HttpStatusCode.Conflict, envioAlPrivado.StatusCode);
        }

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoSolicitud.Retirada, await db.Solicitudes.Select(s => s.Estado).SingleAsync());
        Assert.True(await db.Conversaciones.Where(c => c.SolicitudId == solicitud.SolicitudId)
            .Select(c => c.EscrituraCerrada).SingleAsync());
        Assert.Equal(texto, await db.Mensajes.Where(m => m.ConversacionId == solicitud.ConversacionId)
            .Select(m => m.Texto).SingleAsync());
        await ComprobarPlazasYGrupoSinOcupantesAsync();
    }

    [Fact]
    public async Task SoloElConductorPuedeDecidirYSoloElSolicitantePuedeRetirar()
    {
        await using var aplicacion = CrearAplicacion();
        using var conductor = aplicacion.CreateClient();
        using var viajero = aplicacion.CreateClient();
        using var tercero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(viajero, viajeroId);
        await IniciarSesionAsync(tercero, terceroId);
        var solicitud = await SolicitarPlazaAsync(viajero);

        (HttpClient Cliente, string Accion)[] intentos =
        [
            (viajero, "aceptar"), (tercero, "aceptar"),
            (viajero, "rechazar"), (tercero, "rechazar"),
            (conductor, "retirar"), (tercero, "retirar")
        ];
        foreach (var (cliente, accion) in intentos)
        {
            using var respuesta = await DecidirAsync(cliente, solicitud.SolicitudId, accion);
            Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        }

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(EstadoSolicitud.Pendiente, await db.Solicitudes.Select(s => s.Estado).SingleAsync());
        Assert.False(await db.Conversaciones.Select(c => c.EscrituraCerrada).SingleAsync());
        await ComprobarPlazasYGrupoSinOcupantesAsync();
    }

    [Fact]
    public async Task LaAceptacionCompruebaElAforoDespuesDeLaPrimeraReserva()
    {
        await using var aplicacion = CrearAplicacion();
        using var conductor = aplicacion.CreateClient();
        using var primerViajero = aplicacion.CreateClient();
        using var segundoViajero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(primerViajero, viajeroId);
        await IniciarSesionAsync(segundoViajero, terceroId);
        var primera = await SolicitarPlazaAsync(primerViajero);
        var segunda = await SolicitarPlazaAsync(segundoViajero);

        using var aceptacion = await DecidirAsync(conductor, primera.SolicitudId, "aceptar");
        using var sinPlaza = await DecidirAsync(conductor, segunda.SolicitudId, "aceptar");
        Assert.Equal(HttpStatusCode.OK, aceptacion.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, sinPlaza.StatusCode);
        await ComprobarGrupoAsync(plazasLibres: 0, viajeroId);
    }

    [Fact]
    public async Task AceptarYRetirarEnParaleloResuelvenLaSolicitudUnaSolaVez()
    {
        RespuestaSolicitud solicitud;
        await using (var preparacion = CrearAplicacion())
        {
            using var solicitante = preparacion.CreateClient();
            await IniciarSesionAsync(solicitante, viajeroId);
            solicitud = await SolicitarPlazaAsync(solicitante);
        }

        var barrera = new BarreraDeTransacciones();
        await using var aplicacion = CrearAplicacion(barrera);
        using var conductor = aplicacion.CreateClient();
        using var viajero = aplicacion.CreateClient();
        await IniciarSesionAsync(conductor, conductorId);
        await IniciarSesionAsync(viajero, viajeroId);

        var respuestas = await Task.WhenAll(
            DecidirAsync(conductor, solicitud.SolicitudId, "aceptar"),
            DecidirAsync(viajero, solicitud.SolicitudId, "retirar"));
        using var aceptar = respuestas[0];
        using var retirar = respuestas[1];
        Assert.Equal(2, barrera.ConexionesDistintas);

        var aceptada = aceptar.StatusCode == HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, aceptada ? aceptar.StatusCode : retirar.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, aceptada ? retirar.StatusCode : aceptar.StatusCode);
        var estado = aceptada ? EstadoSolicitud.Aceptada : EstadoSolicitud.Retirada;
        var resolucion = await LeerResolucionAsync(aceptar);
        Assert.Equal(estado.ToString(), resolucion.Estado);
        Assert.Equal(resolucion, await LeerResolucionAsync(retirar));

        await using var db = baseTemporal.AbrirContexto();
        Assert.Equal(estado, await db.Solicitudes.Select(s => s.Estado).SingleAsync());
        if (aceptada)
        {
            Assert.Equal(resolucion.GrupoId, await ComprobarGrupoAsync(plazasLibres: 0, viajeroId));
        }
        else
        {
            await ComprobarPlazasYGrupoSinOcupantesAsync();
        }
    }

    private async Task<RespuestaSolicitud> SolicitarPlazaAsync(HttpClient cliente)
    {
        using var respuesta = await cliente.PostAsync(RutaSolicitudes, content: null);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return Assert.IsType<RespuestaSolicitud>(await respuesta.Content.ReadFromJsonAsync<RespuestaSolicitud>());
    }

    private Task<HttpResponseMessage> DecidirAsync(HttpClient cliente, int solicitudId, string accion) =>
        cliente.PostAsync($"{RutaSolicitudes}/{solicitudId}/{accion}", content: null);

    private static async Task<ResolucionSolicitud> LeerResolucionAsync(HttpResponseMessage respuesta) =>
        Assert.IsType<ResolucionSolicitud>(await respuesta.Content.ReadFromJsonAsync<ResolucionSolicitud>());

    private async Task<int> ComprobarGrupoAsync(int plazasLibres, params int[] viajerosAceptados)
    {
        await using var db = baseTemporal.AbrirContexto();
        var aceptados = await db.Solicitudes.Where(s => s.Estado == EstadoSolicitud.Aceptada)
            .Select(s => s.ViajeroId).ToListAsync();
        var capacidad = await db.Trayectos.Select(t => t.Capacidad).SingleAsync();
        Assert.Equal(plazasLibres, capacidad - aceptados.Count);
        Assert.Equal(viajerosAceptados.Order(), aceptados.Order());

        var grupo = await db.Conversaciones.Include(c => c.Miembros)
            .SingleAsync(c => c.TrayectoId == trayectoId);
        Assert.Equal(viajerosAceptados.Append(conductorId).Order(), grupo.Miembros.Select(m => m.UsuarioId).Order());
        return grupo.Id;
    }

    private async Task ComprobarPlazasYGrupoSinOcupantesAsync()
    {
        await using var db = baseTemporal.AbrirContexto();
        var capacidad = await db.Trayectos.Select(t => t.Capacidad).SingleAsync();
        Assert.Equal(1, capacidad);
        Assert.False(await db.Solicitudes.AnyAsync(s => s.Estado == EstadoSolicitud.Aceptada));
        Assert.False(await db.Conversaciones.AnyAsync(c => c.TrayectoId != null));
    }

    private sealed record ResolucionSolicitud(int SolicitudId, string Estado, int? GrupoId);
}
